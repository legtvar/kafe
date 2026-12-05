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
using Kafe.Legacy.Corrections;

namespace Kafe.Legacy.Corrections
{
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

        // the old blueprint slots
        public const string FilmBlueprintSlot = "film";
        public const string VideoAnnotationBlueprintSlot = "video-annotation";
        public const string CoverPhotoBlueprintSlot = "cover-photo";
        public const string BtsPhotoBlueprintSlot = "bts-photo";
        public const string LicenseFileBlueprintSlot = "license-file";
        public const string BlendBlueprintSlot = "blend";
        public const string TextureBlueprintSlot = "texture";
        public const string RenderedImageBlueprintSlot = "rendered-image";
        public const string RenderedAnimationBlueprintSlot = "rendered-animation";

        // the new blueprints props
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
        public const string LicensesProp = "Licenses";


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
                                Include: ["video/mp4", "video/matroska", "video/x-matroska"],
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
                                Include: ["video/mp4", "video/matroska", "video/x-matroska"],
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
                    [LicensesProp] = new(
                        name: LocalizedString.Create(
                            (Const.InvariantCulture, "License files"),
                            (Const.CzechCulture, "Licenční soubory"),
                            (Const.SlovakCulture, "Licenčné súbory")
                        ),
                        description: LocalizedString.Create(
                            (
                                Const.InvariantCulture,
                                "License files for your film. Each file may be at most 10 MiB. (Optional)"
                            ),
                            (
                                Const.CzechCulture,
                                "Licenční soubory k vašemu filmu. Maximální velikost jednoho souboru je 10 MiB. (Volitelné)"
                            ),
                            (
                                Const.SlovakCulture,
                                "Licenčné súbory k vášmu filmu. Maximálna veľkosť jedného súboru je 10 MiB. (Voliteľné)"
                            )
                        ),
                        requirements: [..kof.WrapMany(
                            new TypeRequirement(
                                Include: [global::Kafe.CommonMod.Types.Scalar.ShardRef with { IsArray = true }],
                                Exclude: []
                            ),
                            new ArrayLengthRequirement(
                                Min: 0,
                                Max: 50
                            ),
                            new AllRequirement(
                                Requirements: [..kof.WrapMany(
                                    new ShardPayloadTypeRequirement(
                                        [CommonMod.Types.Shard.Blob]
                                    ),
                                    new ShardFileLengthRequirement(
                                        Min: null,
                                        Max: 10 << 20
                                    )
                                )]
                            )
                        )]
                    )
                }.ToImmutableDictionary()
            );
        }
    }
}

namespace Kafe.Data.Aggregates
{
    [Obsolete("ProjectBlueprint was a temporary workaround that has been replaced by the blueprint system.")]
    public record ProjectBlueprint
    {
        public ImmutableArray<string> RequiredReviewers { get; init; } = ImmutableArray<string>.Empty;

        public ImmutableDictionary<string, ProjectArtifactBlueprint> ArtifactBlueprints { get; init; }
            = ImmutableDictionary<string, ProjectArtifactBlueprint>.Empty;

        //  DEFAULT PROJECT BLUEPRINT
        [Obsolete("This temporary blueprint has been replaced by the blueprint system.")]
        public static readonly ProjectBlueprint TemporaryProjectBlueprint = new ProjectBlueprint {
            RequiredReviewers = [Const.TechReviewer, Const.VisualReviewer, Const.DramaturgyReviewer],
            ArtifactBlueprints = ImmutableDictionary<string, ProjectArtifactBlueprint>.Empty
                // Film
                .Add(
                    LegacyBlueprintsCorrection.FilmBlueprintSlot,
                    new ProjectArtifactBlueprint
                    {
                        Name = LocalizedString.Create(
                            (Const.InvariantCulture, "Film"),
                            (Const.CzechCulture, "Film"),
                            (Const.SlovakCulture, "Film")
                        ),
                        Description = null,
                        Arity = ArgumentArity.ExactlyOne,

                        ShardBlueprints = ImmutableDictionary<ShardKind, ProjectArtifactShardBlueprint>.Empty
                            .Add(
                                ShardKind.Video,
                                new ProjectArtifactShardBlueprint
                                {
                                    Name = LocalizedString.Create(
                                        (Const.InvariantCulture, "Film file"),
                                        (Const.CzechCulture, "Soubor s filmem"),
                                        (Const.SlovakCulture, "Súbor s filmom")
                                    ),
                                    Description = null,
                                    Arity = ArgumentArity.ExactlyOne
                                }
                            )
                            .Add(
                                ShardKind.Subtitles,
                                new ProjectArtifactShardBlueprint
                                {
                                    Name = LocalizedString.Create(
                                        (Const.InvariantCulture, "Subtitles"),
                                        (Const.CzechCulture, "Titulky"),
                                        (Const.SlovakCulture, "Titulky")
                                    ),
                                    Description = LocalizedString.Create(
                                        (
                                            Const.InvariantCulture,
                                            "English subtitles if the film is in Czech or Slovak, " +
                                            "or Czech/Slovak subtitles if the film is in English."
                                        ),
                                        (
                                            Const.CzechCulture,
                                            "Anglické titulky, pokud je film v češtině nebo slovenštině, " +
                                            "nebo české/slovenské titulky, pokud je film v angličtině."
                                        ),
                                        (
                                            Const.SlovakCulture,
                                            "Anglické titulky, ak je film v češtine alebo slovenčine, " +
                                            "alebo české/slovenské titulky, ak je film v angličtine."
                                        )
                                    ),
                                    Arity = ArgumentArity.ExactlyOne
                                }
                            )
                    }
                )
                // Video Annotation
                .Add(
                    LegacyBlueprintsCorrection.VideoAnnotationBlueprintSlot,
                    new ProjectArtifactBlueprint
                    {
                        Name = LocalizedString.Create(
                            (Const.InvariantCulture, "Video-annotation"),
                            (Const.CzechCulture, "Videoanotace"),
                            (Const.SlovakCulture, "Videoanotácia")
                        ),
                        Description = null,
                        Arity = ArgumentArity.ZeroOrOne,

                        ShardBlueprints = ImmutableDictionary<ShardKind, ProjectArtifactShardBlueprint>.Empty
                            .Add(
                                ShardKind.Video,
                                new ProjectArtifactShardBlueprint
                                {
                                    Name = LocalizedString.Create(
                                        (Const.InvariantCulture, "Video-annotation file"),
                                        (Const.CzechCulture, "Soubor s videoanotací"),
                                        (Const.SlovakCulture, "Súbor s videoanotáciou")
                                    ),
                                    Description = null,
                                    Arity = ArgumentArity.ExactlyOne
                                }
                            )
                            .Add(
                                ShardKind.Subtitles,
                                new ProjectArtifactShardBlueprint
                                {
                                    Name = LocalizedString.Create(
                                        (Const.InvariantCulture, "Subtitles"),
                                        (Const.CzechCulture, "Titulky"),
                                        (Const.SlovakCulture, "Titulky")
                                    ),
                                    Description = LocalizedString.Create(
                                        (
                                            Const.InvariantCulture,
                                            "English subtitles if the film is in Czech or Slovak, " +
                                            "or Czech/Slovak subtitles if the film is in English."
                                        ),
                                        (
                                            Const.CzechCulture,
                                            "Anglické titulky, pokud je film v češtině nebo slovenštině, " +
                                            "nebo české/slovenské titulky, pokud je film v angličtině."
                                        ),
                                        (
                                            Const.SlovakCulture,
                                            "Anglické titulky, ak je film v češtine alebo slovenčine, " +
                                            "alebo české/slovenské titulky, ak je film v angličtine."
                                        )
                                    ),
                                    Arity = ArgumentArity.ExactlyOne
                                }
                            )
                    }
                )
                // Cover Photo
                .Add(
                    LegacyBlueprintsCorrection.CoverPhotoBlueprintSlot,
                    new ProjectArtifactBlueprint
                    {
                        Name = LocalizedString.Create(
                            (Const.InvariantCulture, "Annotation photographs"),
                            (Const.CzechCulture, "Anotační fotografie"),
                            (Const.SlovakCulture, "Anotačné fotografie")
                        ),
                        Description = null,
                        Arity = new ArgumentArity(Const.CoverPhotoMinCount, Const.CoverPhotoMaxCount),
                        ShardBlueprints = ImmutableDictionary<ShardKind, ProjectArtifactShardBlueprint>.Empty
                            .Add(
                                ShardKind.Image,
                                new ProjectArtifactShardBlueprint
                                {
                                    Name = LocalizedString.Create(
                                        (Const.InvariantCulture, "Annotation photograph file"),
                                        (Const.CzechCulture, "Soubor s anotační fotografií"),
                                        (Const.SlovakCulture, "Súbor s anotačnou fotografiou")
                                    ),
                                    Description = null,
                                    Arity = ArgumentArity.ExactlyOne
                                })
                    }
                )
        };

        // LEMMA PROJECT BLUEPRINT
        [Obsolete("This temporary blueprint has been replaced by the blueprint system.")]
        public static readonly ProjectBlueprint TemporaryLemmaProjectBlueprint = new ProjectBlueprint {
            RequiredReviewers = [Const.TechReviewer, Const.VisualReviewer, Const.DramaturgyReviewer],
            ArtifactBlueprints = ImmutableDictionary<string, ProjectArtifactBlueprint>.Empty
                // Film
                .Add(LegacyBlueprintsCorrection.FilmBlueprintSlot,
                    new ProjectArtifactBlueprint
                    {
                        Name = LocalizedString.Create(
                            (Const.InvariantCulture, "Film"),
                            (Const.CzechCulture, "Film"),
                            (Const.SlovakCulture, "Film")
                        ),
                        Description = LocalizedString.Create(
                            (Const.InvariantCulture, "Your film."),
                            (Const.CzechCulture, "Váš film."),
                            (Const.SlovakCulture, "Váš film.")
                        ),
                        Arity = ArgumentArity.ExactlyOne,

                        ShardBlueprints = ImmutableDictionary<ShardKind, ProjectArtifactShardBlueprint>.Empty
                            .Add(ShardKind.Video,
                                new ProjectArtifactShardBlueprint
                                {
                                    Name = LocalizedString.Create(
                                        (Const.InvariantCulture, "Film file"),
                                        (Const.CzechCulture, "Soubor s filmem"),
                                        (Const.SlovakCulture, "Súbor s filmom")
                                    ),
                                    Description = LocalizedString.Create(
                                        (
                                            Const.InvariantCulture,
                                            "The film must strictly follow our mandatory technical specifications that " +
                                            "can be found on the bottom of our registration page in the 'Film' section."
                                        ),
                                        (
                                            Const.CzechCulture,
                                            "Film musí striktně splňovat naše povinné technické specifikace, které " +
                                            "naleznete ve spodní části naší registrační stránky v sekci 'Film'."
                                        ),
                                        (
                                            Const.SlovakCulture,
                                            "Film musí striktne spĺňať naše povinné technické špecifikácie, ktoré " +
                                            "nájdete v spodnej časti našej registračnej stránky v sekcii 'Film'."
                                        )
                                    ),
                                    Arity = ArgumentArity.ExactlyOne
                                })
                            .Add(ShardKind.Subtitles,
                                new ProjectArtifactShardBlueprint
                                {
                                    Name = LocalizedString.Create(
                                        (Const.InvariantCulture, "Subtitles"),
                                        (Const.CzechCulture, "Titulky"),
                                        (Const.SlovakCulture, "Titulky")
                                    ),
                                    Description = LocalizedString.Create(
                                        (
                                            Const.InvariantCulture,
                                            "English subtitles if the film is in Czech or Slovak, " +
                                            "or Czech/Slovak subtitles if the film is in English. " +
                                            "The only accepted format is SRT."
                                        ),
                                        (
                                            Const.CzechCulture,
                                            "Anglické titulky, pokud je film v češtině nebo slovenštině, " +
                                            "nebo české/slovenské titulky, pokud je film v angličtině. " +
                                            "Jediný akceptovaný formát je SRT."
                                        ),
                                        (
                                            Const.SlovakCulture,
                                            "Anglické titulky, ak je film v češtine alebo slovenčine, " +
                                            "alebo české/slovenské titulky, ak je film v angličtine. " +
                                            "Jediný akceptovaný formát je SRT."
                                        )
                                    ),
                                    Arity = ArgumentArity.ExactlyOne
                                })
                    }
                )
                // Annotation Photographs
                .Add(LegacyBlueprintsCorrection.CoverPhotoBlueprintSlot,
                    new ProjectArtifactBlueprint
                    {
                        Name = LocalizedString.Create(
                            (Const.InvariantCulture, "Annotation photographs"),
                            (Const.CzechCulture, "Anotační fotografie"),
                            (Const.SlovakCulture, "Anotačné fotografie")
                        ),
                        Description = LocalizedString.Create(
                            (
                                Const.InvariantCulture,
                                "Annotation photographs of your film. Choose photographs that will represent your film " +
                                "in our digital and printed festival graphics. These can be either screenshots of the " +
                                "film scenes or your own photographs. Please, only insert photographs without texts and frames!"
                            ),
                            (
                                Const.CzechCulture,
                                "Anotační fotografie vašeho filmu. Vyberte si fotografie, které budou váš film " +
                                "reprezentovat v našich digitálních a tištěných festivalových grafikách. Mohou " +
                                "to být buď snímky obrazovky filmových scén, nebo vaše vlastní fotografie. Vkládejte " +
                                "prosím pouze fotografie bez textů a rámečků!"
                            ),
                            (
                                Const.SlovakCulture,
                                "Anotačné fotografie vášho filmu. Vyberte si fotografie, ktoré budú váš film " +
                                "reprezentovať v našich digitálnych a tlačených festivalových grafikách. Môžu " +
                                "to byť buď snímky obrazovky filmových scén, alebo vaše vlastné fotografie. Vkladajte " +
                                "prosím iba fotografie bez textov a rámčekov!"
                            )
                        ),
                        Arity = new ArgumentArity(Const.LemmaCoverPhotoMinCount, Const.CoverPhotoMaxCount),
                        ShardBlueprints = ImmutableDictionary<ShardKind, ProjectArtifactShardBlueprint>.Empty
                            .Add(ShardKind.Image,
                                new ProjectArtifactShardBlueprint
                                {
                                    Name = LocalizedString.Create(
                                        (Const.InvariantCulture, "Annotation photograph file"),
                                        (Const.CzechCulture, "Soubor s anotační fotografií"),
                                        (Const.SlovakCulture, "Súbor s anotačnou fotografiou")
                                    ),
                                    Description = LocalizedString.Create(
                                        (
                                            Const.InvariantCulture,
                                            "The annotation photographs must strictly follow our mandatory technical " +
                                            "specifications that can be found on the bottom of our registration page in " +
                                            "the 'Annotated photographs' section."
                                        ),
                                        (
                                            Const.CzechCulture,
                                            "Anotační fotografie musí striktně splňovat naše povinné technické specifikace, " +
                                            "které naleznete ve spodní části naší registrační stránky v sekci 'Anotační fotografie'."
                                        ),
                                        (
                                            Const.SlovakCulture,
                                            "Anotačné fotografie musia striktne spĺňať naše povinné technické špecifikácie, " +
                                            "ktoré nájdete v spodnej časti našej registračnej stránky v sekcii 'Anotační fotografie'."
                                        )
                                    ),
                                    Arity = ArgumentArity.ExactlyOne
                                })
                    }
                )
                // BTS Photographs
                .Add(LegacyBlueprintsCorrection.BtsPhotoBlueprintSlot,
                    new ProjectArtifactBlueprint
                    {
                        Name = LocalizedString.Create(
                            (Const.InvariantCulture, "Behind-the-scenes photographs"),
                            (Const.CzechCulture, "Fotografie ze zákulisí"),
                            (Const.SlovakCulture, "Fotografie zo zákulisia")
                        ),
                        Description = LocalizedString.Create(
                            (
                                Const.InvariantCulture,
                                "Behind-the-scenes photographs from the filming of your film. (Optional)"
                            ),
                            (
                                Const.CzechCulture,
                                "Fotografie ze zákulisí natáčení vašeho filmu. (Volitelné)"
                            ),
                            (
                                Const.SlovakCulture,
                                "Fotografie zo zákulisia natáčania vášho filmu. (Voliteľné)"
                            )
                        ),
                        Arity = new ArgumentArity(Const.BTSPhotoMinCount, Const.BTSPhotoMaxCount),
                        ShardBlueprints = ImmutableDictionary<ShardKind, ProjectArtifactShardBlueprint>.Empty
                            .Add(ShardKind.Image,
                                new ProjectArtifactShardBlueprint
                                {
                                    Name = LocalizedString.Create(
                                        (Const.InvariantCulture, "Behind-the-scenes photograph file"),
                                        (Const.CzechCulture, "Soubor s fotografií ze zákulisí"),
                                        (Const.SlovakCulture, "Súbor s fotografiou zo zákulisia")
                                    ),
                                    Description = null,
                                    Arity = ArgumentArity.ExactlyOne
                                })
                    }
                )
                // License files
                .Add(LegacyBlueprintsCorrection.LicenseFileBlueprintSlot,
                    new ProjectArtifactBlueprint
                    {
                        Name = LocalizedString.Create(
                            (Const.InvariantCulture, "License files"),
                            (Const.CzechCulture, "Licenční soubory"),
                            (Const.SlovakCulture, "Licenčné súbory")
                        ),
                        Description = LocalizedString.Create(
                            (
                                Const.InvariantCulture,
                                "License files for your film. Each file may be at most 10 MiB. (Optional)"
                            ),
                            (
                                Const.CzechCulture,
                                "Licenční soubory k vašemu filmu. Maximální velikost jednoho souboru je 10 MiB. (Volitelné)"
                            ),
                            (
                                Const.SlovakCulture,
                                "Licenčné súbory k vášmu filmu. Maximálna veľkosť jedného súboru je 10 MiB. (Voliteľné)"
                            )
                        ),
                        Arity = new ArgumentArity(Const.LicenseFileMinCount, Const.LicenseFileMaxCount),
                        ShardBlueprints = ImmutableDictionary<ShardKind, ProjectArtifactShardBlueprint>.Empty
                            .Add(ShardKind.Blob,
                                new ProjectArtifactShardBlueprint
                                {
                                    Name = LocalizedString.Create(
                                        (Const.InvariantCulture, "License file"),
                                        (Const.CzechCulture, "Licenční soubor"),
                                        (Const.SlovakCulture, "Licenčný súbor")
                                    ),
                                    Description = null,
                                    Arity = ArgumentArity.ExactlyOne
                                }
                            )
                    }
                )
        };

        //  MATE PROJECT BLUEPRINT
        [Obsolete("This temporary blueprint has been replaced by the blueprint system.")]
        public static readonly ProjectBlueprint TemporaryMateProjectBlueprint = new ProjectBlueprint{
            RequiredReviewers = ImmutableArray<string>.Empty,
            ArtifactBlueprints = ImmutableDictionary<string, ProjectArtifactBlueprint>.Empty
                // 3D Model (.blend)
                .Add(
                    LegacyBlueprintsCorrection.BlendBlueprintSlot,
                    new ProjectArtifactBlueprint
                    {
                        Name = LocalizedString.Create(
                            (Const.InvariantCulture, "3D Model"),
                            (Const.CzechCulture, "3D model"),
                            (Const.SlovakCulture, "3D model")
                        ),
                        Description = null,
                        Arity = ArgumentArity.OneOrMore,
                        ShardBlueprints = ImmutableDictionary<ShardKind, ProjectArtifactShardBlueprint>.Empty
                            .Add(
                                ShardKind.Blend,
                                new ProjectArtifactShardBlueprint
                                {
                                    Name = LocalizedString.Create(
                                        (Const.InvariantCulture, "Blend file"),
                                        (Const.CzechCulture, "Blend soubor"),
                                        (Const.SlovakCulture, "Blend súbor")
                                    ),
                                    Description = null,
                                    Arity = ArgumentArity.ExactlyOne
                                }
                            )
                    }
                )

                // Rendered images
                .Add(
                    LegacyBlueprintsCorrection.RenderedImageBlueprintSlot,
                    new ProjectArtifactBlueprint
                    {
                        Name = LocalizedString.Create(
                            (Const.InvariantCulture, "Rendered images"),
                            (Const.CzechCulture, "Vyrenderované obrázky"),
                            (Const.SlovakCulture, "Vyrenderované obrázky")
                        ),
                        Description = null,
                        Arity = ArgumentArity.OneOrMore,
                        ShardBlueprints = ImmutableDictionary<ShardKind, ProjectArtifactShardBlueprint>.Empty
                            .Add(
                                ShardKind.Image,
                                new ProjectArtifactShardBlueprint
                                {
                                    Name = LocalizedString.Create(
                                        (Const.InvariantCulture, "Rendered image"),
                                        (Const.CzechCulture, "Vyrenderovaný obrázek"),
                                        (Const.SlovakCulture, "Vyrenderovaný obrázok")
                                    ),
                                    Description = null,
                                    Arity = ArgumentArity.ExactlyOne
                                }
                            )
                    }
                )

                // Rendered animations
                .Add(
                    LegacyBlueprintsCorrection.RenderedAnimationBlueprintSlot,
                    new ProjectArtifactBlueprint
                    {
                        Name = LocalizedString.Create(
                            (Const.InvariantCulture, "Rendered animations"),
                            (Const.CzechCulture, "Vyrenderované animace"),
                            (Const.SlovakCulture, "Vyrenderované animácie")
                        ),
                        Description = null,
                        Arity = ArgumentArity.ZeroOrMore,
                        ShardBlueprints = ImmutableDictionary<ShardKind, ProjectArtifactShardBlueprint>.Empty
                            .Add(
                                ShardKind.Video,
                                new ProjectArtifactShardBlueprint
                                {
                                    Name = LocalizedString.Create(
                                        (Const.InvariantCulture, "Animation render"),
                                        (Const.CzechCulture, "Vyrendrovaná animace"),
                                        (Const.SlovakCulture, "Vyrenderovaná animácia")
                                    ),
                                    Description = null,
                                    Arity = ArgumentArity.ExactlyOne
                                }
                            )
                    }
                )

                // Textures
                .Add(
                    LegacyBlueprintsCorrection.TextureBlueprintSlot,
                    new ProjectArtifactBlueprint
                    {
                        Name = LocalizedString.Create(
                            (Const.InvariantCulture, "Textures and other images"),
                            (Const.CzechCulture, "Textury a ostatní obrázky"),
                            (Const.SlovakCulture, "Textúry a ostatné obrázky")
                        ),
                        Description = null,
                        Arity = ArgumentArity.ZeroOrMore,
                        ShardBlueprints = ImmutableDictionary<ShardKind, ProjectArtifactShardBlueprint>.Empty
                            .Add(
                                ShardKind.Image,
                                new ProjectArtifactShardBlueprint
                                {
                                    Name = LocalizedString.Create(
                                        (Const.InvariantCulture, "Texture/other image"),
                                        (Const.CzechCulture, "Textura/ostatní obrázek"),
                                        (Const.SlovakCulture, "Textúra/ostatný obrázok")
                                    ),
                                    Description = null,
                                    Arity = ArgumentArity.ExactlyOne
                                }
                            )
                    }
                )
        };
    }

    [Obsolete("Replaced by the blueprint system.")]
    public record ProjectArtifactBlueprint
    {
        public required LocalizedString Name { get; init; }
        public LocalizedString? Description { get; init; }
        public required ArgumentArity Arity { get; init; }

        public ImmutableDictionary<ShardKind, ProjectArtifactShardBlueprint> ShardBlueprints { get; init; }
            = ImmutableDictionary<ShardKind, ProjectArtifactShardBlueprint>.Empty;
    }

    [Obsolete("Replaced by the blueprint system.")]
    public record ProjectArtifactShardBlueprint
    {
        public required LocalizedString Name { get; init; }
        public LocalizedString? Description { get; init; }
        public required ArgumentArity Arity { get; init; }
    }
}
