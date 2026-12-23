#pragma warning disable 0618

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using FFMpegCore;
using Kafe.Requirements;
using Kafe.Data;
using Kafe.Data.Aggregates;
using Kafe.Data.Events;
using Kafe.Media;
using Kafe.Media.Requirements;
using Kafe.Legacy.Requirements;
using Kafe.Mate.Requirements;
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
        KafeObjectFactory kof
    ) : IEventCorrection
    {
        public static readonly Hrib LemmaOrgId = Hrib.Parse("lemmafimuni");
        public static readonly Hrib MateOrgId = Hrib.Parse("mate-fimuni");

        public static readonly Hrib WmaBlueprintId = Hrib.Parse("lgc-wma-prj");
        public static readonly Hrib WmaFilmBlueprintId = Hrib.Parse("lgc-wma-fil");
        public static readonly Hrib MateBlueprintId = Hrib.Parse("lgc-mate-bp");
        public static readonly Hrib FfffimuBlueprint23Id = Hrib.Parse("lgc-fffi-23");
        public static readonly Hrib FfffimuBlueprint24Id = Hrib.Parse("lgc-fffi-24");
        public static readonly Hrib FfffimuBlueprint25Id = Hrib.Parse("lgc-fffi-25");
        public static readonly Hrib FfffimuBlueprint26Id = Hrib.Parse("lgc-fffi-26");
        public static readonly Hrib FfffimuBlueprint27Id = Hrib.Parse("lgc-fffi-27");
        public const string FffimuGroupPrefixCs = "Filmový festival FI MU";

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

            var blueprints = new[]
            {
                GetWmaBlueprint(kof),
                GetLegacyWmaFilmBlueprint(kof),
                GetFffimu23Blueprint(kof),
                GetFffimu24Blueprint(kof),
                GetFffimu25Blueprint(kof),
                GetFffimu26Blueprint(kof),
                GetFffimu27Blueprint(kof),
                GetMateBlueprint(kof)
            };

            var createdBlueprintIds = new HashSet<Hrib>();
            foreach (var blueprint in blueprints)
            {
                if (blueprint.OrganizationId is not null)
                {
                    var organization = await db.Events.AggregateStreamAsync<OrganizationInfo>(blueprint.OrganizationId, token: ct);
                    if (organization is null)
                    {
                        logger.LogWarning(
                            "Not adding blueprint {BlueprintId}. Its organization {OrganizationId} does not exist.",
                            blueprint.Id,
                            blueprint.OrganizationId
                        );
                        continue;
                    }
                }

                db.Events.KafeStartStream<BlueprintInfo>(
                    Hrib.Parse(blueprint.Id),
                    new BlueprintCreated(
                        BlueprintId: blueprint.Id,
                        CreationMethod: blueprint.CreationMethod,
                        OrganizationId: blueprint.OrganizationId,
                        Name: blueprint.Name
                    ),
                    new BlueprintPropertiesSet(
                        BlueprintId: blueprint.Id,
                        Properties: blueprint.Properties
                    )
                );
                createdBlueprintIds.Add(blueprint.Id);
            }

            // NB: Marten appends to existing streams before creating new ones. Create the blueprints before
            //     appending project-group changes that reference them.
            await db.SaveChangesAsync(ct);

            var migratorGroupIds = (await db.Query<ProjectInfo>()
                    .Where(p => p.CreationMethod == CreationMethod.Migrator)
                    .Select(p => p.ProjectGroupId)
                    .ToListAsync(ct))
                .ToHashSet();
            var groups = await db.Query<ProjectGroupInfo>().ToListAsync(ct);
            foreach (var group in groups)
            {
                var groupName = ((LocalizedString)group.Name).ToString(Const.CzechCultureName);
                Hrib blueprintId;
                if (group.OrganizationId == MateOrgId.ToString())
                {
                    blueprintId = MateBlueprintId;
                }
                else if (group.CreationMethod == CreationMethod.Migrator || migratorGroupIds.Contains(group.Id))
                {
                    blueprintId = WmaBlueprintId;
                }
                else
                {
                    blueprintId = groupName switch
                    {
                        not null when groupName.StartsWith($"{FffimuGroupPrefixCs} #23") => FfffimuBlueprint23Id,
                        not null when groupName.StartsWith($"{FffimuGroupPrefixCs} #24") => FfffimuBlueprint24Id,
                        not null when groupName.StartsWith($"{FffimuGroupPrefixCs} #25") => FfffimuBlueprint25Id,
                        not null when groupName.StartsWith($"{FffimuGroupPrefixCs} #26") => FfffimuBlueprint26Id,
                        not null when groupName.StartsWith($"{FffimuGroupPrefixCs} #27") => FfffimuBlueprint27Id,
                        _ => Hrib.Empty
                    };
                }

                if (group.BlueprintId == blueprintId || blueprintId.IsEmpty
                    || !createdBlueprintIds.Contains(blueprintId.ToString()))
                {
                    continue;
                }

                db.Events.KafeAppend(
                    group.Id,
                    new ProjectGroupInfoChanged(
                        ProjectGroupId: group.Id,
                        BlueprintId: blueprintId.ToString()
                    )
                );
            }
        }

        public static BlueprintInfo GetMateBlueprint(KafeObjectFactory kof)
        {
            return new BlueprintInfo(
                Id: MateBlueprintId.ToString(),
                CreationMethod: CreationMethod.Manual,
                CreatedAt: DateTimeOffset.Parse("2025-04-21", CultureInfo.InvariantCulture),
                OrganizationId: MateOrgId.ToString(),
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
                        requirements: kof.WrapMany(
                            new RequiredRequirement(),
                            new TypeRequirement([CommonMod.Types.Scalar.LocalizedString]),
                            new StringLengthRequirement(1, 42),
                            new RequiredLanguagesRequirement([[Const.InvariantCultureCode]], [])
                        )
                    ),
                    [DescriptionProp] = new(
                        name: LocalizedString.Create(
                            (Const.InvariantCulture, "Project description"),
                            (Const.CzechCulture, "Popis projektu"),
                            (Const.SlovakCulture, "Popis projektu")
                        ),
                        requirements: kof.WrapMany(
                            new TypeRequirement([CommonMod.Types.Scalar.LocalizedString]),
                            new StringLengthRequirement(0, 10000)
                        )
                    ),
                    [BlendProp] = CreateShardArrayProp(
                        kof,
                        ("3D Model", "3D model", "3D model"),
                        Mate.MateMod.Types.Shard.Blend,
                        minimumCount: 1,
                        // NB: The only MATE group was related to HW2 so this hard-coded value is fine.
                        additionalRequirements: kof.WrapMany(new PigeonsHomeworkRequirement("Homework 2 - Composition"))
                    ),
                    [RenderedImagesProp] = CreateShardArrayProp(
                        kof,
                        ("Rendered images", "Vyrenderované obrázky", "Vyrenderované obrázky"),
                        MediaMod.Types.Shard.Image,
                        minimumCount: 1
                    ),
                    [RenderedAnimationsProp] = CreateShardArrayProp(
                        kof,
                        ("Rendered animations", "Vyrenderované animace", "Vyrenderované animácie"),
                        MediaMod.Types.Shard.Media,
                        minimumCount: 0
                    ),
                    [TexturesProp] = CreateShardArrayProp(
                        kof,
                        ("Textures and other images", "Textury a ostatní obrázky", "Textúry a ostatné obrázky"),
                        MediaMod.Types.Shard.Image,
                        minimumCount: 0
                    )
                }.ToImmutableDictionary()
            );
        }

        public static BlueprintInfo GetWmaBlueprint(KafeObjectFactory kof)
        {
            return new BlueprintInfo(
                Id: WmaBlueprintId.ToString(),
                CreationMethod: CreationMethod.Manual,
                CreatedAt: DateTimeOffset.Parse("2025-04-21", CultureInfo.InvariantCulture),
                OrganizationId: LemmaOrgId.ToString(),
                Name: LocalizedString.CreateInvariant("WMA Project (legacy)"),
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
                        requirements: kof.WrapMany(
                            new RequiredRequirement(),
                            new TypeRequirement([CommonMod.Types.Scalar.LocalizedString]),
                            new RequiredLanguagesRequirement([[Const.InvariantCultureCode]], [])
                        )
                    ),
                    [DescriptionProp] = new(
                        name: LocalizedString.Create(
                            (Const.InvariantCulture, "Project description"),
                            (Const.CzechCulture, "Popis projektu"),
                            (Const.SlovakCulture, "Popis projektu")
                        ),
                        requirements: kof.WrapMany(
                            new RequiredRequirement(),
                            new TypeRequirement([CommonMod.Types.Scalar.LocalizedString]),
                            new RequiredLanguagesRequirement([[Const.InvariantCultureCode]], [])
                        )
                    ),
                    [GenreProp] = new(
                        name: LocalizedString.Create(
                            (Const.InvariantCulture, "Genre"),
                            (Const.CzechCulture, "Žánr"),
                            (Const.SlovakCulture, "Žáner")
                        ),
                        requirements: kof.WrapMany(
                            new RequiredRequirement(),
                            new TypeRequirement([CommonMod.Types.Scalar.LocalizedString])
                        )
                    ),
                    [ReleasedOnProp] = new(
                        name: LocalizedString.Create(
                            (Const.InvariantCulture, "Release date"),
                            (Const.CzechCulture, "Datum vydání"),
                            (Const.SlovakCulture, "Dátum vydania")
                        ),
                        requirements: kof.WrapMany(
                            new TypeRequirement([CommonMod.Types.Scalar.DateTime])
                        )
                    ),
                    [CastProp] = new(
                        name: LocalizedString.Create(
                            (Const.InvariantCulture, "Cast"),
                            (Const.CzechCulture, "Herci"),
                            (Const.SlovakCulture, "Herci")
                        ),
                        requirements: kof.WrapMany(
                            new TypeRequirement([CommonMod.Types.Scalar.AuthorRef with { IsArray = true }])
                        )
                    ),
                    [CrewProp] = new(
                        name: LocalizedString.Create(
                            (Const.InvariantCulture, "Crew"),
                            (Const.CzechCulture, "Štáb"),
                            (Const.SlovakCulture, "Štáb")
                        ),
                        requirements: kof.WrapMany(
                            new TypeRequirement([CommonMod.Types.Scalar.AuthorRef with { IsArray = true }])
                        )
                    ),
                    [VideosProp] = new(
                        name: LocalizedString.Create(
                            (Const.InvariantCulture, "Videos"),
                            (Const.CzechCulture, "Videa"),
                            (Const.SlovakCulture, "Videá")
                        ),
                        requirements: kof.WrapMany(
                            new TypeRequirement([CommonMod.Types.Scalar.ArtifactRef with { IsArray = true }]),
                            new EachItemRequirement(
                                Requirements: kof.WrapMany(
                                    new BlueprintRequirement(WmaFilmBlueprintId.ToString())
                                )
                            )
                        )
                    ),
                    [FilmProp] = new(
                        name: LocalizedString.Create(
                            (Const.InvariantCulture, "Film"),
                            (Const.CzechCulture, "Film"),
                            (Const.SlovakCulture, "Film")
                        ),
                        requirements: kof.WrapMany(
                            new TypeRequirement([CommonMod.Types.Scalar.ShardRef]),
                            new ShardPayloadTypeRequirement([MediaMod.Types.Shard.Media])
                        )
                    )
                }.ToImmutableDictionary()
            );
        }

        public static BlueprintInfo GetLegacyWmaFilmBlueprint(KafeObjectFactory kof)
        {
            return new BlueprintInfo(
                Id: WmaFilmBlueprintId.ToString(),
                CreationMethod: CreationMethod.Manual,
                CreatedAt: DateTimeOffset.Parse("2025-04-21", CultureInfo.InvariantCulture),
                OrganizationId: LemmaOrgId.ToString(),
                Name: LocalizedString.CreateInvariant("WMA Film (legacy)"),
                Description: null,
                AllowAdditionalProperties: false,
                Properties: new Dictionary<string, BlueprintProperty>
                {
                    [NameProp] = new(
                        name: LocalizedString.Create(
                            (Const.InvariantCulture, "Film title"),
                            (Const.CzechCulture, "Název filmu"),
                            (Const.SlovakCulture, "Názov filmu")
                        ),
                        requirements: kof.WrapMany(
                            new RequiredRequirement(),
                            new TypeRequirement([CommonMod.Types.Scalar.LocalizedString])
                        )
                    ),
                    [FilmProp] = new(
                        name: LocalizedString.Create(
                            (Const.InvariantCulture, "Film"),
                            (Const.CzechCulture, "Film"),
                            (Const.SlovakCulture, "Film")
                        ),
                        requirements: kof.WrapMany(
                            new RequiredRequirement(),
                            new TypeRequirement([CommonMod.Types.Scalar.ShardRef]),
                            new ShardPayloadTypeRequirement([MediaMod.Types.Shard.Media])
                        )
                    )
                }.ToImmutableDictionary()
            );
        }

        public static BlueprintInfo GetFffimu23Blueprint(KafeObjectFactory kof)
        {
            return new BlueprintInfo(
                Id: FfffimuBlueprint23Id.ToString(),
                CreationMethod: CreationMethod.Manual,
                CreatedAt: DateTimeOffset.Parse("2025-04-21", CultureInfo.InvariantCulture),
                OrganizationId: LemmaOrgId.ToString(),
                Name: LocalizedString.Create(
                    (Const.InvariantCulture, "FFFI MU 2023 Submission (legacy)"),
                    (Const.CzechCulture, "Přihláška na FFFIMU 2023 (legacy)")
                ),
                Description: null,
                AllowAdditionalProperties: false,
                Properties: new Dictionary<string, BlueprintProperty>
                {
                    [NameProp] = new(
                        name: LocalizedString.Create(
                            (Const.InvariantCulture, "Film title"),
                            (Const.CzechCulture, "Název filmu"),
                            (Const.SlovakCulture, "Názov filmu")
                        ),
                        requirements: kof.WrapMany(
                            new RequiredRequirement(),
                            new TypeRequirement([CommonMod.Types.Scalar.LocalizedString]),
                            new StringLengthRequirement(1, 42),
                            new RequiredLanguagesRequirement([["en"], ["cs", "sk"]], [])
                        )
                    ),
                    [DescriptionProp] = new(
                        name: LocalizedString.Create(
                            (Const.InvariantCulture, "Film description"),
                            (Const.CzechCulture, "Popis filmu"),
                            (Const.SlovakCulture, "Popis filmu")
                        ),
                        requirements: kof.WrapMany(
                            new RequiredRequirement(),
                            new TypeRequirement([CommonMod.Types.Scalar.LocalizedString]),
                            new StringLengthRequirement(50, 200),
                            new RequiredLanguagesRequirement([["en"], ["cs", "sk"]], [])
                        )
                    ),
                    [GenreProp] = new(
                        name: LocalizedString.Create(
                            (Const.InvariantCulture, "Genre"),
                            (Const.CzechCulture, "Žánr"),
                            (Const.SlovakCulture, "Žáner")
                        ),
                        requirements: kof.WrapMany(
                            new RequiredRequirement(),
                            new TypeRequirement([CommonMod.Types.Scalar.LocalizedString]),
                            new StringLengthRequirement(1, 32)
                        )
                    ),
                    [ReleasedOnProp] = new(
                        name: LocalizedString.Create(
                            (Const.InvariantCulture, "Release date"),
                            (Const.CzechCulture, "Datum vydání"),
                            (Const.SlovakCulture, "Dátum vydania")
                        ),
                        requirements: kof.WrapMany(
                            new TypeRequirement([CommonMod.Types.Scalar.DateTime])
                        )
                    ),
                    [CastProp] = new(
                        name: LocalizedString.Create(
                            (Const.InvariantCulture, "Cast"),
                            (Const.CzechCulture, "Herci"),
                            (Const.SlovakCulture, "Herci")
                        ),
                        requirements: kof.WrapMany(
                            new TypeRequirement([CommonMod.Types.Scalar.AuthorRef with { IsArray = true }])
                        )
                    ),
                    [CrewProp] = new(
                        name: LocalizedString.Create(
                            (Const.InvariantCulture, "Crew"),
                            (Const.CzechCulture, "Štáb"),
                            (Const.SlovakCulture, "Štáb")
                        ),
                        requirements: kof.WrapMany(
                            new RequiredRequirement(),
                            new TypeRequirement([CommonMod.Types.Scalar.AuthorRef with { IsArray = true }])
                        )
                    ),
                    [FilmProp] = new(
                        name: LocalizedString.Create(
                            (Const.InvariantCulture, "Film"),
                            (Const.CzechCulture, "Film"),
                            (Const.SlovakCulture, "Film")
                        ),
                        requirements: kof.WrapMany(
                            new RequiredRequirement(),
                            new TypeRequirement([CommonMod.Types.Scalar.ShardRef]),
                            new ShardPayloadTypeRequirement([MediaMod.Types.Shard.Media]),
                            new ShardMimeTypeRequirement(["video/mp4", "video/x-matroska", "video/matroska"]),
                            new ShardFileLengthRequirement(Min: null, Max: 2L << 30), // 2GiB
                            new ShardLinkRequirement(
                                MediaMod.Types.ShardLink.Subtitles,
                                min: 1,
                                max: 1,
                                requirements: kof.WrapMany(
                                    new ShardPayloadTypeRequirement([MediaMod.Types.Shard.Subtitles]),
                                    new SubtitlesCodecRequirement(["subrip", "ass"], [])
                                )
                            ),
                            new MediaStreamCodecRequirement(["aac", "mp3", "flac"], [], MediaStreamKind.Audio),
                            new MediaStreamCodecRequirement(["h264", "mpeg4"], [], MediaStreamKind.Video),
                            new MediaBitrateRequirement(Min: 192_000, Max: null, Kind: MediaBitrateKind.Audio),
                            new MediaBitrateRequirement(Min: 10_000_000, Max: 20_000_000, Kind: MediaBitrateKind.Total),
                            new VideoFramerateRequirement([24.0], []),
                            new MediaDurationRequirement(Min: null, Max: TimeSpan.FromMinutes(8)),
                            new MediaShorterSideRequirement(1080),
                            new MediaStreamCountRequirement(1, 1, MediaStreamKind.Video),
                            new MediaStreamCountRequirement(1, 1, MediaStreamKind.Audio)
                        )
                    ),
                    [VideoAnnotationProp] = new(
                        name: LocalizedString.Create(
                            (Const.InvariantCulture, "Video-Annotation"),
                            (Const.CzechCulture, "Videoanotace"),
                            (Const.SlovakCulture, "Videoanotácia")
                        ),
                        requirements: kof.WrapMany(
                            new TypeRequirement([CommonMod.Types.Scalar.ShardRef]),
                            new ShardPayloadTypeRequirement([MediaMod.Types.Shard.Media]),
                            new ShardMimeTypeRequirement(["video/mp4", "video/x-matroska", "video/matroska"]),
                            new ShardFileLengthRequirement(Min: null, Max: 512L << 20), // 512 MiB
                            new ShardLinkRequirement(
                                MediaMod.Types.ShardLink.Subtitles,
                                min: 1,
                                max: 1,
                                requirements: kof.WrapMany(
                                    new ShardPayloadTypeRequirement([MediaMod.Types.Shard.Subtitles]),
                                    new SubtitlesCodecRequirement(["subrip", "ass"], [])
                                )
                            ),
                            new MediaStreamCodecRequirement(["aac", "mp3", "flac"], [], MediaStreamKind.Audio),
                            new MediaStreamCodecRequirement(["h264", "mpeg4"], [], MediaStreamKind.Video),
                            new MediaBitrateRequirement(Min: 192_000, Max: null, Kind: MediaBitrateKind.Audio),
                            new MediaBitrateRequirement(Min: 10_000_000, Max: 20_000_000, Kind: MediaBitrateKind.Total),
                            new VideoFramerateRequirement([24.0], []),
                            new MediaDurationRequirement(Min: null, Max: TimeSpan.FromSeconds(30)),
                            new MediaShorterSideRequirement(1080),
                            new MediaStreamCountRequirement(1, 1, MediaStreamKind.Video),
                            new MediaStreamCountRequirement(1, 1, MediaStreamKind.Audio)
                        )
                    ),
                    [CoverPhotosProp] = new(
                        name: LocalizedString.Create(
                            (Const.InvariantCulture, "Cover photos"),
                            (Const.CzechCulture, "Titulní fotografie"),
                            (Const.SlovakCulture, "Titulné fotografie")
                        ),
                        requirements: kof.WrapMany(
                            new RequiredRequirement(),
                            new TypeRequirement([CommonMod.Types.Scalar.ShardRef with { IsArray = true }]),
                            new ArrayLengthRequirement(Min: 1, Max: 5),
                            new EachItemRequirement(
                                Requirements: kof.WrapMany(
                                    new ShardPayloadTypeRequirement([MediaMod.Types.Shard.Image]),
                                    new ShardMimeTypeRequirement(["image/jpeg", "image/png"]),
                                    new MediaShorterSideRequirement(1080),
                                    new MediaAspectRatioRequirement("4:3", "16:9")
                                )
                            )
                        )
                    )
                }.ToImmutableDictionary()
            );
        }

        public static BlueprintInfo GetFffimu24Blueprint(KafeObjectFactory kof)
        {
            // Changes:
            // - Add bitrate tolerance to Film and VideoAnnotation

            var prev = GetFffimu23Blueprint(kof);
            return prev with
            {
                Id = FfffimuBlueprint24Id.ToString(),
                Name = LocalizedString.Create(
                    (Const.InvariantCulture, "FFFI MU 2024 Submission (legacy)"),
                    (Const.CzechCulture, "Přihláška na FFFIMU 2024 (legacy)")
                ),
                Properties = prev.Properties
                    .SetItem(FilmProp, prev.Properties[FilmProp] with
                    {
                        Requirements = prev.Properties[FilmProp].Requirements
                            .RemoveAll(r => r.Value is MediaBitrateRequirement { Kind: MediaBitrateKind.Total })
                            .Add(kof.Wrap(new MediaBitrateRequirement(
                                Min: 10_000_000,
                                Max: 20_000_000,
                                Kind: MediaBitrateKind.Total,
                                Tolerance: 1_000_000
                            )))
                    })
                    .SetItem(VideoAnnotationProp, prev.Properties[VideoAnnotationProp] with
                    {
                        Requirements = prev.Properties[VideoAnnotationProp].Requirements
                            .RemoveAll(r => r.Value is MediaBitrateRequirement { Kind: MediaBitrateKind.Total })
                            .Add(kof.Wrap(new MediaBitrateRequirement(
                                Min: 10_000_000,
                                Max: 20_000_000,
                                Kind: MediaBitrateKind.Total,
                                Tolerance: 1_000_000
                            )))
                    })
            };
        }

        public static BlueprintInfo GetFffimu25Blueprint(KafeObjectFactory kof)
        {
            // Changes:
            // - ASS subtitles no longer accepted
            // - 25 FPS accepted

            var prev = GetFffimu24Blueprint(kof);
            return prev with
            {
                Id = FfffimuBlueprint25Id.ToString(),
                Name = LocalizedString.Create(
                    (Const.InvariantCulture, "FFFI MU 2025 Submission (legacy)"),
                    (Const.CzechCulture, "Přihláška na FFFIMU 2025 (legacy)")
                ),
                Properties = prev.Properties
                    .SetItem(FilmProp, prev.Properties[FilmProp] with
                    {
                        Requirements = prev.Properties[FilmProp].Requirements
                            .RemoveAll(r => r.Value is VideoFramerateRequirement)
                            .Add(
                                kof.Wrap(
                                    new VideoFramerateRequirement([24.0, 25.0], [])
                                )
                            )
                            .RemoveAll(r => r.Value is ShardLinkRequirement)
                            .AddRange(prev.Properties[FilmProp].Requirements
                                .Select(r => r.Value)
                                .OfType<ShardLinkRequirement>()
                                .Select(r => kof.Wrap(r with
                                {
                                    Requirements = r.Requirements
                                        .RemoveAll(q => q.Value is SubtitlesCodecRequirement)
                                        .Add(kof.Wrap(new SubtitlesCodecRequirement(["subrip"], [])))
                                })))
                    })
                    .SetItem(VideoAnnotationProp, prev.Properties[VideoAnnotationProp] with
                    {
                        Requirements = prev.Properties[VideoAnnotationProp].Requirements
                            .RemoveAll(r => r.Value is VideoFramerateRequirement)
                            .Add(
                                kof.Wrap(
                                    new VideoFramerateRequirement([24.0, 25.0], [])
                                )
                            )
                            .RemoveAll(r => r.Value is ShardLinkRequirement)
                            .AddRange(prev.Properties[VideoAnnotationProp].Requirements
                                .Select(r => r.Value)
                                .OfType<ShardLinkRequirement>()
                                .Select(r => kof.Wrap(r with
                                {
                                    Requirements = r.Requirements
                                        .RemoveAll(q => q.Value is SubtitlesCodecRequirement)
                                        .Add(kof.Wrap(new SubtitlesCodecRequirement(["subrip"], [])))
                                })))
                    }
                )
            };
        }

        public static BlueprintInfo GetFffimu26Blueprint(KafeObjectFactory kof)
        {
            // Changes:
            // - Added AiUsageDeclaration
            // - Added HearAboutUs
            // - Added BtsPhotos
            // - Added crew-role requirements
            // - Removed video annotations
            // - Remove the genre length requirement because it was turned into a selection box

            var prev = GetFffimu25Blueprint(kof);
            return prev with
            {
                Id = FfffimuBlueprint26Id.ToString(),
                Name = LocalizedString.Create(
                    (Const.InvariantCulture, "FFFIMU 2026 Registration (legacy)"),
                    (Const.CzechCulture, "Přihláška na FFFIMU 2026 (legacy)")
                ),
                Properties = prev.Properties
                    .SetItem(
                        GenreProp,
                        prev.Properties[GenreProp] with
                        {
                            Requirements = prev.Properties[GenreProp].Requirements
                                .RemoveAll(r => r.Value is StringLengthRequirement)
                        }
                    )
                    .SetItem(
                        CrewProp,
                        prev.Properties[CrewProp] with
                        {
                            Requirements = prev.Properties[CrewProp].Requirements.AddRange(
                                kof.WrapMany(
                                    new EachItemRequirement(kof.WrapMany(new AuthorHasRoleRequirement())),
                                    new RequiredAuthorRolesRequirement(
                                        ["director", "story", "screenwriter", "producer"]
                                    )
                                )
                            )
                        }
                    )
                    .Remove(VideoAnnotationProp)
                    .Add(
                        AiUsageDeclarationProp,
                        new BlueprintProperty(
                            name: LocalizedString.Create(
                                (Const.InvariantCulture, "Generative AI usage declaration"),
                                (Const.CzechCulture, "Prohlášení o použití generativní umělé inteligence"),
                                (Const.SlovakCulture, "Vyhlásenie o použití generatívnej umelej inteligencie")
                            ),
                            requirements: kof.WrapMany(
                                new RequiredRequirement(),
                                new TypeRequirement([CommonMod.Types.Scalar.String]),
                                // NB: it needs 3+ charactes because it is in a `<Y|N> <User-suplied text>` format
                                new StringLengthRequirement(Min: 3, Max: 1000)
                            )
                        )
                    )
                    .Add(
                        HearAboutUsProp,
                        new BlueprintProperty(
                            name: LocalizedString.Create(
                                (Const.InvariantCulture, "How did you find out about us?"),
                                (Const.CzechCulture, "Jak jste se o nás dozvědeli?"),
                                (Const.SlovakCulture, "Ako ste sa o nás dozvedeli?")
                            ),
                            requirements: kof.WrapMany(
                                new RequiredRequirement(),
                                new TypeRequirement([CommonMod.Types.Scalar.String]),
                                new StringLengthRequirement(Min: 1, Max: 1000)
                            )
                        )
                    )
                    .Add(
                        BtsPhotosProp,
                        new BlueprintProperty(
                            name: LocalizedString.Create(
                                (Const.InvariantCulture, "Behind-the-scenes photos"),
                                (Const.CzechCulture, "Fotografie ze zákulisí"),
                                (Const.SlovakCulture, "Fotografie zo zákulisia")
                            ),
                            requirements: kof.WrapMany(
                                new TypeRequirement([CommonMod.Types.Scalar.ShardRef with { IsArray = true }]),
                                new ArrayLengthRequirement(Min: 0, Max: 5),
                                new EachItemRequirement(
                                    kof.WrapMany(
                                        new ShardPayloadTypeRequirement([MediaMod.Types.Shard.Image]),
                                        new ShardMimeTypeRequirement(["image/jpeg", "image/png"]),
                                        new MediaShorterSideRequirement(1080),
                                        new MediaAspectRatioRequirement("4:3", "16:9")
                                    )
                                )
                            )
                        )
                    )
            };
        }

        public static BlueprintInfo GetFffimu27Blueprint(KafeObjectFactory kof)
        {
            // Changes:
            // - Added IsPublishedForUnlimitedTime
            // - Added Licenses
            // - Added support for films in MOV containers
            // - Added support for films in the HEVC codec
            // - Removed support for the MPEG-4 codec
            // - Added support for audio in the WAV codec (pcm_s16le, pcm_s24le)
            // - Maximum film file length increased to 8 GiB
            // - Changed the bitrate req. to [20, 100] Mbps
            // - Changed accepted FPS to 25 and 50
            // - Removed requirement on audio bitrate

            var prev = GetFffimu26Blueprint(kof);
            var prevFilmReqs = prev.Properties[FilmProp].Requirements.Select(o => o.Value).ToImmutableArray();
            return prev with
            {
                Id = FfffimuBlueprint27Id.ToString(),
                Name = LocalizedString.Create(
                    (Const.InvariantCulture, "FFFIMU 2027 Registration (legacy)"),
                    (Const.CzechCulture, "Přihláška na FFFIMU 2027 (legacy)")
                ),
                Properties = prev.Properties
                    .Add(
                        IsPublishedForUnlimitedTimeProp,
                        new BlueprintProperty(
                            name: LocalizedString.Create(
                                (Const.InvariantCulture, "Publish for unlimited time"),
                                (Const.CzechCulture, "Publikovat neomezeně"),
                                (Const.SlovakCulture, "Publikovať neobmedzene")
                            ),
                            requirements: kof.WrapMany(
                                new TypeRequirement(
                                    [CommonMod.Types.Scalar.Boolean]
                                )
                            )
                        )
                    )
                    .Add(
                        LicensesProp,
                        new BlueprintProperty(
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
                            requirements: kof.WrapMany(
                                new TypeRequirement(
                                    [CommonMod.Types.Scalar.ShardRef with { IsArray = true }]
                                ),
                                new ArrayLengthRequirement(
                                    Min: 0,
                                    Max: 50
                                ),
                                new EachItemRequirement(
                                    Requirements: kof.WrapMany(
                                        new ShardPayloadTypeRequirement(
                                            [CommonMod.Types.Shard.Blob]
                                        ),
                                        new ShardFileLengthRequirement(
                                            Min: null,
                                            Max: 10 << 20
                                        )
                                    )
                                )
                            )
                        )
                    )
                    .SetItem(
                        FilmProp,
                        prev.Properties[FilmProp] with
                        {
                            Requirements = kof.WrapMany(
                                prevFilmReqs
                                    .RemoveAll(r => r is MediaStreamCodecRequirement { Kind: MediaStreamKind.Video })
                                    .AddRange(
                                        prevFilmReqs
                                            .Where(r => r is MediaStreamCodecRequirement { Kind: MediaStreamKind.Video }
                                            )
                                            .OfType<MediaStreamCodecRequirement>()
                                            .Select(r => r with
                                            {
                                                Include = r.Include.Remove("mpeg4").Add("hevc")
                                            }
                                            )
                                    )
                                    .RemoveAll(r => r is ShardMimeTypeRequirement)
                                    .AddRange(
                                        prevFilmReqs
                                            .Where(r => r is ShardMimeTypeRequirement)
                                            .OfType<ShardMimeTypeRequirement>()
                                            .Select(r => r with
                                            {
                                                Include = r.Include.Add("video/quicktime")
                                            }
                                            )
                                    )
                                    .RemoveAll(r => r is MediaStreamCodecRequirement { Kind: MediaStreamKind.Audio })
                                    .AddRange(prevFilmReqs
                                        .Where(r => r is MediaStreamCodecRequirement { Kind: MediaStreamKind.Audio })
                                        .OfType<MediaStreamCodecRequirement>()
                                        .Select(r => r with
                                        {
                                            Include = r.Include.AddRange("pcm_s16le", "pcm_s24le")
                                        })
                                    )
                                    .RemoveAll(r => r is ShardFileLengthRequirement)
                                    .AddRange(prevFilmReqs
                                        .Where(r => r is ShardFileLengthRequirement)
                                        .OfType<ShardFileLengthRequirement>()
                                        .Select(r => r with
                                        {
                                            Max = 8L << 30 // 8 GiB
                                        })
                                    )
                                    .RemoveAll(r => r is MediaBitrateRequirement { Kind: MediaBitrateKind.Audio })
                                    .RemoveAll(r => r is MediaBitrateRequirement { Kind: MediaBitrateKind.Total })
                                    .AddRange(prevFilmReqs
                                        .Where(r => r is MediaBitrateRequirement { Kind: MediaBitrateKind.Total })
                                        .OfType<MediaBitrateRequirement>()
                                        .Select(r => r with
                                        {
                                            Min = 20_000_000,
                                            Max = 100_000_000,
                                            Tolerance = 1_000_000
                                        })
                                    )
                                    .RemoveAll(r => r is VideoFramerateRequirement)
                                    .Add(new VideoFramerateRequirement([25.0, 50.0]))
                            )
                        }
                    )
            };
        }

        private static BlueprintProperty CreateShardArrayProp(
            KafeObjectFactory kof,
            (string Invariant, string Czech, string Slovak) names,
            KafeType payloadType,
            int minimumCount,
            ImmutableArray<KafeObject> additionalRequirements = default
        )
        {
            var perItemRequirements = kof.WrapMany(new ShardPayloadTypeRequirement([payloadType]));
            if (!additionalRequirements.IsDefaultOrEmpty)
            {
                perItemRequirements = perItemRequirements.AddRange(additionalRequirements);
            }
            var requirements = kof.WrapMany(
                new TypeRequirement([CommonMod.Types.Scalar.ShardRef with { IsArray = true }]),
                new ArrayLengthRequirement(minimumCount, null),
                new EachItemRequirement(perItemRequirements)
            );
            if (minimumCount > 0)
            {
                requirements = requirements.Insert(0, kof.Wrap(new RequiredRequirement()));
            }

            return new BlueprintProperty(
                name: LocalizedString.Create(
                    (Const.InvariantCulture, names.Invariant),
                    (Const.CzechCulture, names.Czech),
                    (Const.SlovakCulture, names.Slovak)
                ),
                requirements: requirements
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
        public static readonly ProjectBlueprint TemporaryProjectBlueprint = new ProjectBlueprint
        {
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
                                }
                            )
                    }
                )
        };

        // LEMMA PROJECT BLUEPRINT
        [Obsolete("This temporary blueprint has been replaced by the blueprint system.")]
        public static readonly ProjectBlueprint TemporaryLemmaProjectBlueprint = new ProjectBlueprint
        {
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
                        Description = LocalizedString.Create(
                            (Const.InvariantCulture, "Your film."),
                            (Const.CzechCulture, "Váš film."),
                            (Const.SlovakCulture, "Váš film.")
                        ),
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
                                    Description = LocalizedString.Create(
                                        (
                                            Const.InvariantCulture,
                                            "The film must strictly follow our mandatory technical specifications that "
                                            +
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
                                }
                            )
                    }
                )
                // Annotation Photographs
                .Add(
                    LegacyBlueprintsCorrection.CoverPhotoBlueprintSlot,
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
                                "Annotation photographs of your film. Choose photographs that will represent your film "
                                +
                                "in our digital and printed festival graphics. These can be either screenshots of the "
                                +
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
                                "to byť buď snímky obrazovky filmových scén, alebo vaše vlastné fotografie. Vkladajte "
                                +
                                "prosím iba fotografie bez textov a rámčekov!"
                            )
                        ),
                        Arity = new ArgumentArity(Const.LemmaCoverPhotoMinCount, Const.CoverPhotoMaxCount),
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
                                    Description = LocalizedString.Create(
                                        (
                                            Const.InvariantCulture,
                                            "The annotation photographs must strictly follow our mandatory technical " +
                                            "specifications that can be found on the bottom of our registration page in "
                                            +
                                            "the 'Annotated photographs' section."
                                        ),
                                        (
                                            Const.CzechCulture,
                                            "Anotační fotografie musí striktně splňovat naše povinné technické specifikace, "
                                            +
                                            "které naleznete ve spodní části naší registrační stránky v sekci 'Anotační fotografie'."
                                        ),
                                        (
                                            Const.SlovakCulture,
                                            "Anotačné fotografie musia striktne spĺňať naše povinné technické špecifikácie, "
                                            +
                                            "ktoré nájdete v spodnej časti našej registračnej stránky v sekcii 'Anotační fotografie'."
                                        )
                                    ),
                                    Arity = ArgumentArity.ExactlyOne
                                }
                            )
                    }
                )
                // BTS Photographs
                .Add(
                    LegacyBlueprintsCorrection.BtsPhotoBlueprintSlot,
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
                            .Add(
                                ShardKind.Image,
                                new ProjectArtifactShardBlueprint
                                {
                                    Name = LocalizedString.Create(
                                        (Const.InvariantCulture, "Behind-the-scenes photograph file"),
                                        (Const.CzechCulture, "Soubor s fotografií ze zákulisí"),
                                        (Const.SlovakCulture, "Súbor s fotografiou zo zákulisia")
                                    ),
                                    Description = null,
                                    Arity = ArgumentArity.ExactlyOne
                                }
                            )
                    }
                )
                // License files
                .Add(
                    LegacyBlueprintsCorrection.LicenseFileBlueprintSlot,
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
                            .Add(
                                ShardKind.Blob,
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
        public static readonly ProjectBlueprint TemporaryMateProjectBlueprint = new ProjectBlueprint
        {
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
