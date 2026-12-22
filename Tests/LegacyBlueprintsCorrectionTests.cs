using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Kafe.Data;
using Kafe.Data.Aggregates;
using Kafe.Data.Events;
using Kafe.Legacy.Corrections;
using Kafe.Media;
using Kafe.Media.Requirements;
using Kafe.Requirements;
using Kafe.Legacy.Requirements;
using Kafe.Mate.Requirements;
using Marten;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Kafe.Tests;

[Collection(Const.Collections.Api)]
public class LegacyBlueprintsCorrectionTests(ApiFixture fixture, ITestOutputHelper testOutput)
    : ApiTestBase(fixture, testOutput)
{
    [Fact]
    public async Task LegacyBlueprintsCorrection_NoProjects_DoesNotInsertBlueprints()
    {
        var ct = TestContext.Current.CancellationToken;
        await Store.Advanced.Clean.DeleteAllDocumentsAsync(ct);
        await Store.Advanced.Clean.DeleteAllEventDataAsync(ct);
        await using var db = Store.IdentitySession();
        Assert.Empty(await db.Events.QueryAllRawEvents().ToListAsync(ct));
        Assert.Empty(await db.Query<ProjectInfo>().ToListAsync(ct));
        var correction = CreateCorrection();

        await correction.Apply(db, ct);
        Assert.Empty(db.PendingChanges.AllChangedFor<ProjectInfo>());
        Assert.Empty(db.PendingChanges.AllChangedFor<ProjectGroupInfo>());
        await db.SaveChangesAsync(ct);

        Assert.Empty(await db.Query<ProjectInfo>().ToListAsync(ct));
        Assert.Empty(await db.Query<BlueprintInfo>().ToListAsync(ct));
    }

    [Fact]
    public async Task LegacyBlueprintsCorrection_ExistingProjects_UpsertsBlueprintsAndAssignsEligibleGroups()
    {
        var ct = TestContext.Current.CancellationToken;
        await SeedLegacyOrganizations();
        const string projectId = "legacyproj1";
        await using (var setup = Store.IdentitySession())
        {
            setup.Events.StartStream<ProjectInfo>(
                projectId,
                new ProjectCreated(
                    ProjectId: projectId,
                    OwnerId: null,
                    CreationMethod.Manual,
                    ProjectGroupId: TestSeedData.Group1Hrib,
                    ArtifactId: null
                )
            );
            await setup.SaveChangesAsync(ct);
        }

        await using var db = Store.IdentitySession();
        var correction = CreateCorrection();
        await correction.Apply(db, ct);
        await db.SaveChangesAsync(ct);

        var blueprints = await db.Query<BlueprintInfo>().ToListAsync(ct);
        Assert.Contains(blueprints, b => b.Id == LegacyBlueprintsCorrection.WmaBlueprintId.ToString());
        var festival = Assert.Single(blueprints, b => b.Id == LegacyBlueprintsCorrection.FfffimuBlueprint27Id.ToString());
        var festivalEvents = await db.Events.QueryAllRawEvents()
            .Where(e => e.StreamKey == festival.Id)
            .OrderBy(e => e.Version)
            .ToListAsync(ct);
        Assert.Collection(
            festivalEvents,
            e => Assert.IsType<BlueprintCreated>(e.Data),
            e => Assert.IsType<BlueprintPropertiesSet>(e.Data));
        var group = await db.Events.AggregateStreamAsync<ProjectGroupInfo>(TestSeedData.Group1Hrib, token: ct);
        Assert.Null(group?.BlueprintId);
        Assert.Equal(LegacyBlueprintsCorrection.FfffimuBlueprint27Id.ToString(), festival.Id);
    }

    [Fact]
    public void LegacyBlueprintsCorrection_FestivalMetadataFields_UseSupportedScalarTypes()
    {
        var blueprint = LegacyBlueprintsCorrection.GetFffimu27Blueprint(
            Host.Server.Services.GetRequiredService<KafeObjectFactory>());

        var unlimited = Assert.IsType<TypeRequirement>(Assert.Single(
            blueprint.Properties[LegacyBlueprintsCorrection.IsPublishedForUnlimitedTimeProp].Requirements,
            r => r.Value is TypeRequirement).Value);
        Assert.Contains(CommonMod.Types.Scalar.Boolean, unlimited.Include);
        Assert.IsType<TypeRequirement>(Assert.Single(
            blueprint.Properties[LegacyBlueprintsCorrection.AiUsageDeclarationProp].Requirements,
            r => r.Value is TypeRequirement).Value);
        Assert.IsType<TypeRequirement>(Assert.Single(
            blueprint.Properties[LegacyBlueprintsCorrection.HearAboutUsProp].Requirements,
            r => r.Value is TypeRequirement).Value);
    }

    [Theory]
    [InlineData(2023)]
    [InlineData(2024)]
    [InlineData(2025)]
    [InlineData(2026)]
    [InlineData(2027)]
    public void LegacyBlueprintsCorrection_FilmAndVideoAnnotationProperties_DeclareSingleShardReferences(int year)
    {
        var blueprint = GetFestivalBlueprint(year);

        AssertSingleShardReference(LegacyBlueprintsCorrection.FilmProp);
        if (blueprint.Properties.ContainsKey(LegacyBlueprintsCorrection.VideoAnnotationProp))
        {
            AssertSingleShardReference(LegacyBlueprintsCorrection.VideoAnnotationProp);
        }

        void AssertSingleShardReference(string propertyName)
        {
            var type = Assert.IsType<TypeRequirement>(Assert.Single(
                blueprint.Properties[propertyName].Requirements,
                r => r.Value is TypeRequirement).Value);
            Assert.Contains(CommonMod.Types.Scalar.ShardRef, type.Include);
        }
    }

    [Fact]
    public void LegacyBlueprintsCorrection_WmaVideosProperty_DeclaresArtifactReferenceArray()
    {
        var blueprint = LegacyBlueprintsCorrection.GetWmaBlueprint(
            Host.Server.Services.GetRequiredService<KafeObjectFactory>());

        var type = Assert.IsType<TypeRequirement>(Assert.Single(
            blueprint.Properties[LegacyBlueprintsCorrection.VideosProp].Requirements,
            r => r.Value is TypeRequirement).Value);
        Assert.Contains(CommonMod.Types.Scalar.ArtifactRef with { IsArray = true }, type.Include);
        var eachItem = Assert.IsType<EachItemRequirement>(Assert.Single(
            blueprint.Properties[LegacyBlueprintsCorrection.VideosProp].Requirements,
            r => r.Value is EachItemRequirement).Value);
        var blueprintRequirement = Assert.IsType<BlueprintRequirement>(eachItem.Requirements.Single().Value);
        Assert.Equal(LegacyBlueprintsCorrection.WmaFilmBlueprintId.ToString(), blueprintRequirement.BlueprintId);
    }

    [Theory]
    [InlineData(2023, LegacyBlueprintsCorrection.FilmProp)]
    [InlineData(2023, LegacyBlueprintsCorrection.VideoAnnotationProp)]
    [InlineData(2027, LegacyBlueprintsCorrection.FilmProp)]
    public void LegacyBlueprintsCorrection_SubtitleLinks_UseSubtitlesCodecRequirement(
        int year,
        string propertyName)
    {
        var link = Assert.IsType<ShardLinkRequirement>(Assert.Single(
            GetFestivalBlueprint(year).Properties[propertyName].Requirements,
            r => r.Value is ShardLinkRequirement).Value);

        Assert.IsType<SubtitlesCodecRequirement>(Assert.Single(
            link.Requirements,
            r => r.Value is SubtitlesCodecRequirement).Value);
        Assert.DoesNotContain(link.Requirements, r => r.Value is MediaStreamCodecRequirement);
    }

    [Theory]
    [InlineData(2026)]
    [InlineData(2027)]
    public void LegacyBlueprintsCorrection_ModernCrewProperties_RequireRoles(int year)
    {
        var requirements = GetFestivalBlueprint(year)
            .Properties[LegacyBlueprintsCorrection.CrewProp]
            .Requirements;

        var eachItem = Assert.IsType<EachItemRequirement>(Assert.Single(
            requirements,
            r => r.Value is EachItemRequirement).Value);
        Assert.Contains(eachItem.Requirements, r => r.Value is AuthorHasRoleRequirement);
        var requiredRoles = Assert.IsType<RequiredAuthorRolesRequirement>(Assert.Single(
            requirements,
            r => r.Value is RequiredAuthorRolesRequirement).Value);
        Assert.Equal(["director", "story", "screenwriter", "producer"], requiredRoles.RequiredRoles);
    }

    [Theory]
    [InlineData(2023)]
    [InlineData(2024)]
    [InlineData(2025)]
    public void LegacyBlueprintsCorrection_LegacyCrewProperties_DoNotRequireRoles(int year)
    {
        var requirements = GetFestivalBlueprint(year)
            .Properties[LegacyBlueprintsCorrection.CrewProp]
            .Requirements;

        Assert.DoesNotContain(requirements, r => r.Value is EachItemRequirement);
        Assert.DoesNotContain(requirements, r => r.Value is RequiredAuthorRolesRequirement);
    }

    [Fact]
    public void GetMateProjectBlueprint_MatchMateSettingsAndTemporaryBlueprint_ReturnsExpectedRequirements()
    {
        var blueprint = LegacyBlueprintsCorrection.GetMateBlueprint(
            Host.Server.Services.GetRequiredService<KafeObjectFactory>());

        var nameRequirements = blueprint.Properties[LegacyBlueprintsCorrection.NameProp].Requirements;
        var requiredLanguages = Assert.IsType<RequiredLanguagesRequirement>(Assert.Single(
            nameRequirements,
            r => r.Value is RequiredLanguagesRequirement).Value);
        Assert.Equal([Kafe.Const.InvariantCultureCode], Assert.Single(requiredLanguages.Include));
        Assert.Empty(requiredLanguages.Exclude);
        Assert.Contains(nameRequirements, r => r.Value is StringLengthRequirement { Min: 1, Max: 42 });
        Assert.Contains(
            blueprint.Properties[LegacyBlueprintsCorrection.DescriptionProp].Requirements,
            r => r.Value is StringLengthRequirement { Min: 0, Max: 10000 });
        var blendEachItem = Assert.IsType<EachItemRequirement>(Assert.Single(
            blueprint.Properties[LegacyBlueprintsCorrection.BlendProp].Requirements,
            r => r.Value is EachItemRequirement).Value);
        var homework = Assert.IsType<PigeonsHomeworkRequirement>(Assert.Single(
            blendEachItem.Requirements,
            r => r.Value is PigeonsHomeworkRequirement).Value);
        Assert.Equal("Homework 2 - Composition", homework.HomeworkType);
        Assert.Contains(
            blueprint.Properties[LegacyBlueprintsCorrection.BlendProp].Requirements,
            r => r.Value is ArrayLengthRequirement { Min: 1 });
        Assert.Contains(
            blueprint.Properties[LegacyBlueprintsCorrection.RenderedImagesProp].Requirements,
            r => r.Value is ArrayLengthRequirement { Min: 1 });
        Assert.Contains(
            blueprint.Properties[LegacyBlueprintsCorrection.RenderedAnimationsProp].Requirements,
            r => r.Value is ArrayLengthRequirement { Min: 0 });
        Assert.Contains(
            blueprint.Properties[LegacyBlueprintsCorrection.TexturesProp].Requirements,
            r => r.Value is ArrayLengthRequirement { Min: 0 });
    }

    [Fact]
    public void LegacyBlueprintsCorrection_LegacyMetadataProperties_RequireEnglishAndCzechOrSlovak()
    {
        var factory = Host.Server.Services.GetRequiredService<KafeObjectFactory>();
        var blueprints = new[]
        {
            GetFestivalBlueprint(2023),
            GetFestivalBlueprint(2024),
            GetFestivalBlueprint(2025),
            GetFestivalBlueprint(2026),
            GetFestivalBlueprint(2027)
        };

        foreach (var blueprint in blueprints)
        {
            foreach (var propertyName in new[]
            {
                LegacyBlueprintsCorrection.NameProp,
                LegacyBlueprintsCorrection.DescriptionProp
            })
            {
                var requirement = Assert.IsType<RequiredLanguagesRequirement>(Assert.Single(
                    blueprint.Properties[propertyName].Requirements,
                    r => r.Value is RequiredLanguagesRequirement).Value);
                Assert.Equal(["en"], requirement.Include[0]);
                Assert.Equal(["cs", "sk"], requirement.Include[1]);
                Assert.Empty(requirement.Exclude);
            }
            Assert.DoesNotContain(
                blueprint.Properties[LegacyBlueprintsCorrection.GenreProp].Requirements,
                r => r.Value is RequiredLanguagesRequirement);
        }
    }

    [Fact]
    public async Task LegacyBlueprintsCorrection_MateGroup_AssignsMateBlueprint()
    {
        var ct = TestContext.Current.CancellationToken;
        await SeedLegacyOrganizations();
        await using (var setup = Store.IdentitySession())
        {
            setup.Events.KafeAppend(
                TestSeedData.Group1Hrib,
                new ProjectGroupMovedToOrganization(TestSeedData.Group1Hrib, "mate-fimuni"));
            await setup.SaveChangesAsync(ct);
        }

        await using var db = Store.IdentitySession();
        await CreateCorrection().Apply(db, ct);
        await db.SaveChangesAsync(ct);

        var group = await db.Events.AggregateStreamAsync<ProjectGroupInfo>(
            TestSeedData.Group1Hrib,
            token: ct);
        Assert.Equal(LegacyBlueprintsCorrection.MateBlueprintId.ToString(), group?.BlueprintId);
    }

    [Fact]
    public async Task LegacyBlueprintsCorrection_MigratorOwnedProjectGroup_AssignsWmaBlueprint()
    {
        var ct = TestContext.Current.CancellationToken;
        await SeedLegacyOrganizations();
        const string projectId = "wmamigr0001";
        await using (var setup = Store.IdentitySession())
        {
            setup.Events.StartStream<ProjectInfo>(
                projectId,
                new ProjectCreated(
                    projectId,
                    OwnerId: null,
                    CreationMethod.Migrator,
                    TestSeedData.Group1Hrib,
                    ArtifactId: null));
            await setup.SaveChangesAsync(ct);
        }

        await using var db = Store.IdentitySession();
        await CreateCorrection().Apply(db, ct);
        await db.SaveChangesAsync(ct);

        var group = await db.Events.AggregateStreamAsync<ProjectGroupInfo>(
            TestSeedData.Group1Hrib,
            token: ct);
        Assert.Equal(LegacyBlueprintsCorrection.WmaBlueprintId.ToString(), group?.BlueprintId);
        Assert.Equal(8, await db.Query<BlueprintInfo>().CountAsync(ct));
    }

    [Theory]
    [InlineData(2023)]
    [InlineData(2024)]
    [InlineData(2025)]
    [InlineData(2026)]
    [InlineData(2027)]
    public async Task LegacyBlueprintsCorrection_FestivalDeadlineYear_AssignsMatchingBlueprint(int year)
    {
        var ct = TestContext.Current.CancellationToken;
        await SeedLegacyOrganizations();
        const string projectId = "festival001";
        await using (var setup = Store.IdentitySession())
        {
            setup.Events.StartStream<ProjectInfo>(
                projectId,
                new ProjectCreated(
                    projectId,
                    OwnerId: null,
                    CreationMethod.Manual,
                    TestSeedData.Group1Hrib,
                    ArtifactId: null));
            setup.Events.KafeAppend(
                TestSeedData.Group1Hrib,
                new ProjectGroupInfoChanged(
                    TestSeedData.Group1Hrib,
                    Name: LocalizedString.CreateInvariant(
                        $"{LegacyBlueprintsCorrection.FffimuGroupPrefixCs} #{year % 100:00}")));
            await setup.SaveChangesAsync(ct);
        }

        await using var db = Store.IdentitySession();
        await CreateCorrection().Apply(db, ct);
        await db.SaveChangesAsync(ct);

        var group = await db.Events.AggregateStreamAsync<ProjectGroupInfo>(
            TestSeedData.Group1Hrib,
            token: ct);
        Assert.Equal(GetFestivalBlueprint(year).Id, group?.BlueprintId);
    }

    [Theory]
    [InlineData(2023, 10_000_000, 20_000_000, "24", false)]
    [InlineData(2024, 10_000_000, 20_000_000, "24", false)]
    [InlineData(2025, 10_000_000, 20_000_000, "24,25", false)]
    [InlineData(2026, 10_000_000, 20_000_000, "24,25", false)]
    [InlineData(2027, 20_000_000, 100_000_000, "25,50", true)]
    public void FestivalProjectBlueprint_YearlyRequirements_MatchHistoricalFestivalRules(
        int year,
        int expectedMinBitrate,
        int expectedMaxBitrate,
        string expectedFramerates,
        bool has2027Changes)
    {
        var blueprint = GetFestivalBlueprint(year);
        Assert.Equal(year < 2026, blueprint.Properties.ContainsKey(LegacyBlueprintsCorrection.VideoAnnotationProp));
        var requirements = blueprint.Properties[LegacyBlueprintsCorrection.FilmProp].Requirements;

        var bitrate = Assert.IsType<MediaBitrateRequirement>(Assert.Single(
            requirements,
            r => r.Value is MediaBitrateRequirement { Kind: MediaBitrateKind.Total }).Value);
        Assert.Equal(expectedMinBitrate, bitrate.Min);
        Assert.Equal(expectedMaxBitrate, bitrate.Max);
        var framerate = Assert.IsType<VideoFramerateRequirement>(Assert.Single(
            requirements,
            r => r.Value is VideoFramerateRequirement).Value);
        Assert.Equal(expectedFramerates, string.Join(",", framerate.Include));
        var fileLength = Assert.IsType<ShardFileLengthRequirement>(Assert.Single(
            requirements,
            r => r.Value is ShardFileLengthRequirement).Value);
        Assert.Equal(has2027Changes ? 8L << 30 : 2L << 30, fileLength.Max);
        var videoCodecs = Assert.IsType<MediaStreamCodecRequirement>(Assert.Single(
            requirements,
            r => r.Value is MediaStreamCodecRequirement { Kind: MediaStreamKind.Video }).Value);
        if (has2027Changes)
        {
            Assert.Equal(["h264", "hevc"], videoCodecs.Include);
        }
        else
        {
            Assert.Equal(["h264", "mpeg4"], videoCodecs.Include);
        }
        Assert.Equal(!has2027Changes, requirements.Any(r => r.Value is MediaBitrateRequirement
        {
            Kind: MediaBitrateKind.Audio
        }));
        var mimeTypes = Assert.IsType<ShardMimeTypeRequirement>(Assert.Single(
            requirements,
            r => r.Value is ShardMimeTypeRequirement).Value);
        Assert.Equal(has2027Changes, mimeTypes.Include.Contains("video/quicktime"));
        var audioCodecs = Assert.IsType<MediaStreamCodecRequirement>(Assert.Single(
            requirements,
            r => r.Value is MediaStreamCodecRequirement { Kind: MediaStreamKind.Audio }).Value);
        Assert.Equal(has2027Changes, audioCodecs.Include.Contains("pcm_s16le"));
        Assert.Equal(has2027Changes, audioCodecs.Include.Contains("pcm_s24le"));
    }

    [Fact]
    public void LegacyBlueprints_RequiredProperties_MatchLegacyValidation()
    {
        var factory = Host.Server.Services.GetRequiredService<KafeObjectFactory>();
        string[] requiredFestivalProperties =
        [
            LegacyBlueprintsCorrection.NameProp,
            LegacyBlueprintsCorrection.DescriptionProp,
            LegacyBlueprintsCorrection.GenreProp,
            LegacyBlueprintsCorrection.CrewProp,
            LegacyBlueprintsCorrection.FilmProp,
            LegacyBlueprintsCorrection.CoverPhotosProp,
            LegacyBlueprintsCorrection.AiUsageDeclarationProp,
            LegacyBlueprintsCorrection.HearAboutUsProp
        ];
        string[] optionalProperties =
        [
            LegacyBlueprintsCorrection.ReleasedOnProp,
            LegacyBlueprintsCorrection.CastProp,
            LegacyBlueprintsCorrection.VideoAnnotationProp,
            LegacyBlueprintsCorrection.BtsPhotosProp,
            LegacyBlueprintsCorrection.LicensesProp,
            LegacyBlueprintsCorrection.IsPublishedForUnlimitedTimeProp
        ];

        var wma = LegacyBlueprintsCorrection.GetWmaBlueprint(factory);
        AssertRequired(
            wma,
            [
                LegacyBlueprintsCorrection.NameProp,
                LegacyBlueprintsCorrection.DescriptionProp,
                LegacyBlueprintsCorrection.GenreProp
            ]);
        var mate = LegacyBlueprintsCorrection.GetMateBlueprint(factory);
        AssertRequired(
            mate,
            [
                LegacyBlueprintsCorrection.NameProp,
                LegacyBlueprintsCorrection.BlendProp,
                LegacyBlueprintsCorrection.RenderedImagesProp
            ]);

        foreach (var year in new[] { 2023, 2024, 2025, 2026, 2027 })
        {
            var blueprint = GetFestivalBlueprint(year);
            AssertRequired(blueprint, requiredFestivalProperties);
            foreach (var optionalProperty in optionalProperties)
            {
                if (!blueprint.Properties.TryGetValue(optionalProperty, out var property))
                {
                    continue;
                }

                Assert.DoesNotContain(property.Requirements, r => r.Value is RequiredRequirement);
            }
        }

        static void AssertRequired(BlueprintInfo blueprint, string[] properties)
        {
            foreach (var propertyName in properties)
            {
                if (!blueprint.Properties.ContainsKey(propertyName))
                {
                    continue;
                }

                Assert.Contains(
                    blueprint.Properties[propertyName].Requirements,
                    r => r.Value is RequiredRequirement);
            }
        }
    }

    private BlueprintInfo GetFestivalBlueprint(int year)
    {
        var factory = Host.Server.Services.GetRequiredService<KafeObjectFactory>();
        return year switch
        {
            2023 => LegacyBlueprintsCorrection.GetFffimu23Blueprint(factory),
            2024 => LegacyBlueprintsCorrection.GetFffimu24Blueprint(factory),
            2025 => LegacyBlueprintsCorrection.GetFffimu25Blueprint(factory),
            2026 => LegacyBlueprintsCorrection.GetFffimu26Blueprint(factory),
            _ => LegacyBlueprintsCorrection.GetFffimu27Blueprint(factory)
        };
    }

    /// <summary>
    /// The correction skips blueprints whose organization does not exist, so the orgs the
    /// legacy blueprints belong to must be present for them to be created.
    /// </summary>
    private async Task SeedLegacyOrganizations()
    {
        await TestOrganizationSeeding.EnsureLegacyOrganizationsAsync(
            Store, TestContext.Current.CancellationToken);
    }

    private LegacyBlueprintsCorrection CreateCorrection()
    {
        return new LegacyBlueprintsCorrection(
            NullLogger<LegacyBlueprintsCorrection>.Instance,
            Host.Server.Services.GetRequiredService<KafeObjectFactory>()
        );
    }
}
