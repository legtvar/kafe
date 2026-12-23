using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using JasperFx.Core;
using Kafe.Data;
using Kafe.Data.Aggregates;
using Kafe.Data.Events;
using Kafe.Legacy.Aggregates;
using Kafe.Media;
using Marten;
using Marten.Events;
using Microsoft.Extensions.Logging;

namespace Kafe.Legacy.Corrections
{
    [AutoCorrection("2026-12-02")]
    public sealed partial class ProjectArtifactCorrection(
        KafeObjectFactory kof,
        ILogger<ProjectArtifactCorrection> logger
    ) : IEventCorrection
    {
        public static readonly ImmutableDictionary<string, string> OrganicNamingMap = new Dictionary<string, string>()
        {
            ["Film"] = LegacyBlueprintsCorrection.FilmBlueprintSlot,
            ["Short Film"] = LegacyBlueprintsCorrection.FilmBlueprintSlot,

            ["Video-annotation"] = LegacyBlueprintsCorrection.VideoAnnotationBlueprintSlot,
            ["Anotace"] = LegacyBlueprintsCorrection.VideoAnnotationBlueprintSlot,
            ["Videoanotace"] = LegacyBlueprintsCorrection.VideoAnnotationBlueprintSlot,
            ["\"anotace\""] = LegacyBlueprintsCorrection.VideoAnnotationBlueprintSlot,
            ["Anotácia"] = LegacyBlueprintsCorrection.VideoAnnotationBlueprintSlot,

            ["Annotation photographs"] = LegacyBlueprintsCorrection.CoverPhotoBlueprintSlot,
            ["Anotační fotografie"] = LegacyBlueprintsCorrection.CoverPhotoBlueprintSlot,
            ["Anotačné fotografie"] = LegacyBlueprintsCorrection.CoverPhotoBlueprintSlot,
            ["Cover photo"] = LegacyBlueprintsCorrection.CoverPhotoBlueprintSlot,
            ["Cover photos"] = LegacyBlueprintsCorrection.CoverPhotoBlueprintSlot,
            ["Titulní fotografie"] = LegacyBlueprintsCorrection.CoverPhotoBlueprintSlot,

            ["Behind-the-scenes photographs"] = LegacyBlueprintsCorrection.BtsPhotoBlueprintSlot,
            ["Fotografie ze zákulisí"] = LegacyBlueprintsCorrection.BtsPhotoBlueprintSlot,
            ["Fotografie zo zákulisia"] = LegacyBlueprintsCorrection.BtsPhotoBlueprintSlot,

            ["3D Model"] = LegacyBlueprintsCorrection.BlendBlueprintSlot,
        }.ToImmutableDictionary(StringComparer.InvariantCultureIgnoreCase);

        public static readonly Regex LegacyArtifactRegex = GetLegacyArtifactRegex();

        public static readonly Regex WmaIdRegex = GetWmaIdRegex();

        public async Task Apply(IDocumentSession db, CancellationToken ct = default)
        {
            logger.LogInformation("Loading legacy data model.");
            var model = await LegacyArtifactDataModel.Load(db, kof, ct);
            if (model.Projects.Count == 0)
            {
                logger.LogInformation(
                    "No projects were found. Nothing can be migrated to the universal shard and artifact abstraction."
                );
                return;
            }

            // handle both WMA and later projects
            var mainArtifacts = new Dictionary<Hrib, Hrib>();
            var wmaFilmArtifactIds = new HashSet<Hrib>();
            foreach (var projectId in model.Projects.Keys)
            {
                var (mainArtifactId, wmaFilms) = MigrateProject(db, model, projectId);
                mainArtifacts[projectId] = mainArtifactId;
                wmaFilmArtifactIds.UnionWith(wmaFilms);
            }

            // handle orphaned artifacts that are not part of any project but are referenced by playlists
            var playlistArtifactIds = new HashSet<Hrib>();
            foreach (var playlistArtifactId in model.ArtifactsInPlaylists)
            {
                if (playlistArtifactIds.Contains(playlistArtifactId)
                    || mainArtifacts.ContainsValue(playlistArtifactId)
                    || wmaFilmArtifactIds.Contains(playlistArtifactId))
                {
                    continue;
                }

                MigrateWmaFilm(db, model, playlistArtifactId);
                playlistArtifactIds.Add(playlistArtifactId);
            }

            // handle orphaned artifacts that are not referenced by anything
            foreach (var artifact in model.Artifacts.Values)
            {
                if (playlistArtifactIds.Contains(artifact.Id)
                    || mainArtifacts.ContainsValue(artifact.Id)
                    || wmaFilmArtifactIds.Contains(artifact.Id))
                {
                    continue;
                }

                var name = GetArtifactName(model, artifact.Id);
                if (name != artifact.Name)
                {
                    db.Events.KafeAppend(
                        artifact.Id,
                        new ArtifactInfoChanged(
                            ArtifactId: artifact.Id,
                            Name: name,
                            AddedOn: null
                        )
                    );
                }
            }

            // link subtitles across all artifacts whether attached or not
            // NB: for every artifact that was EVER part of this project, try to link subtitles
            var subtitleLinkCount = 0;
            foreach (var legacyArtifactId in model.Artifacts.Keys)
            {
                subtitleLinkCount += LinkSubtitles(db, model, legacyArtifactId);
            }

            // NB: we need to make sure the artifacts we exist before we set them as main
            await db.SaveChangesAsync(ct);

            foreach (var (projectId, artifactId) in mainArtifacts)
            {
                db.Events.KafeAppend(
                    projectId,
                    new ProjectArtifactSet(projectId.ToString(), artifactId.ToString())
                );
            }

            var deletedArtifactIds = PruneArtifacts(
                db,
                model,
                mainArtifacts.ToImmutableDictionary(),
                wmaFilmArtifactIds.ToImmutableHashSet(),
                playlistArtifactIds.ToImmutableHashSet()
            );

            await db.SaveChangesAsync(ct);

            MigrateShardStreamTypes(db);

            await db.SaveChangesAsync(ct);

            logger.LogInformation("Completed migration to the universal shard and artifact abstraction.");
            logger.LogInformation(
                """
                Stats:
                    - {ProjectCount} old projects were wrapped into artifacts,
                    - {WmaFilmCount} ancient WMA projects were wrapped into artifacts,
                    - {PlaylistOrphanCount} orphaned films that were only in playlists were wrapped into artifacts,
                    - {SubtitleLinkCount} subtitle shards were linked to their video shards,
                    - {DeletedArtifactCount} artifacts were deleted.
                """,
                mainArtifacts.Count,
                wmaFilmArtifactIds.Count,
                playlistArtifactIds.Count,
                subtitleLinkCount,
                deletedArtifactIds.Count
            );
        }

        private (Hrib mainArtifactId, ImmutableHashSet<Hrib> wmaFilmArtifacts) MigrateProject(
            IDocumentSession db,
            LegacyArtifactDataModel model,
            Hrib projectId
        )
        {
            var project = model.Projects.GetValueOrDefault(projectId);
            if (project is null)
            {
                throw new ArgumentException("No project with the provided ID exists.", nameof(projectId));
            }

            var ab = new ArtifactBuilder(kof);
            // NB: name=project.Name because we don't know if we're going to reuse an existing artifact at this point
            ab.Name = project.Name ?? Const.UnnamedProjectName;
            ab.SetProperty(LegacyBlueprintsCorrection.DescriptionProp, project.Description);
            ab.SetProperty(LegacyBlueprintsCorrection.GenreProp, project.Genre);
            ab.SetProperty(LegacyBlueprintsCorrection.AiUsageDeclarationProp, project.AiUsageDeclaration);
            ab.SetProperty(LegacyBlueprintsCorrection.HearAboutUsProp, project.HearAboutUs);
            ab.SetProperty(
                LegacyBlueprintsCorrection.IsPublishedForUnlimitedTimeProp,
                project.IsPublishedForUnlimitedTime
            );

            if (project.ReleasedOn is { } releasedOn && releasedOn != default)
            {
                ab.SetProperty(LegacyBlueprintsCorrection.ReleasedOnProp, releasedOn);
            }

            var blueprint = model.ProjectGroups.GetValueOrDefault(project.ProjectGroupId)?.BlueprintId is
                { } blueprintId
                ? model.Blueprints.GetValueOrDefault(blueprintId)
                : null;

            var projectShards = project.Artifacts
                .SelectMany(a => model.ArtifactShards.GetValueOrDefault(a.Id, [])
                    .Select(s => (artifact: a, shard: s))
                )
                .ToArray();

            var wmaFilms = ImmutableHashSet.CreateBuilder<Hrib>();
            var isWmaProject = blueprint?.Id == LegacyBlueprintsCorrection.WmaBlueprintId.ToString();
            if (isWmaProject)
            {
                // NB: get all video artifacts ever assigned to the project
                var nestedArtifactIds = model.ProjectArtifacts.GetValueOrDefault(project.Id, [])
                    .Select(a => a.Id)
                    .Concat(project.Artifacts.Select(a => a.Id))
                    .Distinct()
                    .ToImmutableArray();
                foreach (var nestedArtifactId in nestedArtifactIds)
                {
                    MigrateWmaFilm(db, model, nestedArtifactId);
                    wmaFilms.Add(nestedArtifactId);
                }

                ab.SetProperty(
                    LegacyBlueprintsCorrection.VideosProp,
                    nestedArtifactIds.Select(a => new ArtifactReference(a)).ToImmutableArray()
                );
            }
            else // NB: It is either a FFFIMU, PV110 or MATE project.
            {
                ab.Id = ChooseMainArtifact(project);
                ab.Name = project.Name ?? LocalizedString.Empty;

                if (ab.Id.IsValidNonEmpty)
                {
                    var wouldBeName = GetArtifactName(model, ab.Id);
                    // only prefer the artifact name in the rare case that the project is unnamed
                    if (LocalizedString.IsNullOrEmpty(ab.Name))
                    {
                        ab.Name = wouldBeName;
                    }
                    else if (ab.Name != wouldBeName)
                    {
                        logger.LogWarning(
                            """
                            An artifact changed name because it becomes a project artifact:
                            - would-be/artifact name: {WouldBeName}
                            - new/project name      : {ProjectName}
                            """,
                            wouldBeName.ToDebugString(),
                            ab.Name.ToDebugString()
                        );
                    }
                }

                // NB: Check for a, frankly, fucked-up situation that somehow happened at least once (viu2CGQFD-i),
                //     that forces me to create this frankenstein monster between the proper FFFIMU blueprint and
                //     the legacy WMA blueprint.
                var filmArtifacts = project.Artifacts
                    .Where(a => a.BlueprintSlot == LegacyBlueprintsCorrection.FilmBlueprintSlot)
                    .ToImmutableArray();
                if (filmArtifacts.Length > 1)
                {
                    foreach (var filmArtifact in filmArtifacts)
                    {
                        MigrateWmaFilm(db, model, filmArtifact.Id);
                        wmaFilms.Add(filmArtifact.Id);
                    }

                    ab.SetProperty(
                        LegacyBlueprintsCorrection.VideosProp,
                        filmArtifacts.Select(a => new ArtifactReference(a.Id)).ToImmutableArray()
                    );
                }
                else
                {
                    ab.SetShardRefArrayProperty(
                        LegacyBlueprintsCorrection.FilmProp,
                        projectShards
                            .Where(p => p.shard.Kind == ShardKind.Video
                                && p.artifact.BlueprintSlot is null or LegacyBlueprintsCorrection.FilmBlueprintSlot
                            )
                            .Select(p => p.shard),
                        blueprint
                    );
                }

                ab.SetShardRefArrayProperty(
                    LegacyBlueprintsCorrection.VideoAnnotationProp,
                    projectShards
                        .Where(p => p.shard.Kind == ShardKind.Video
                            && p.artifact.BlueprintSlot == LegacyBlueprintsCorrection.VideoAnnotationBlueprintSlot
                        )
                        .Select(p => p.shard),
                    blueprint
                );
                ab.SetShardRefArrayProperty(
                    LegacyBlueprintsCorrection.CoverPhotosProp,
                    projectShards
                        .Where(p => p.shard.Kind == ShardKind.Image
                            && p.artifact.BlueprintSlot is null or LegacyBlueprintsCorrection
                                .CoverPhotoBlueprintSlot
                        )
                        .Select(p => p.shard),
                    blueprint
                );
                ab.SetShardRefArrayProperty(
                    LegacyBlueprintsCorrection.BtsPhotosProp,
                    projectShards
                        .Where(p => p.shard.Kind == ShardKind.Image
                            && p.artifact.BlueprintSlot == LegacyBlueprintsCorrection.BtsPhotoBlueprintSlot
                        )
                        .Select(p => p.shard),
                    blueprint
                );
                ab.SetShardRefArrayProperty(
                    LegacyBlueprintsCorrection.BlendProp,
                    projectShards
                        .Where(p => p.shard.Kind == ShardKind.Blend)
                        .Select(p => p.shard),
                    blueprint
                );
                ab.SetShardRefArrayProperty(
                    LegacyBlueprintsCorrection.RenderedImagesProp,
                    projectShards
                        .Where(p => p.shard.Kind == ShardKind.Image
                            && p.artifact.BlueprintSlot == LegacyBlueprintsCorrection.RenderedImageBlueprintSlot
                        )
                        .Select(p => p.shard),
                    blueprint
                );
                ab.SetShardRefArrayProperty(
                    LegacyBlueprintsCorrection.RenderedAnimationsProp,
                    projectShards
                        .Where(p => p.shard.Kind == ShardKind.Video
                            && p.artifact.BlueprintSlot == LegacyBlueprintsCorrection.RenderedAnimationBlueprintSlot
                        )
                        .Select(p => p.shard),
                    blueprint
                );
                ab.SetShardRefArrayProperty(
                    LegacyBlueprintsCorrection.TexturesProp,
                    projectShards
                        .Where(p => p.shard.Kind == ShardKind.Image
                            && p.artifact.BlueprintSlot == LegacyBlueprintsCorrection.TextureBlueprintSlot
                        )
                        .Select(p => p.shard),
                    blueprint
                );
                ab.SetShardRefArrayProperty(
                    LegacyBlueprintsCorrection.LicensesProp,
                    projectShards
                        .Where(p => p.shard.Kind == ShardKind.Blob)
                        .Select(p => p.shard),
                    blueprint
                );
            }

            ab.SetAuthorRefArrayProperty(
                LegacyBlueprintsCorrection.CrewProp,
                project.Authors.Where(a => a.Kind == ProjectAuthorKind.Crew)
            );
            ab.SetAuthorRefArrayProperty(
                LegacyBlueprintsCorrection.CastProp,
                project.Authors.Where(a => a.Kind == ProjectAuthorKind.Cast)
            );

            // NB: this happens in cases where the project had more than one film or no artifact at all
            if (ab.Id == Hrib.Empty)
            {
                ab.Id = LegacyArtifactDataModel.CreateLegacyId("main-project-artifact", project.Id);
                db.Events.KafeStartStream<ArtifactInfo>(
                    ab.Id,
                    ab.ToArtifactCreated(CreationMethod.Correction)
                );

                if (ab.PropertiesBuilder.Count > 0)
                {
                    db.Events.KafeAppend(
                        ab.Id,
                        ab.ToArtifactPropertiesSet(shouldIncludeName: false)
                    );
                }
            }
            else if (ab.PropertiesBuilder.Count > 0)
            {
                db.Events.KafeAppend(
                    ab.Id,
                    ab.ToArtifactPropertiesSet(shouldIncludeName: true)
                );
            }

            return (ab.Id, wmaFilms.ToImmutable());
        }

        private void MigrateWmaFilm(
            IDocumentSession db,
            LegacyArtifactDataModel model,
            Hrib filmId
        )
        {
            var artifact = model.Artifacts[filmId];
            var shards = model.ArtifactShards[artifact.Id];
            var videoShards = shards.OfType<LegacyVideoShardInfo>().ToImmutableArray();
            if (videoShards.Length > 1)
            {
                throw new InvalidOperationException(
                    "Cannot create a WMA film from an artifact with multiple video shards."
                );
            }

            var ab = new ArtifactBuilder(kof);
            ab.Id = filmId;
            var artifactName = GetArtifactName(model, filmId);
            if (artifact.Name != artifactName)
            {
                ab.Name = artifactName;
            }

            if (videoShards.Length > 0)
            {
                ab.SetProperty(LegacyBlueprintsCorrection.FilmProp, new ShardReference(videoShards[0].Id));
            }

            var otherShards = shards
                .Where(s => s is not LegacyVideoShardInfo && s is not LegacySubtitlesShardInfo)
                .ToImmutableArray();
            if (otherShards.Length > 0)
            {
                throw new InvalidOperationException(
                    $"Cannot migrate the '{filmId}' WMA film to the new artifact abstraction because it contains "
                    + $"{otherShards.Length} shards that are neither videos nor subtitles: "
                    + $"{string.Join(", ", otherShards)}."
                );
            }

            db.Events.KafeAppend(filmId, ab.ToArtifactPropertiesSet(shouldIncludeName: artifact.Name != artifactName));
        }

        private int LinkSubtitles(IDocumentOperations db, LegacyArtifactDataModel model, Hrib artifactId)
        {
            var artifact = model.Artifacts[artifactId];
            var shards = model.ArtifactShards[artifact.Id];
            var videoShards = shards.OfType<LegacyVideoShardInfo>().ToImmutableArray();
            if (videoShards.Length == 0)
            {
                return 0;
            }

            var subtitleShards = shards.OfType<LegacySubtitlesShardInfo>().ToImmutableArray();
            // NB: It doesn't make much sense to assign all subtitles to all videos but in practice there' always just
            //     one video shard and one subtitle shard... except for two exceptions that I have no idea why exist.
            foreach (var videoShard in videoShards)
            {
                foreach (var subtitleShard in subtitleShards)
                {
                    db.Events.Append(
                        videoShard.Id,
                        new ShardLinkAdded(
                            SourceShardId: videoShard.Id,
                            DestinationShardId: subtitleShard.Id,
                            LinkPayload: kof.Wrap(new SubtitlesShardLink())
                        )
                    );
                }
            }


            return videoShards.Length * subtitleShards.Length;
        }

        private static HashSet<Hrib> PruneArtifacts(
            IDocumentSession db,
            LegacyArtifactDataModel model,
            ImmutableDictionary<Hrib, Hrib> mainArtifacts,
            ImmutableHashSet<Hrib> wmaFilmIds,
            ImmutableHashSet<Hrib> playlistArtifactIds
        )
        {
            var deletedArtifactIds = new HashSet<Hrib>();
            foreach (var (projectId, artifacts) in model.ProjectArtifacts)
            {
                foreach (var artifact in artifacts)
                {
                    if (artifact.Id == mainArtifacts.GetValueOrDefault(projectId)
                        || mainArtifacts.ContainsValue(artifact.Id)
                        || wmaFilmIds.Contains(artifact.Id)
                        || playlistArtifactIds.Contains(artifact.Id)
                        || deletedArtifactIds.Contains(artifact.Id)
                    )
                    {
                        continue;
                    }

                    var legacyArtifact = model.Artifacts[artifact.Id];

                    // NB: yes, we possibly rename the artifact before deleting it, so that we know what it was
                    var artifactName = GetArtifactName(model, artifact.Id);
                    if (artifactName != legacyArtifact.Name)
                    {
                        db.Events.KafeAppend(
                            artifact.Id,
                            new ArtifactInfoChanged(
                                artifact.Id,
                                artifactName,
                                null
                            )
                        );
                    }

                    db.Events.KafeAppend(
                        artifact.Id,
                        new ArtifactDeleted(
                            artifact.Id,
                            nameof(ProjectArtifactCorrection),
                            mainArtifacts.GetValueOrDefault(projectId)?.ToString()
                        )
                    );

                    deletedArtifactIds.Add(artifact.Id);
                }
            }

            return deletedArtifactIds;
        }

        private void MigrateShardStreamTypes(IDocumentSession db)
        {
            // Legacy shard streams must point to the universal aggregate so entity loading can resolve them.
            db.QueueSqlCommand(
                $"""
                 UPDATE {db.DocumentStore.Options.Events.DatabaseSchemaName}.mt_streams
                 SET type = ?
                 WHERE type IN (
                     'video_shard_info',
                     'image_shard_info',
                     'subtitles_shard_info',
                     'blend_shard_info',
                     'blob_shard_info'
                 )
                 """,
                ((EventGraph)db.DocumentStore.Options.Events).AggregateAliasFor(typeof(ShardInfo))
            );
        }

        private static Hrib ChooseMainArtifact(LegacyProjectInfo project)
        {
            var filmArtifacts = project.Artifacts
                .Where(a => a.BlueprintSlot == LegacyBlueprintsCorrection.FilmBlueprintSlot)
                .ToImmutableArray();
            if (filmArtifacts.Length == 1)
            {
                return filmArtifacts[0].Id;
            }

            var blendArtifacts = project.Artifacts
                .Where(a => a.BlueprintSlot == LegacyBlueprintsCorrection.BlendBlueprintSlot)
                .ToImmutableArray();
            if (blendArtifacts.Length == 1)
            {
                return blendArtifacts[0].Id;
            }

            if (project.Artifacts.Length == 1)
            {
                return project.Artifacts.Single().Id;
            }

            return Hrib.Empty;
        }

        // NB: artifact names up until this point were a crazy mess, this method has the unfortunate responsibility to
        //     untangle that mess as best as possible and give artifacts representable names
        private static LocalizedString GetArtifactName(
            LegacyArtifactDataModel model,
            Hrib artifactId
        )
        {
            var legacyArtifact = model.Artifacts[artifactId];

            var references = model.ProjectArtifacts
                .SelectMany(p =>
                    p.Value.Where(a => a.Id == artifactId).Select(a => (projectId: (Hrib)p.Key, artifact: a))
                )
                .ToImmutableArray();

            var name = legacyArtifact.Name;
            (name, var organicSlot) = ParseOrganicName(name);

            if (!LocalizedString.IsNullOrEmpty(name))
            {
                var wmaIdMatch = WmaIdRegex.Match(name.Invariant);

                if (wmaIdMatch.Success && long.TryParse(wmaIdMatch.Groups["id"].Value, out var wmaId)
                    && model.Migrations.Any(m => m.Value.OriginalStorageName == WmaMigrationInfoCorrection.Wma
                        && m.Value.OriginalId is long originalId
                        && originalId == wmaId
                    )
                )
                {
                    // This name should be only temporary. If there is a referencing project it will be overwritten.
                    name = LocalizedString.Concat(LocalizedString.CreateInvariant("WMA Film #"), name);
                }
                else if (!OrganicNamingMap.ContainsKey(name.Invariant))
                {
                    // The name seems to be something specific that we likely want to preserve or change manually.
                    return name;
                }
            }
            else
            {
                // Just the artifact HRIB. This is the last resort when we can't deduce a more reasonable name.
                name = LocalizedString.CreateInvariant(legacyArtifact.Id);
            }

            if (references.Length == 0)
            {
                return name;
            }

            if (references.Length > 1)
            {
                throw new InvalidOperationException(
                    $"Artifact '{artifactId}' is referenced more than once. "
                    + $"That should never happen in the legacy DB."
                );
            }

            var shards = model.ArtifactShards[references[0].artifact.Id];
            var shardKinds = shards.Select(s => s.Kind).ToImmutableHashSet();

            var blueprintSlot = references[0].artifact.BlueprintSlot;
            if (blueprintSlot is null)
            {
                if (organicSlot != null)
                {
                    blueprintSlot = organicSlot;
                }
                else if (shardKinds.Contains(ShardKind.Video))
                {
                    blueprintSlot = LegacyBlueprintsCorrection.FilmBlueprintSlot;
                }
                else if (shardKinds.Contains(ShardKind.Image))
                {
                    blueprintSlot = LegacyBlueprintsCorrection.CoverPhotoBlueprintSlot;
                }
                else if (shardKinds.Contains(ShardKind.Blob))
                {
                    blueprintSlot = LegacyBlueprintsCorrection.LicenseFileBlueprintSlot;
                }
            }

            var blueprintPropertyName = blueprintSlot is not null
                ? LegacyArtifactDataModel.BlueprintSlotProperties.GetValueOrDefault(blueprintSlot)
                : null;

            if (blueprintPropertyName is null)
            {
                // NB: this is a very unlikely case wherein the name becomes something not very semantic
                return name;
            }

            var referencingProject = model.Projects[references[0].projectId];

            name = LocalizedString.Coalesce(referencingProject.Name, name);

            var projectGroup = model.ProjectGroups[referencingProject.ProjectGroupId];
            var blueprint = projectGroup.BlueprintId is null ? null : model.Blueprints[projectGroup.BlueprintId];
            if (blueprint is not null && blueprint.Id == LegacyBlueprintsCorrection.WmaBlueprintId)
            {
                var order = referencingProject.Artifacts
                    .GetFirstIndex(a => a.Id == artifactId) + 1;
                name = LocalizedString.Concat(name, LocalizedString.CreateInvariant($" {order}"));
            }

            // NB: films are the bulk of archived artifacts right now, thus we omit "(Film)" since it's implicit
            var localizedPropertyName = model.GetLocalizedBlueprintPropertyName(artifactId, blueprintPropertyName);
            if (blueprintSlot != LegacyBlueprintsCorrection.FilmBlueprintSlot)
            {
                name = LocalizedString.Concat(
                    name,
                    LocalizedString.CreateInvariant(" ("),
                    localizedPropertyName,
                    LocalizedString.CreateInvariant(")")
                );
            }

            return name;
        }

        private static (LocalizedString name, string? slot) ParseOrganicName(LocalizedString name)
        {
            var builder = ImmutableDictionary.CreateBuilder<string, string>();
            string? properSlot = null;
            foreach (var pair in name)
            {
                string? currentProperSlot = null;

                var match = LegacyArtifactRegex.Match(pair.Value);
                if (!match.Success)
                {
                    if (OrganicNamingMap.TryGetValue(pair.Value, out currentProperSlot))
                    {
                        properSlot = currentProperSlot;
                        continue;
                    }

                    builder[pair.Key] = pair.Value;
                    continue;
                }

                var title = match.Groups["title"].Value.Trim();

                if (title == "undefined")
                {
                    // NB: there was a bug in the UI at some point that sent us JS undefineds (ノಠ益ಠ)ノ彡┻━┻
                    continue;
                }

                var organicSlot = match.Groups["slot"].Value.Trim();

                if (OrganicNamingMap.TryGetValue(organicSlot, out currentProperSlot))
                {
                    properSlot = currentProperSlot;
                    builder[pair.Key] = title;
                }
                else if (organicSlot == "undefined")
                {
                    // we may not have gotten a "proper" slot but at least the title is not "undefined"
                    builder[pair.Key] = title;
                }
                else
                {
                    // it is probably just a name that actually has something in parentheses at the end
                    builder[pair.Key] = pair.Value;
                }
            }

            return (builder.Count > 0 ? builder.ToImmutable() : LocalizedString.Empty, properSlot);
        }

        [GeneratedRegex(@"^(?<title>.+) ?\((?<slot>.+)\)$")]
        private static partial Regex GetLegacyArtifactRegex();

        [GeneratedRegex(@"^#?(?<id>\d+)$")]
        private static partial Regex GetWmaIdRegex();
    }
}
