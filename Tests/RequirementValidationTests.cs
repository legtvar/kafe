using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using Kafe.Diagnostics;
using Kafe.Requirements;
using Kafe.Data;
using Kafe.Data.Aggregates;
using Kafe.Data.Options;
using Kafe.Data.Services;
using Kafe.Legacy.Corrections;
using Kafe.Media;
using Kafe.Mate;
using Kafe.Mate.Diagnostics;
using Kafe.Mate.Requirements;
using Kafe.Media.Diagnostics;
using Kafe.Media.Requirements;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Xunit;

namespace Kafe.Tests;

public sealed class RequirementValidationTests
{
    [Fact]
    public async Task TypeRequirement_ArrayWithUnexpectedKafeType_ReportsIncompatibility()
    {
        using var provider = CreateProvider(out _);
        var factory = provider.GetRequiredService<KafeObjectFactory>();
        var target = factory.Wrap(ImmutableArray.Create(
            new AuthorReference(null, "Author", [])));
        var requirement = new TypeRequirement([CommonMod.Types.Scalar.ShardRef with { IsArray = true }], []);

        var diagnostics = await Validate(provider, requirement, target);

        Assert.IsType<IncompatibleRequirementDiagnostic>(Assert.Single(diagnostics).Payload);
    }

    [Fact]
    public async Task RequiredLanguagesRequirement_MissingAlternativeGroups_ReportsEachUnsatisfiedGroup()
    {
        using var provider = CreateProvider(out _);
        var factory = provider.GetRequiredService<KafeObjectFactory>();
        var target = factory.Wrap(LocalizedString.Create((IReadOnlyDictionary<string, string>)new Dictionary<string, string>
        {
            ["en"] = "English only"
        }));
        var requirement = new RequiredLanguagesRequirement([["en"], ["cs", "sk"]], []);

        var diagnostics = await Validate(provider, requirement, target);

        var diagnostic = Assert.IsType<MissingLanguageDiagnostic>(Assert.Single(diagnostics).Payload);
        Assert.Equal(["cs", "sk"], diagnostic.Languages);
    }

    [Fact]
    public async Task RequiredLanguagesRequirement_AlternativeSatisfiedBySlovak_ReturnsNoDiagnostic()
    {
        using var provider = CreateProvider(out _);
        var factory = provider.GetRequiredService<KafeObjectFactory>();
        var target = factory.Wrap(LocalizedString.Create((IReadOnlyDictionary<string, string>)new Dictionary<string, string>
        {
            ["en"] = "English",
            ["sk"] = "Slovak"
        }));
        var requirement = new RequiredLanguagesRequirement([["en"], ["cs", "sk"]], []);

        var diagnostics = await Validate(provider, requirement, target);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task RequiredLanguagesRequirement_MissingBothGroups_ReportsBothGroups()
    {
        using var provider = CreateProvider(out _);
        var factory = provider.GetRequiredService<KafeObjectFactory>();
        var target = factory.Wrap(LocalizedString.Create((IReadOnlyDictionary<string, string>)new Dictionary<string, string>
        {
            ["de"] = "German"
        }));
        var requirement = new RequiredLanguagesRequirement([["en"], ["cs", "sk"]], []);

        var diagnostics = await Validate(provider, requirement, target);

        Assert.Equal(2, diagnostics.Length);
        Assert.Equal(
            ["en", "cs|sk"],
            diagnostics.Select(d => string.Join("|", Assert.IsType<MissingLanguageDiagnostic>(d.Payload).Languages)));
    }

    [Fact]
    public async Task RequiredLanguagesRequirement_WhitespaceTranslation_DoesNotSatisfyInclude()
    {
        using var provider = CreateProvider(out _);
        var factory = provider.GetRequiredService<KafeObjectFactory>();
        var target = factory.Wrap(LocalizedString.Create((IReadOnlyDictionary<string, string>)new Dictionary<string, string>
        {
            ["en"] = "   "
        }));
        var requirement = new RequiredLanguagesRequirement([["en"]], []);

        var diagnostics = await Validate(provider, requirement, target);

        Assert.IsType<MissingLanguageDiagnostic>(Assert.Single(diagnostics).Payload);
    }

    [Fact]
    public async Task RequiredLanguagesRequirement_BannedLanguagePresent_ReportsNotAllowed()
    {
        using var provider = CreateProvider(out _);
        var factory = provider.GetRequiredService<KafeObjectFactory>();
        var target = factory.Wrap(LocalizedString.Create((IReadOnlyDictionary<string, string>)new Dictionary<string, string>
        {
            ["en"] = "English",
            ["de"] = "German"
        }));
        var requirement = new RequiredLanguagesRequirement([["en"]], ["de"]);

        var diagnostics = await Validate(provider, requirement, target);

        var diagnostic = Assert.IsType<LanguageNotAllowedDiagnostic>(Assert.Single(diagnostics).Payload);
        Assert.Equal("de", diagnostic.Language);
    }

    [Fact]
    public async Task EachItemRequirement_ArrayWithInvalidElement_ValidatesEveryElement()
    {
        using var provider = CreateProvider(out var shards);
        var factory = provider.GetRequiredService<KafeObjectFactory>();
        var videoRef = AddShard(provider, shards, CreateShard(MediaInfo(20_000_000), factory));
        var imageRef = AddShard(provider, shards, CreateShard(ImageInfo(1920, 1080), factory));
        var target = factory.Wrap(ImmutableArray.Create(videoRef, imageRef));
        var requirement = new EachItemRequirement([
            factory.Wrap(new ShardPayloadTypeRequirement([MediaMod.Types.Shard.Media]))
        ]);

        var diagnostics = await Validate(provider, requirement, target);

        Assert.IsType<IncompatibleRequirementDiagnostic>(Assert.Single(diagnostics).Payload);
    }

    [Fact]
    public async Task AuthorHasRoleRequirement_AuthorWithoutRole_ReportsDiagnostic()
    {
        using var provider = CreateProvider(out _);
        var factory = provider.GetRequiredService<KafeObjectFactory>();
        var target = factory.Wrap(new AuthorReference(null, "Role-less author", []));

        var diagnostics = await Validate(provider, new AuthorHasRoleRequirement(), target);

        var diagnostic = Assert.IsType<AuthorHasNoRolesDiagnostic>(Assert.Single(diagnostics).Payload);
        Assert.Equal("Role-less author", diagnostic.AuthorDisplayName);
    }

    [Fact]
    public async Task AuthorHasRoleRequirement_AuthorWithRole_ReturnsNoDiagnostic()
    {
        using var provider = CreateProvider(out _);
        var factory = provider.GetRequiredService<KafeObjectFactory>();
        var target = factory.Wrap(new AuthorReference(null, "Director", ["director"]));

        var diagnostics = await Validate(provider, new AuthorHasRoleRequirement(), target);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task EachItemRequirement_MultipleAuthorsWithoutRoles_ReportsEveryAuthor()
    {
        using var provider = CreateProvider(out _);
        var factory = provider.GetRequiredService<KafeObjectFactory>();
        var target = factory.Wrap(ImmutableArray.Create(
            new AuthorReference(null, "First", []),
            new AuthorReference(null, "Second", ["director"]),
            new AuthorReference(null, "Third", [])));
        var requirement = new EachItemRequirement([factory.Wrap(new AuthorHasRoleRequirement())]);

        var diagnostics = await Validate(provider, requirement, target);

        Assert.Equal(2, diagnostics.Length);
        Assert.Equal(
            ["First", "Third"],
            diagnostics.Select(d => Assert.IsType<AuthorHasNoRolesDiagnostic>(d.Payload).AuthorDisplayName));
    }

    [Fact]
    public async Task RequiredAuthorRolesRequirement_MissingRoles_ReportsOnlyMissingRoles()
    {
        using var provider = CreateProvider(out _);
        var factory = provider.GetRequiredService<KafeObjectFactory>();
        var target = factory.Wrap(ImmutableArray.Create(
            new AuthorReference(null, "Director", ["director"]),
            new AuthorReference(null, "Writer", ["story"])));
        string[] requiredRoles = ["director", "story", "screenwriter", "producer"];

        var diagnostics = await Validate(
            provider,
            new RequiredAuthorRolesRequirement([.. requiredRoles]),
            target);

        var diagnostic = Assert.IsType<MissingRequiredAuthorRolesDiagnostic>(Assert.Single(diagnostics).Payload);
        Assert.Equal(requiredRoles, diagnostic.RequiredRoles);
        Assert.Equal(["screenwriter", "producer"], diagnostic.MissingRoles);
    }

    [Fact]
    public async Task RequiredAuthorRolesRequirement_EmptyAuthorArray_ReportsEveryRequiredRole()
    {
        using var provider = CreateProvider(out _);
        var factory = provider.GetRequiredService<KafeObjectFactory>();
        var target = factory.Wrap(ImmutableArray<AuthorReference>.Empty);
        string[] requiredRoles = ["director", "story", "screenwriter", "producer"];

        var diagnostics = await Validate(
            provider,
            new RequiredAuthorRolesRequirement([.. requiredRoles]),
            target);

        var diagnostic = Assert.IsType<MissingRequiredAuthorRolesDiagnostic>(Assert.Single(diagnostics).Payload);
        Assert.Equal(requiredRoles, diagnostic.MissingRoles);
    }

    [Fact]
    public async Task RequiredAuthorRolesRequirement_UnionContainsAllRoles_ReturnsNoDiagnostic()
    {
        using var provider = CreateProvider(out _);
        var factory = provider.GetRequiredService<KafeObjectFactory>();
        var target = factory.Wrap(ImmutableArray.Create(
            new AuthorReference(null, "First", ["director", "story"]),
            new AuthorReference(null, "Second", ["screenwriter", "producer"])));

        var diagnostics = await Validate(
            provider,
            new RequiredAuthorRolesRequirement(["director", "story", "screenwriter", "producer"]),
            target);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task StringLengthRequirement_PlainStringTooShort_OmitsLanguage()
    {
        using var provider = CreateProvider(out _);
        var factory = provider.GetRequiredService<KafeObjectFactory>();

        var diagnostics = await Validate(
            provider,
            new StringLengthRequirement(3, null),
            factory.Wrap("x"));

        var diagnostic = Assert.IsType<StringTooShortDiagnostic>(Assert.Single(diagnostics).Payload);
        Assert.Null(diagnostic.Language);
        Assert.DoesNotContain("language", diagnostics[0].ToLocalizedString().Invariant);
    }

    [Fact]
    public async Task StringLengthRequirement_PlainStringTooLong_OmitsLanguage()
    {
        using var provider = CreateProvider(out _);
        var factory = provider.GetRequiredService<KafeObjectFactory>();

        var diagnostics = await Validate(
            provider,
            new StringLengthRequirement(null, 3),
            factory.Wrap("long"));

        var diagnostic = Assert.IsType<StringTooLongDiagnostic>(Assert.Single(diagnostics).Payload);
        Assert.Null(diagnostic.Language);
        Assert.DoesNotContain("language", diagnostics[0].ToLocalizedString().Invariant);
    }

    [Fact]
    public async Task StringLengthRequirement_LocalizedStringTooShort_ReportsShortestLanguage()
    {
        using var provider = CreateProvider(out _);
        var factory = provider.GetRequiredService<KafeObjectFactory>();
        var value = LocalizedString.Create((IReadOnlyDictionary<string, string>)new Dictionary<string, string>
        {
            ["en"] = "long",
            ["cs"] = "x"
        });

        var diagnostics = await Validate(
            provider,
            new StringLengthRequirement(3, null),
            factory.Wrap(value));

        var diagnostic = Assert.IsType<StringTooShortDiagnostic>(Assert.Single(diagnostics).Payload);
        Assert.Equal("cs", diagnostic.Language);
        Assert.Contains("in language 'cs'", diagnostics[0].ToLocalizedString().Invariant);
    }

    [Fact]
    public async Task StringLengthRequirement_LocalizedStringTooLong_ReportsLongestLanguage()
    {
        using var provider = CreateProvider(out _);
        var factory = provider.GetRequiredService<KafeObjectFactory>();
        var value = LocalizedString.Create((IReadOnlyDictionary<string, string>)new Dictionary<string, string>
        {
            ["en"] = "long",
            ["cs"] = "x"
        });

        var diagnostics = await Validate(
            provider,
            new StringLengthRequirement(null, 3),
            factory.Wrap(value));

        var diagnostic = Assert.IsType<StringTooLongDiagnostic>(Assert.Single(diagnostics).Payload);
        Assert.Equal("en", diagnostic.Language);
        Assert.Contains("in language 'en'", diagnostics[0].ToLocalizedString().Invariant);
    }

    [Fact]
    public async Task ShardRequirement_ShardReferenceArray_ReportsIncompatibility()
    {
        using var provider = CreateProvider(out var shards);
        var factory = provider.GetRequiredService<KafeObjectFactory>();
        var video = CreateShard(MediaInfo(20_000_000), factory) with { MimeType = "video/mp4" };
        var image = CreateShard(ImageInfo(1920, 1080), factory) with { MimeType = "image/png" };
        var videoRef = AddShard(provider, shards, video);
        var imageRef = AddShard(provider, shards, image);
        var target = factory.Wrap(ImmutableArray.Create(videoRef, imageRef));
        var requirement = new ShardMimeTypeRequirement(["video/mp4"], []);

        var diagnostics = await Validate(provider, requirement, target);

        Assert.IsType<IncompatibleRequirementDiagnostic>(Assert.Single(diagnostics).Payload);
    }

    [Fact]
    public async Task ArrayLengthRequirement_CountOutsideBounds_ReportsActualAndBounds()
    {
        using var provider = CreateProvider(out _);
        var factory = provider.GetRequiredService<KafeObjectFactory>();
        var target = factory.Wrap(ImmutableArray.Create(
            new AuthorReference(null, "One", []),
            new AuthorReference(null, "Two", [])));

        var diagnostics = await Validate(provider, new ArrayLengthRequirement(3, 5), target);

        var diagnostic = Assert.IsType<InvalidArrayLengthDiagnostic>(Assert.Single(diagnostics).Payload);
        Assert.Equal(2, diagnostic.Actual);
        Assert.Equal(3, diagnostic.Min);
        Assert.Equal(5, diagnostic.Max);
    }

    [Fact]
    public async Task MediaAspectRatioRequirement_ImageOutsideTolerance_ReportsInvalidRatio()
    {
        using var provider = CreateProvider(out var shards);
        var factory = provider.GetRequiredService<KafeObjectFactory>();
        var reference = AddShard(provider, shards, CreateShard(ImageInfo(1000, 1000), factory));

        var diagnostics = await Validate(provider, new MediaAspectRatioRequirement("4:3", "16:9"), reference);

        var diagnostic = Assert.IsType<MediaAspectRatioNotAllowedDiagnostic>(Assert.Single(diagnostics).Payload);
        Assert.Equal(1.0, diagnostic.AspectRatio);
    }

    [Fact]
    public async Task MediaAspectRatioRequirement_BoundaryWithinTolerance_ReportsNoDiagnostic()
    {
        using var provider = CreateProvider(out var shards);
        var factory = provider.GetRequiredService<KafeObjectFactory>();
        var reference = AddShard(provider, shards, CreateShard(ImageInfo(16_000, 8_998), factory));

        var diagnostics = await Validate(provider, new MediaAspectRatioRequirement("4:3", "16:9"), reference);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task MediaShorterSideRequirement_ValidImage_DoesNotRequireVideoPayload()
    {
        using var provider = CreateProvider(out var shards);
        var factory = provider.GetRequiredService<KafeObjectFactory>();
        var reference = AddShard(provider, shards, CreateShard(ImageInfo(1920, 1080), factory));

        var diagnostics = await Validate(provider, new MediaShorterSideRequirement(1080), reference);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task MediaShorterSideRequirement_UnknownVideoDimensions_SkipsCheck()
    {
        using var provider = CreateProvider(out var shards);
        var factory = provider.GetRequiredService<KafeObjectFactory>();
        var media = MediaInfo(20_000_000) with
        {
            VideoStreams = [new VideoStreamInfo("h264", null, null, null, 25)]
        };
        var reference = AddShard(provider, shards, CreateShard(media, factory));

        var diagnostics = await Validate(provider, new MediaShorterSideRequirement(1080), reference);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task MediaStreamCountRequirement_MultipleAudioStreams_ReportsActualCount()
    {
        using var provider = CreateProvider(out var shards);
        var factory = provider.GetRequiredService<KafeObjectFactory>();
        var audio = new AudioStreamInfo("aac", 192_000, 2, 48_000);
        var media = MediaInfo(20_000_000) with { AudioStreams = [audio, audio] };
        var reference = AddShard(provider, shards, CreateShard(media, factory));

        var diagnostics = await Validate(
            provider,
            new MediaStreamCountRequirement(1, 1, MediaStreamKind.Audio),
            reference);

        var diagnostic = Assert.IsType<MediaStreamCountNotAllowedDiagnostic>(Assert.Single(diagnostics).Payload);
        Assert.Equal(2, diagnostic.Actual);
        Assert.Equal(MediaStreamKind.Audio, diagnostic.Kind);
    }

    [Fact]
    public async Task MediaBitrateRequirement_AudioStreamWithoutVideoStream_ChecksAudioBitrate()
    {
        using var provider = CreateProvider(out var shards);
        var factory = provider.GetRequiredService<KafeObjectFactory>();
        var media = MediaInfo(20_000_000) with
        {
            VideoStreams = [],
            AudioStreams = [new AudioStreamInfo("aac", 96_000, 2, 48_000)]
        };
        var reference = AddShard(provider, shards, CreateShard(media, factory));

        var diagnostics = await Validate(
            provider,
            new MediaBitrateRequirement(192_000, null, MediaBitrateKind.Audio),
            reference);

        Assert.IsType<AudioBitrateTooLowDiagnostic>(Assert.Single(diagnostics).Payload);
    }

    [Fact]
    public async Task SubtitlesCodecRequirement_UnsupportedCodec_ReportsDiagnostic()
    {
        using var provider = CreateProvider(out var shards);
        var factory = provider.GetRequiredService<KafeObjectFactory>();
        var reference = AddShard(provider, shards, CreateShard(
            new SubtitlesInfo(".vtt", "text/vtt", "en", "webvtt", null, false),
            factory
        ));

        var diagnostics = await Validate(
            provider,
            new SubtitlesCodecRequirement(["subrip"], []),
            reference);

        var diagnostic = Assert.IsType<SubtitleCodecNotAllowedDiagnostic>(Assert.Single(diagnostics).Payload);
        Assert.Equal("webvtt", diagnostic.Codec);
        Assert.Equal(["subrip"], diagnostic.AllowedCodecs);
        Assert.Equal(0, diagnostic.StreamIndex);
    }

    [Fact]
    public async Task SubtitlesCodecRequirement_AllowedCodec_ReturnsNoDiagnostic()
    {
        using var provider = CreateProvider(out var shards);
        var factory = provider.GetRequiredService<KafeObjectFactory>();
        var reference = AddShard(provider, shards, CreateShard(
            new SubtitlesInfo(".srt", "application/x-subrip", "en", "subrip", null, false),
            factory
        ));

        var diagnostics = await Validate(
            provider,
            new SubtitlesCodecRequirement(["subrip"], []),
            reference);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task ShardLinkRequirement_ValidSubtitleLink_ReturnsNoDiagnostic()
    {
        using var provider = CreateProvider(out var shards);
        var factory = provider.GetRequiredService<KafeObjectFactory>();
        var subtitlesRef = AddShard(provider, shards, CreateShard(
            new SubtitlesInfo(".srt", "application/x-subrip", "en", "subrip", null, false),
            factory
        ) with { MimeType = "application/x-subrip" });
        var video = CreateShard(MediaInfo(20_000_000), factory) with
        {
            Links = [new ShardLink(subtitlesRef.ShardId.ToString(), factory.Wrap(new SubtitlesShardLink()))]
        };
        var videoRef = AddShard(provider, shards, video);

        var diagnostics = await Validate(provider, SubtitlesLinkRequirement(factory), videoRef);

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task ShardLinkRequirement_MissingSubtitleLink_ReportsInvalidCount()
    {
        using var provider = CreateProvider(out var shards);
        var factory = provider.GetRequiredService<KafeObjectFactory>();
        var videoRef = AddShard(provider, shards, CreateShard(MediaInfo(20_000_000), factory));

        var diagnostics = await Validate(provider, SubtitlesLinkRequirement(factory), videoRef);

        var diagnostic = Assert.IsType<InvalidShardLinkCountDiagnostic>(Assert.Single(diagnostics).Payload);
        Assert.Equal(0, diagnostic.Actual);
        Assert.Equal(1, diagnostic.Min);
        Assert.Equal(1, diagnostic.Max);
    }

    [Fact]
    public async Task ShardLinkRequirement_InvalidLinkedSubtitle_AppliesNestedRequirements()
    {
        using var provider = CreateProvider(out var shards);
        var factory = provider.GetRequiredService<KafeObjectFactory>();
        var subtitlesRef = AddShard(provider, shards, CreateShard(
            new SubtitlesInfo(".vtt", "text/vtt", "en", "webvtt", null, false),
            factory
        ) with { MimeType = "text/vtt" });
        var video = CreateShard(MediaInfo(20_000_000), factory) with
        {
            Links = [new ShardLink(subtitlesRef.ShardId.ToString(), factory.Wrap(new SubtitlesShardLink()))]
        };
        var videoRef = AddShard(provider, shards, video);

        var diagnostics = await Validate(provider, SubtitlesLinkRequirement(factory), videoRef);

        Assert.IsType<ShardMimeTypeNotAllowedDiagnostic>(Assert.Single(diagnostics).Payload);
    }

    [Fact]
    public async Task VideoSubtitlesRequirement_NonEnglishTrack_ReportsUnsupportedLanguage()
    {
        using var provider = CreateProvider(out var shards);
        var factory = provider.GetRequiredService<KafeObjectFactory>();
        var media = MediaInfo(20_000_000) with
        {
            SubtitleStreams = [new SubtitleStreamInfo("cs", "subrip", null)]
        };
        var reference = AddShard(provider, shards, CreateShard(media, factory));

        var diagnostics = await Validate(provider, new VideoSubtitlesRequirement("en"), reference);

        var diagnostic = Assert.IsType<SubtitleLanguageNotAllowedDiagnostic>(Assert.Single(diagnostics).Payload);
        Assert.Equal("cs", diagnostic.Language);
        Assert.Equal("en", diagnostic.RequiredLanguage);
    }

    [Fact]
    public async Task FestivalFilmRequirement_EmptyShardArray_ReportsIncompatibility()
    {
        using var provider = CreateProvider(out _);
        var factory = provider.GetRequiredService<KafeObjectFactory>();
        var target = factory.Wrap(ImmutableArray<ShardReference>.Empty);
        var requirements = LegacyBlueprintsCorrection.GetFffimu27Blueprint(factory)
            .Properties[LegacyBlueprintsCorrection.FilmProp]
            .Requirements;
        var diagnostics = new List<Diagnostic>();

        foreach (var requirement in requirements)
        {
            diagnostics.AddRange(await Validate(provider, (IRequirement)requirement.Value, target));
        }

        Assert.Contains(diagnostics, d => d.Payload is IncompatibleRequirementDiagnostic);
        Assert.DoesNotContain(diagnostics, d => d.Payload is InvalidArrayLengthDiagnostic);
    }

    [Fact]
    public async Task RequirementValidator_MissingOptionalProperty_DoesNotReportMissingProperty()
    {
        using var provider = CreateProvider(out _);
        var target = ArtifactInfo.Create();
        var factory = provider.GetRequiredService<KafeObjectFactory>();
        var blueprint = new BlueprintInfo(
            Id: Hrib.Create().ToString(),
            CreationMethod: CreationMethod.Unknown,
            CreatedAt: default,
            OrganizationId: null,
            Name: LocalizedString.CreateInvariant("Optional shard array"),
            Description: null,
            AllowAdditionalProperties: false,
            Properties: new Dictionary<string, BlueprintProperty>
            {
                ["Textures"] = new(
                    name: LocalizedString.CreateInvariant("Textures"),
                    requirements: [factory.Wrap(new ArrayLengthRequirement(0, null))])
            }.ToImmutableDictionary());

        using var scope = provider.CreateScope();
        var report = await scope.ServiceProvider.GetRequiredService<RequirementValidator>()
            .ValidateArtifact(target, blueprint, TestContext.Current.CancellationToken);

        Assert.Empty(report.Diagnostics);
    }

    [Fact]
    public async Task RequirementValidator_MissingRequiredProperty_ReportsMissingProperty()
    {
        using var provider = CreateProvider(out _);
        var target = ArtifactInfo.Create();
        var factory = provider.GetRequiredService<KafeObjectFactory>();
        var blueprint = new BlueprintInfo(
            Id: Hrib.Create().ToString(),
            CreationMethod: CreationMethod.Unknown,
            CreatedAt: default,
            OrganizationId: null,
            Name: LocalizedString.CreateInvariant("Required shard array"),
            Description: null,
            AllowAdditionalProperties: false,
            Properties: new Dictionary<string, BlueprintProperty>
            {
                ["Textures"] = new(
                    name: LocalizedString.CreateInvariant("Textures"),
                    requirements: [factory.Wrap(new RequiredRequirement())])
            }.ToImmutableDictionary());

        using var scope = provider.CreateScope();
        var report = await scope.ServiceProvider.GetRequiredService<RequirementValidator>()
            .ValidateArtifact(target, blueprint, TestContext.Current.CancellationToken);

        var diagnostic = Assert.Single(report.Diagnostics);
        Assert.IsType<MissingArtifactPropertyDiagnostic>(diagnostic.Payload);
        Assert.NotNull(diagnostic.ParameterPath);
        Assert.Equal("/Properties/Textures", diagnostic.ParameterPath.ToJsonPointer());
    }

    [Fact]
    public async Task RequirementValidator_MultipleViolationsForOneProperty_FlattensDiagnosticsIntoReport()
    {
        using var provider = CreateProvider(out _);
        var factory = provider.GetRequiredService<KafeObjectFactory>();
        const string propertyName = "Text";
        var target = ArtifactInfo.Create() with
        {
            Properties = new Dictionary<string, KafeObject>
            {
                [propertyName] = factory.Wrap("value")
            }.ToImmutableDictionary()
        };
        var blueprint = new BlueprintInfo(
            Id: Hrib.Create().ToString(),
            CreationMethod: CreationMethod.Unknown,
            CreatedAt: default,
            OrganizationId: null,
            Name: LocalizedString.CreateInvariant("Multiple violations"),
            Description: null,
            AllowAdditionalProperties: false,
            Properties: new Dictionary<string, BlueprintProperty>
            {
                [propertyName] = new(
                    name: LocalizedString.CreateInvariant("Text"),
                    description: null,
                    requirements:
                    [
                        factory.Wrap(new ArrayLengthRequirement(1, null)),
                        factory.Wrap(new ArrayLengthRequirement(2, 3))
                    ])
            }.ToImmutableDictionary());

        using var scope = provider.CreateScope();
        var report = await scope.ServiceProvider.GetRequiredService<RequirementValidator>()
            .ValidateArtifact(target, blueprint, TestContext.Current.CancellationToken);

        Assert.Equal(2, report.Diagnostics.Length);
        Assert.All(report.Diagnostics, diagnostic =>
        {
            Assert.IsType<IncompatibleRequirementDiagnostic>(diagnostic.Payload);
            Assert.NotNull(diagnostic.ParameterPath);
            Assert.Equal("/Properties/Text", diagnostic.ParameterPath.ToJsonPointer());
        });
    }

    [Fact]
    public async Task RequiredRequirement_InvalidKafeObject_ReportsRequiredValue()
    {
        using var provider = CreateProvider(out _);

        var diagnostics = await Validate(provider, new RequiredRequirement(), KafeObject.Invalid);

        Assert.IsType<RequiredDiagnostic>(Assert.Single(diagnostics).Payload);
    }

    [Fact]
    public async Task RequirementValidator_NoViolations_ReturnsNoDiagnostics()
    {
        using var provider = CreateProvider(out _);
        var artifact = ArtifactInfo.Create();
        var blueprint = new BlueprintInfo(
            Id: Hrib.Create().ToString(),
            CreationMethod: CreationMethod.Unknown,
            CreatedAt: default,
            OrganizationId: null,
            Name: LocalizedString.CreateInvariant("Empty blueprint"),
            Description: null,
            Properties: ImmutableDictionary<string, BlueprintProperty>.Empty,
            AllowAdditionalProperties: true);

        using var scope = provider.CreateScope();
        var report = await scope.ServiceProvider.GetRequiredService<RequirementValidator>()
            .ValidateArtifact(artifact, blueprint, TestContext.Current.CancellationToken);

        Assert.Empty(report.Diagnostics);
    }

    [Fact]
    public void VideoConversionShardLink_JsonRoundTrip_PreservesVideoConversionId()
    {
        using var provider = CreateProvider(out _);
        var registry = provider.GetRequiredService<KafeTypeRegistry>();
        var factory = provider.GetRequiredService<KafeObjectFactory>();
        var options = new JsonSerializerOptions();
        options.Converters.Add(new HribJsonConverter());
        options.Converters.Add(new KafeTypeJsonConverter(registry));
        options.Converters.Add(new KafeObjectJsonConverterFactory(registry));
        var conversionId = Hrib.Create();
        var wrapped = factory.Wrap(new VideoConversionShardLink(conversionId));

        var json = JsonSerializer.Serialize(wrapped, options);
        var deserialized = JsonSerializer.Deserialize<KafeObject>(json, options);

        var link = Assert.IsType<VideoConversionShardLink>(deserialized.Value);
        Assert.Equal(conversionId, link.VideoConversionId);
    }

    [Fact]
    public async Task PigeonsHomeworkRequirement_InvalidPayload_ReportsIncompatibility()
    {
        using var provider = CreateProvider(out var shards);
        var factory = provider.GetRequiredService<KafeObjectFactory>();
        var reference = AddShard(provider, shards, CreateShard(ImageInfo(100, 100), factory));

        var diagnostics = await Validate(
            provider,
            new PigeonsHomeworkRequirement("Homework 2 - Composition"),
            reference);

        Assert.IsType<IncompatibleRequirementDiagnostic>(Assert.Single(diagnostics).Payload);
    }

    [Fact]
    public async Task PigeonsHomeworkRequirement_ValidBlend_PassesHomeworkTypeToBlendService()
    {
        var http = new StubHttpClientFactory();
        using var provider = CreateProvider(out var shards, http);
        var factory = provider.GetRequiredService<KafeObjectFactory>();
        var options = provider.GetRequiredService<IOptions<StorageOptions>>().Value;
        options.ShardDirectories[MateMod.Types.Shard.Blend] = "blends";
        var blend = CreateShard(new BlendInfo(), factory);
        var path = Path.Combine(options.ArchiveDirectory, "blends", blend.Id, "original.blend");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllTextAsync(path, "blend", TestContext.Current.CancellationToken);
        var reference = AddShard(provider, shards, blend);

        var diagnostics = await Validate(
            provider,
            new PigeonsHomeworkRequirement("Homework 2 - Composition"),
            reference);

        Assert.Empty(diagnostics);
        Assert.Equal("Homework 2 - Composition", http.Request?.HomeworkType);
    }

    [Fact]
    public void PigeonsDiagnostics_StaticRegistration_RegistersPayloadTypes()
    {
        using var provider = CreateProvider(out _);
        var registry = provider.GetRequiredService<KafeTypeRegistry>();

        foreach (var type in new[]
        {
            typeof(PigeonsFailedToRunDiagnostic),
            typeof(PigeonsTestDiagnostic),
            typeof(PigeonsValidationFailedDiagnostic)
        })
        {
            var kafeType = registry.RequireType(type);
            registry.RequireDiagnosticDescriptor(kafeType);
        }
    }

    [Fact]
    public void BlendService_MissingPigeonsResult_ReportsMissingTestResult()
    {
        var result = BlendService.ValidatePigeons(new PigeonsTestResponse(Tests: null));

        Assert.True(result.HasError);
        Assert.IsType<MissingPigeonsTestResultDiagnostic>(Assert.Single(result.Diagnostic.Value.Children).Payload);
    }

    [Fact]
    public void BlendService_PigeonsExecutionError_ReportsFailedToRun()
    {
        var result = BlendService.ValidatePigeons(new PigeonsTestResponse(
            Tests: [],
            Error: "No valid homework type found for the provided project group."));

        Assert.True(result.HasError);
        var error = Assert.IsType<PigeonsFailedToRunDiagnostic>(Assert.Single(result.Diagnostic.Value.Children).Payload);
        Assert.Equal("No valid homework type found for the provided project group.", error.Error);
    }

    [Fact]
    public void BlendService_PigeonsTestStatuses_MapToDiagnosticSeverities()
    {
        var result = BlendService.ValidatePigeons(new PigeonsTestResponse(
        [
            new PigeonsTestInfo("ok", "OK", null, null, null),
            new PigeonsTestInfo("bad", "ERROR", null, null, null)
        ]));

        Assert.True(result.HasError);
        Assert.Equal(
            [DiagnosticSeverity.Info, DiagnosticSeverity.Error],
            result.Diagnostic.Value.Children.Select(c => c.Severity));
    }

    [Fact]
    public void BlendService_ValidPigeonsTests_ReturnsNoDiagnostic()
    {
        var result = BlendService.ValidatePigeons(new PigeonsTestResponse(Tests: []));

        Assert.False(result.HasError);
    }

    [Fact]
    public void LegacyBlueprint_AllRequirements_AreRegisteredWithHandlers()
    {
        using var provider = CreateProvider(out _);
        var registry = provider.GetRequiredService<KafeTypeRegistry>();
        var factory = provider.GetRequiredService<KafeObjectFactory>();
        var requirements = LegacyBlueprintsCorrection.GetFffimu27Blueprint(factory)
            .Properties.Values.SelectMany(p => p.Requirements)
            .SelectMany(r => Flatten((IRequirement)r.Value))
            .ToArray();

        Assert.NotEmpty(requirements);
        foreach (var requirement in requirements)
        {
            var requirementMetadata = registry.RequireMetadata<RequirementTypeMetadata>(
                registry.RequireType(requirement.GetType()));
            Assert.False(
                requirementMetadata.HandlerTypes.IsDefaultOrEmpty,
                $"Requirement '{requirement.GetType().Name}' has no handlers.");
        }
    }

    private static ShardLinkRequirement SubtitlesLinkRequirement(KafeObjectFactory factory)
    {
        return new ShardLinkRequirement(
            MediaMod.Types.ShardLink.Subtitles,
            min: 1,
            max: 1,
            requirements:
            [
                factory.Wrap(new ShardPayloadTypeRequirement([MediaMod.Types.Shard.Subtitles])),
                factory.Wrap(new ShardMimeTypeRequirement(["application/x-subrip"]))
            ]
        );
    }

    private static IEnumerable<IRequirement> Flatten(IRequirement requirement)
    {
        yield return requirement;
        if (requirement is EachItemRequirement eachItem)
        {
            foreach (var nested in eachItem.Requirements.SelectMany(r => Flatten((IRequirement)r.Value)))
            {
                yield return nested;
            }
        }
        if (requirement is ShardLinkRequirement link)
        {
            foreach (var nested in link.Requirements.SelectMany(r => Flatten((IRequirement)r.Value)))
            {
                yield return nested;
            }
        }
    }

    private static MediaInfo MediaInfo(long bitrate)
    {
        return new MediaInfo(
            ".mp4",
            "mov,mp4,m4a,3gp,3g2,mj2",
            "video/mp4",
            1024,
            TimeSpan.FromSeconds(2),
            bitrate,
            [new VideoStreamInfo("h264", bitrate, 1920, 1080, 25)],
            [new AudioStreamInfo("aac", 192_000, 2, 48_000)],
            []);
    }

    private static ImageInfo ImageInfo(int width, int height)
    {
        return new ImageInfo(".png", "image/png", "png", width, height);
    }

    private static ShardInfo CreateShard(IShardPayload payload, KafeObjectFactory factory)
    {
        return new ShardInfo(
            Hrib.Create().ToString(),
            "sample.bin",
            CreationMethod.Api,
            DateTimeOffset.UtcNow,
            "application/octet-stream",
            1024,
            factory.Wrap(payload),
            []);
    }

    private static ShardReference AddShard(
        ServiceProvider provider,
        FakeShardRepository shards,
        ShardInfo shard)
    {
        shards.Items[(Hrib)shard.Id] = shard;
        return new ShardReference(shard.Id);
    }

    private static Task<ImmutableArray<Diagnostic>> Validate(
        ServiceProvider provider,
        IRequirement requirement,
        ShardReference reference)
    {
        return Validate(provider, requirement, provider.GetRequiredService<KafeObjectFactory>().Wrap(reference));
    }

    private static async Task<ImmutableArray<Diagnostic>> Validate(
        ServiceProvider provider,
        IRequirement requirement,
        KafeObject target)
    {
        using var scope = provider.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<RequirementValidator>()
            .ValidateRequirement(requirement, target, TestContext.Current.CancellationToken);
    }

    private static ServiceProvider CreateProvider(
        out FakeShardRepository shards,
        IHttpClientFactory? httpClientFactory = null)
    {
        var registry = new KafeTypeRegistry();
        var services = new ServiceCollection();
        var modRegistry = new ModRegistry(
            registry,
            new ConfigurationBuilder().AddInMemoryCollection().Build(),
            new TestHostEnvironment());
        modRegistry.Register(new CommonMod(), services);
        modRegistry.Register(new MediaMod(), services);
        modRegistry.Register(new MateMod(), services);
        registry.Freeze();

        shards = new FakeShardRepository();
        services.AddSingleton(registry);
        services.AddSingleton<KafeObjectFactory>();
        if (httpClientFactory is null)
        {
            services.AddHttpClient();
        }
        else
        {
            services.AddSingleton(httpClientFactory);
        }
        services.AddSingleton<StorageService>();
        services.AddSingleton<IOptions<StorageOptions>>(Options.Create(new StorageOptions
        {
            SecretsDirectory = "/tmp/kafe-validation",
            TempDirectory = "/tmp/kafe-validation",
            ArchiveDirectory = "/tmp/kafe-validation",
            GeneratedDirectory = "/tmp/kafe-validation"
        }));
        services.AddScoped<RequirementValidator>();
        services.AddSingleton<IReadById<IShard>>(shards);
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
    }

    private sealed class StubHttpClientFactory : IHttpClientFactory
    {
        private readonly StubHttpMessageHandler handler = new();

        public PigeonsTestRequest? Request => handler.Request;

        public HttpClient CreateClient(string name)
        {
            return new HttpClient(handler) { BaseAddress = new Uri("http://pigeons.test") };
        }
    }

    private sealed class StubHttpMessageHandler : HttpMessageHandler
    {
        public PigeonsTestRequest? Request { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            if (request.Content is not null)
            {
                var json = await request.Content.ReadAsStringAsync(cancellationToken);
                Request = JsonSerializer.Deserialize<PigeonsTestRequest>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            }
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"Tests\":[],\"Error\":null}")
            };
        }
    }

    private sealed class FakeShardRepository : IReadById<IShard>
    {
        public Dictionary<Hrib, IShard> Items { get; } = [];

        public Task<IShard?> Read(Hrib id, CancellationToken ct = default)
        {
            return Task.FromResult(Items.GetValueOrDefault(id));
        }
    }

    private sealed class TestHostEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Development;

        public string ApplicationName { get; set; } = "Kafe.Tests";

        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
