#pragma warning disable 0618

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Threading;
using System.Threading.Tasks;
using Kafe.Requirements;
using Kafe.Data;
using Kafe.Data.Aggregates;
using Kafe.Data.Events;
using Kafe.Media;
using Kafe.Media.Requirements;
using Kafe.Legacy.Requirements;
using Marten;
using Microsoft.Extensions.Logging;

namespace Kafe.Legacy.Corrections;

/*
Checklist
---------

Name:
- [x] StringLength [1, 42]

Description:
- [x] StringLength [50, 200]

Genre:
- [x] StringLength [1, 32]

Videos:
- [x] MediaDuration [00:00:01, 00:08:00] +- 00:00:01
- [x] FileLength [0, 2 GiB]
- [x] MediaBitrate [10 Mbps, 20 Mbps] +- 1 Mbps
- [x] MediaShorterSide [1080, inf]
- [x] MimeType {video/mp4, video/x-matroska}
- [x] MediaStreamCount (Video) [1, 1]
- [x] MediaStreamCount (Audio) [1, 1]
- [x] VideoSubtitles {en}
- [x] MediaStreamCodec (Video) {h264, mpeg4}
- [x] MediaStreamCodec (Audio) {aac, mp3, flac}
- [x] MediaStreamCodec (Subtitles) {subrip, ass}
- [x] MediaBitrate (Audio) [192 Kbps, inf]
- [x] VideoFramerate {24 fps, 25 fps}

Video-annotation:
- [x] MediaDuration [00:00:01, 00:30:00] +- 00:00:01
- [x] FileLength [0, 512 MiB]
- [x] MediaBitrate [10 Mbps, 20 Mbps] +- 1 Mbps
- [x] MediaShorterSide [1080, inf]
- [x] MimeType {video/mp4, video/x-matroska}
- [x] MediaStreamCount (Video) [1, 1]
- [x] MediaStreamCount (Audio) [1, 1]
- [x] VideoSubtitles {en}
- [x] MediaStreamCodec (Video) {h264, mpeg4}
- [x] MediaStreamCodec (Subtitles) {subrip, ass}
- [x] VideoFramerate {24 fps, 25 fps}

Cover photo:
- [x] MediaShorterSide [1080, inf]
- [x] MediaAspectRatio [4:3, 16:9]
- [x] MimeType {video/jpeg, video/png}

Crew:
- [x] Type {common:author-ref[]}

Cast:
- [x] Type {common:author-ref[]}

Review:
- [ ] Stage {info, file, tech-review, visual-review, dramaturgy-review}
*/


/// <summary>
/// Inserts legacy blueprints for WMA films and festival films.
/// </summary>
///
/// <remarks>
/// Assumes the DB is small enough that all project groups can be pulled into memory.
/// </remarks>
[AutoCorrection("2025-04-21")]
public class LegacyBlueprintsCorrection(
    ILogger<LegacyBlueprintsCorrection> logger,
    KafeObjectFactory objectFactory
) : IEventCorrection
{
    public static readonly Hrib WmaBlueprintId = Hrib.Parse("lgc-wma-prj");

    public static readonly Hrib FestivalRegistrationBlueprintId = Hrib.Parse("lgc-bp-freg");
    public static readonly Hrib MateBlueprintId = Hrib.Parse("lgc-mate-bp");

    public const string NameProp = "Name";
    public const string DescriptionProp = "Description";
    public const string GenreProp = "Genre";
    public const string ReleasedOnProp = "ReleasedOn";
    public const string CastProp = "Cast";
    public const string CrewProp = "Crew";
    public const string VideosProp = "Videos";
    public const string FilmProp = "Film";
    public const string VideoAnnotationProp = "VideoAnnotation";
    public const string CoverPhotosProp = "CoverPhotos";
    public const string BtsPhotosProp = "BtsPhotos";
    public const string AiUsageDeclarationProp = "AiUsageDeclaration";
    public const string HearAboutUsProp = "HearAboutUs";
    public const string SubtitlesProp = "Subtitles";
    public const string BlendProp = "Blend";
    public const string RenderedImagesProp = "RenderedImages";
    public const string RenderedAnimationsProp = "RenderedAnimations";
    public const string TexturesProp = "Textures";
    public const string IsPublishedForUnlimitedTimeProp = "IsPublishedForUnlimitedTime";


    public async Task Apply(IDocumentSession db, CancellationToken ct = default)
    {
        var projectCount = await db.Query<ProjectInfo>().CountAsync(ct);
        if (projectCount == 0)
        {
            logger.LogInformation("No projects found. No blueprints will be added and nothing converted.");
            return;
        }

        logger.LogInformation("{Count} projects found. Adding blueprints.", projectCount);

        db.Store(GetWmaProjectBlueprint(objectFactory));
        var festival = GetFestivalProjectBlueprint(objectFactory);
        db.Store(festival);
        var mate = GetMateProjectBlueprint(objectFactory);
        db.Store(mate);

        var groups = await db.Query<ProjectGroupInfo>().ToListAsync(ct);
        foreach (var group in groups)
        {
            if (group.BlueprintId is not null)
            {
                continue;
            }

            db.Events.KafeAppend(group.Id, new ProjectGroupInfoChanged(
                ProjectGroupId: group.Id,
                BlueprintId: group.OrganizationId == "mate-fimuni" ? mate.Id : festival.Id
            ));
        }
    }

    public static BlueprintInfo GetMateProjectBlueprint(KafeObjectFactory kof)
    {
        return new BlueprintInfo(
            Id: MateBlueprintId.ToString(),
            Name: LocalizedString.Create(
                (Const.InvariantCulture, "MATE Project (legacy)"),
                (Const.CzechCulture, "Projekt MATE (legacy)")
            ),
            Description: null,
            AllowAdditionalProperties: false,
            Properties: new Dictionary<string, BlueprintProperty>
            {
                [NameProp] = new(
                    name: LocalizedString.Create(
                        (Const.InvariantCulture, "Project name"),
                        (Const.CzechCulture, "Název projektu"),
                        (Const.SlovakCulture, "Názov projektu")
                    ),
                    requirements: [..kof.WrapMany(
                        new TypeRequirement(
                            Include: [KafeType.Parse("common:scalar/localized-string")],
                            Exclude: []
                        ),
                        new StringLengthRequirement(1, 42),
                        new LocalizedStringCultureRequirement(Const.InvariantCultureCode)
                    )]
                ),
                [DescriptionProp] = new(
                    name: LocalizedString.Create(
                        (Const.InvariantCulture, "Project description"),
                        (Const.CzechCulture, "Popis projektu"),
                        (Const.SlovakCulture, "Popis projektu")
                    ),
                    requirements: [..kof.WrapMany(
                        new TypeRequirement(
                            Include: [KafeType.Parse("common:scalar/localized-string")],
                            Exclude: []
                        ),
                        new StringLengthRequirement(0, 10000)
                    )]
                ),
                [BlendProp] = CreateMateShardProperty(
                    kof,
                    ("3D Model", "3D model", "3D model"),
                    global::Kafe.Mate.MateMod.Types.Shard.Blend,
                    minimumCount: 1
                ),
                [RenderedImagesProp] = CreateMateShardProperty(
                    kof,
                    ("Rendered images", "Vyrenderované obrázky", "Vyrenderované obrázky"),
                    global::Kafe.Media.MediaMod.Types.Shard.Image,
                    minimumCount: 1
                ),
                [RenderedAnimationsProp] = CreateMateShardProperty(
                    kof,
                    ("Rendered animations", "Vyrenderované animace", "Vyrenderované animácie"),
                    global::Kafe.Media.MediaMod.Types.Shard.Media,
                    minimumCount: 0
                ),
                [TexturesProp] = CreateMateShardProperty(
                    kof,
                    ("Textures and other images", "Textury a ostatní obrázky", "Textúry a ostatné obrázky"),
                    global::Kafe.Media.MediaMod.Types.Shard.Image,
                    minimumCount: 0
                )
            }.ToImmutableDictionary()
        );
    }

    private static BlueprintProperty CreateMateShardProperty(
        KafeObjectFactory kof,
        (string Invariant, string Czech, string Slovak) names,
        KafeType payloadType,
        int minimumCount
    )
    {
        return new BlueprintProperty(
            name: LocalizedString.Create(
                (Const.InvariantCulture, names.Invariant),
                (Const.CzechCulture, names.Czech),
                (Const.SlovakCulture, names.Slovak)),
            requirements: [..kof.WrapMany(
                new TypeRequirement(
                    Include: [CommonMod.Types.Scalar.ShardRef with { IsArray = true }],
                    Exclude: []
                ),
                new ArrayLengthRequirement(minimumCount, null),
                new AllRequirement(
                    Requirements: [..kof.WrapMany(new ShardPayloadTypeRequirement([payloadType]))]
                )
            )]
        );
    }

    public static BlueprintInfo GetWmaProjectBlueprint(KafeObjectFactory kof)
    {
        return new BlueprintInfo(
            Id: WmaBlueprintId.ToString(),
            Name: LocalizedString.CreateInvariant("WMA Project (legacy)"),
            Description: null,
            AllowAdditionalProperties: false,
            Properties: new Dictionary<string, BlueprintProperty>
            {
                [NameProp] = new(
                    name: LocalizedString.Create(
                        (Const.InvariantCulture, "Project name"),
                        (Const.CzechCulture, "Název projektu")
                    ),
                    requirements: [..kof.WrapMany(
                        new TypeRequirement(
                            Include: [KafeType.Parse("common:scalar/localized-string")],
                            Exclude: []
                        )
                    )]
                ),
                [DescriptionProp] = new(
                    name: LocalizedString.Create(
                        (Const.InvariantCulture, "Project description"),
                        (Const.CzechCulture, "Popis projektu")
                    ),
                    requirements: [..kof.WrapMany(
                        new TypeRequirement(
                            Include: [KafeType.Parse("common:scalar/localized-string")],
                            Exclude: []
                        )
                    )]
                ),
                [GenreProp] = new(
                    name: LocalizedString.Create(
                        (Const.InvariantCulture, "Genre"),
                        (Const.CzechCulture, "Žánr")
                    ),
                    requirements: [..kof.WrapMany(
                        new TypeRequirement(
                            Include: [KafeType.Parse("common:scalar/localized-string")],
                            Exclude: []
                        )
                    )]
                ),
                [ReleasedOnProp] = new(
                    name: LocalizedString.Create(
                        (Const.InvariantCulture, "Release date"),
                        (Const.CzechCulture, "Datum vydání")
                    ),
                    requirements: [..kof.WrapMany(
                        new TypeRequirement(
                            Include: [KafeType.Parse("common:scalar/date-time")],
                            Exclude: []
                        )
                    )]
                ),
                [CastProp] = new(
                    name: LocalizedString.Create(
                        (Const.InvariantCulture, "Cast"),
                        (Const.CzechCulture, "Herci")
                    ),
                    requirements: [..kof.WrapMany(
                        new TypeRequirement(
                            Include: [global::Kafe.CommonMod.Types.Scalar.AuthorRef with { IsArray = true }],
                            Exclude: []
                        )
                    )]
                ),
                [CrewProp] = new(
                    name: LocalizedString.Create(
                        (Const.InvariantCulture, "Crew"),
                        (Const.CzechCulture, "Štáb")
                    ),
                    requirements: [..kof.WrapMany(
                        new TypeRequirement(
                            Include: [global::Kafe.CommonMod.Types.Scalar.AuthorRef with { IsArray = true }],
                            Exclude: []
                        )
                    )]
                ),
                [VideosProp] = new(
                    name: LocalizedString.Create(
                        (Const.InvariantCulture, "Video files"),
                        (Const.CzechCulture, "Video soubory")
                    ),
                    requirements: [..kof.WrapMany(
                        new TypeRequirement(
                            Include: [global::Kafe.CommonMod.Types.Scalar.ShardRef with { IsArray = true }],
                            Exclude: []
                        ),
                        new AllRequirement(
                            Requirements: [..kof.WrapMany(
                                new ShardPayloadTypeRequirement([global::Kafe.Media.MediaMod.Types.Shard.Media])
                            )]
                        )
                    )]
                )
            }.ToImmutableDictionary()
        );
    }

    public static BlueprintInfo GetFestivalProjectBlueprint(KafeObjectFactory kof)
    {
        return new BlueprintInfo(
            Id: FestivalRegistrationBlueprintId.ToString(),
            Name: LocalizedString.Create(
                (Const.InvariantCulture, "Film Festival Registration (legacy)"),
                (Const.CzechCulture, "Přihláška na filmový festival (legacy)")
            ),
            Description: null,
            AllowAdditionalProperties: false,
            Properties: new Dictionary<string, BlueprintProperty>
            {
                [NameProp] = new(
                    name: LocalizedString.Create(
                        (Const.InvariantCulture, "Film title"),
                        (Const.CzechCulture, "Název filmu")
                    ),
                    requirements: [..kof.WrapMany(
                        new TypeRequirement(
                            Include: [KafeType.Parse("common:scalar/localized-string")],
                            Exclude: []
                        ),
                        new StringLengthRequirement(1, 42)
                    )]
                ),
                [DescriptionProp] = new(
                    name: LocalizedString.Create(
                        (Const.InvariantCulture, "Film description"),
                        (Const.CzechCulture, "Popis filmu")
                    ),
                    requirements: [..kof.WrapMany(
                        new TypeRequirement(
                            Include: [KafeType.Parse("common:scalar/localized-string")],
                            Exclude: []
                        ),
                        new StringLengthRequirement(50, 200)
                    )]
                ),
                [GenreProp] = new(
                    name: LocalizedString.Create(
                        (Const.InvariantCulture, "Genre"),
                        (Const.CzechCulture, "Žánr")
                    ),
                    requirements: [..kof.WrapMany(
                        new TypeRequirement(
                            Include: [KafeType.Parse("common:scalar/localized-string")],
                            Exclude: []
                        ),
                        new StringLengthRequirement(1, 32)
                    )]
                ),
                [AiUsageDeclarationProp] = new(
                    name: LocalizedString.Create(
                        (Const.InvariantCulture, "Generative AI usage declaration"),
                        (Const.CzechCulture, "Prohlášení o použití generativní umělé inteligence"),
                        (Const.SlovakCulture, "Vyhlásenie o použití generatívnej umelej inteligencie")
                    ),
                    requirements: [..kof.WrapMany(
                        new TypeRequirement(
                            Include: [KafeType.Parse("common:scalar/string")],
                            Exclude: []
                        )
                    )]
                ),
                [HearAboutUsProp] = new(
                    name: LocalizedString.Create(
                        (Const.InvariantCulture, "How did you find out about us?"),
                        (Const.CzechCulture, "Jak jste se o nás dozvědeli?"),
                        (Const.SlovakCulture, "Ako ste sa o nás dozvedeli?")
                    ),
                    requirements: [..kof.WrapMany(
                        new TypeRequirement(
                            Include: [KafeType.Parse("common:scalar/string")],
                            Exclude: []
                        )
                    )]
                ),
                [IsPublishedForUnlimitedTimeProp] = new(
                    name: LocalizedString.Create(
                        (Const.InvariantCulture, "Publish for unlimited time"),
                        (Const.CzechCulture, "Publikovat neomezeně")
                    ),
                    requirements: [..kof.WrapMany(
                        new TypeRequirement(
                            Include: [KafeType.Parse("common:scalar/boolean")],
                            Exclude: []
                        )
                    )]
                ),
                [ReleasedOnProp] = new(
                    name: LocalizedString.Create(
                        (Const.InvariantCulture, "Release date"),
                        (Const.CzechCulture, "Datum vydání")
                    ),
                    requirements: [..kof.WrapMany(
                        new TypeRequirement(
                            Include: [KafeType.Parse("common:scalar/date-time")],
                            Exclude: []
                        )
                    )]
                ),
                [CastProp] = new(
                    name: LocalizedString.Create(
                        (Const.InvariantCulture, "Cast"),
                        (Const.CzechCulture, "Herci")
                    ),
                    requirements: [..kof.WrapMany(
                        new TypeRequirement(
                            Include: [global::Kafe.CommonMod.Types.Scalar.AuthorRef with { IsArray = true }],
                            Exclude: []
                        )
                    )]
                ),
                [CrewProp] = new(
                    name: LocalizedString.Create(
                        (Const.InvariantCulture, "Crew"),
                        (Const.CzechCulture, "Štáb")
                    ),
                    requirements: [..kof.WrapMany(
                        new TypeRequirement(
                            Include: [global::Kafe.CommonMod.Types.Scalar.AuthorRef with { IsArray = true }],
                            Exclude: []
                        )
                    )]
                ),
                [FilmProp] = new(
                    name: LocalizedString.Create(
                        (Const.InvariantCulture, "Film file"),
                        (Const.CzechCulture, "Soubor s filmem")
                    ),
                    requirements: [..kof.WrapMany(
                        new ShardPayloadTypeRequirement(
                            [global::Kafe.Media.MediaMod.Types.Shard.Media]
                        ),
                        new ShardMimeTypeRequirement(
                            Include: ["video/mp4", "video/x-matroska"],
                            Exclude: []
                        ),
                        new ShardFileLengthRequirement(
                            Min: null,
                            Max: 2 << 30
                        ),
                        new VideoSubtitlesRequirement(
                            Const.EnglishCulture.TwoLetterISOLanguageName
                        ),
                        new MediaStreamCodecRequirement(
                            Include: ["subrip", "ass"],
                            Exclude: [],
                            Kind: MediaStreamKind.Subtitles
                        ),
                        new MediaStreamCodecRequirement(
                            Include: ["aac", "mp3", "flac"],
                            Exclude: [],
                            Kind: MediaStreamKind.Audio
                        ),
                        new MediaStreamCodecRequirement(
                            Include: ["h264", "mpeg4"],
                            Exclude: [],
                            Kind: MediaStreamKind.Video
                        ),
                        new MediaBitrateRequirement(
                            Min: 10_000_000,
                            Max: 20_000_000,
                            Kind: MediaBitrateKind.Total
                        ),
                        new MediaBitrateRequirement(
                            Min: 192_000,
                            Max: null,
                            Kind: MediaBitrateKind.Audio
                        ),
                        new VideoFramerateRequirement(
                            Include: [24.0, 25.0],
                            Exclude: []
                        ),
                        new MediaDurationRequirement(
                            Min: null,
                            Max: TimeSpan.FromMinutes(8)
                        ),
                        new MediaShorterSideRequirement(1080),
                        new MediaStreamCountRequirement(1, 1, MediaStreamKind.Video),
                        new MediaStreamCountRequirement(1, 1, MediaStreamKind.Audio)
                    )]
                ),
                [VideoAnnotationProp] = new(
                    name: LocalizedString.Create(
                        (Const.InvariantCulture, "Video-Annotation"),
                        (Const.CzechCulture, "Videoanotace")
                    ),
                    requirements: [..kof.WrapMany(
                        new ShardPayloadTypeRequirement(
                            [global::Kafe.Media.MediaMod.Types.Shard.Media]
                        ),
                        new ShardMimeTypeRequirement(
                            Include: ["video/mp4", "video/x-matroska"],
                            Exclude: []
                        ),
                        new ShardFileLengthRequirement(
                            Min: null,
                            Max: 512 << 20
                        ),
                        new VideoSubtitlesRequirement(
                            Const.EnglishCulture.TwoLetterISOLanguageName
                        ),
                        new MediaStreamCodecRequirement(
                            Include: ["subrip", "ass"],
                            Exclude: [],
                            Kind: MediaStreamKind.Subtitles
                        ),
                        new MediaStreamCodecRequirement(
                            Include: ["aac", "mp3", "flac"],
                            Exclude: [],
                            Kind: MediaStreamKind.Audio
                        ),
                        new MediaStreamCodecRequirement(
                            Include: ["h264", "mpeg4"],
                            Exclude: [],
                            Kind: MediaStreamKind.Video
                        ),
                        new MediaBitrateRequirement(
                            Min: 10_000_000,
                            Max: 20_000_000,
                            Kind: MediaBitrateKind.Total
                        ),
                        new VideoFramerateRequirement(
                            Include: [24.0, 25.0],
                            Exclude: []
                        ),
                        new MediaDurationRequirement(
                            Min: null,
                            Max: TimeSpan.FromSeconds(30)
                        ),
                        new MediaShorterSideRequirement(1080),
                        new MediaStreamCountRequirement(1, 1, MediaStreamKind.Video),
                        new MediaStreamCountRequirement(1, 1, MediaStreamKind.Audio)
                    )]
                ),
                [CoverPhotosProp] = new(
                    name: LocalizedString.Create(
                        (Const.InvariantCulture, "Cover photos"),
                        (Const.CzechCulture, "Titulní fotografie")
                    ),
                    requirements: [..kof.WrapMany(
                        new TypeRequirement(
                            Include: [global::Kafe.CommonMod.Types.Scalar.ShardRef with { IsArray = true }],
                            Exclude: []
                        ),
                        new ArrayLengthRequirement(
                            Min: 1,
                            Max: 5
                        ),
                        new AllRequirement(
                            Requirements: [..kof.WrapMany(
                                new ShardPayloadTypeRequirement(
                                    [global::Kafe.Media.MediaMod.Types.Shard.Image]
                                ),
                                new ShardMimeTypeRequirement(
                                    Include: ["image/jpeg", "image/png"],
                                    Exclude: []
                                ),
                                new MediaShorterSideRequirement(1080),
                                new MediaAspectRatioRequirement("4:3", "16:9")
                            )]
                        )
                    )]
                ),
                [BtsPhotosProp] = new(
                    name: LocalizedString.Create(
                        (Const.InvariantCulture, "Behind-the-scenes photos"),
                        (Const.CzechCulture, "Fotografie ze zákusilí")
                    ),
                    requirements: [..kof.WrapMany(
                        new TypeRequirement(
                            Include: [global::Kafe.CommonMod.Types.Scalar.ShardRef with { IsArray = true }],
                            Exclude: []
                        ),
                        new ArrayLengthRequirement(
                            Min: 0,
                            Max: 5
                        ),
                        new AllRequirement(
                            Requirements: [..kof.WrapMany(
                                new ShardPayloadTypeRequirement(
                                    [global::Kafe.Media.MediaMod.Types.Shard.Image]
                                ),
                                new ShardMimeTypeRequirement(
                                    Include: ["image/jpeg", "image/png"],
                                    Exclude: []
                                ),
                                new MediaShorterSideRequirement(1080),
                                new MediaAspectRatioRequirement("4:3", "16:9")
                            )]
                        )
                    )]
                ),
            }.ToImmutableDictionary()
        );
    }
}
