using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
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
    public sealed class ProjectArtifactCorrection(
        KafeObjectFactory kof,
        ILogger<ProjectArtifactCorrection> logger
    ) : IEventCorrection
    {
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

            // handle orphaned artifacts that are not part of any project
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
                    - {PlaylistOrphanCount} orphaned films found only playlists were wrapped into artifacts,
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
                ab.Id = ChooseMainArtifact(model, project);
                if (ab.Id.IsValidNonEmpty)
                {
                    ab.Name = GetArtifactName(model, ab.Id);
                }

                ab.SetShardRefArrayProperty(
                    LegacyBlueprintsCorrection.FilmProp,
                    projectShards
                        .Where(p => p.shard.Kind == ShardKind.Video
                            && p.artifact.BlueprintSlot is null or LegacyBlueprintsCorrection.FilmBlueprintSlot
                        )
                        .Select(p => p.shard),
                    blueprint
                );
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

            // NB: this happens in cases where the project had no artifact at all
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
            } else if (ab.PropertiesBuilder.Count > 0)
            {
                db.Events.KafeAppend(
                    ab.Id,
                    ab.ToArtifactPropertiesSet(shouldIncludeName: true)
                );
            }

            RenameAllShards(db, model, ab);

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

            foreach (var shard in model.ArtifactShards[artifact.Id])
            {
                RenameShard(db, shard, artifactName);
            }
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

                    foreach (var shard in model.ArtifactShards[artifact.Id])
                    {
                        RenameShard(db, shard, artifactName);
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

        private static Hrib ChooseMainArtifact(
            LegacyArtifactDataModel model,
            LegacyProjectInfo project
        )
        {
            var filmArtifact = project.Artifacts
                .FirstOrDefault(a => a.BlueprintSlot == LegacyBlueprintsCorrection.FilmBlueprintSlot);
            if (filmArtifact is not null)
            {
                return filmArtifact.Id;
            }

            var blendArtifact = project.Artifacts
                .FirstOrDefault(a => a.BlueprintSlot == LegacyBlueprintsCorrection.BlendBlueprintSlot);
            if (blendArtifact is not null)
            {
                return blendArtifact.Id;
            }

            var firstVideoArtifact = project.Artifacts
                .FirstOrDefault(a => a.BlueprintSlot is null
                    && model.ArtifactShards.GetValueOrDefault(a.Id, []).Any(s => s.Kind == ShardKind.Video)
                );
            if (firstVideoArtifact is not null)
            {
                return firstVideoArtifact.Id;
            }

            var anyArtifact = project.Artifacts.FirstOrDefault();
            if (anyArtifact is not null)
            {
                return anyArtifact.Id;
            }

            return Hrib.Empty;
        }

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

            var name = LocalizedString.IsNullOrEmpty(legacyArtifact.Name)
                ? LocalizedString.CreateInvariant(artifactId.ToString())
                : legacyArtifact.Name;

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

            var legacyBlueprintSlot = references[0].artifact.BlueprintSlot;
            var blueprintSlot = legacyBlueprintSlot;
            if (blueprintSlot is null)
            {
                if (shardKinds.Contains(ShardKind.Video))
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
                return name;
            }

            var referencingProject = model.Projects[references[0].projectId];
            var projectGroup = model.ProjectGroups[referencingProject.ProjectGroupId];
            var blueprint = projectGroup.BlueprintId is null ? null : model.Blueprints[projectGroup.BlueprintId];

            var localizedPropertyName = blueprint?.Properties
                .GetValueOrDefault(blueprintPropertyName).Name;
            localizedPropertyName = !LocalizedString.IsNullOrEmpty(localizedPropertyName)
                ? localizedPropertyName
                : LocalizedString.CreateInvariant(blueprintPropertyName);

            name = LocalizedString.Coalesce(referencingProject.Name, Const.UnnamedProjectName);

            // NB: only the project's main film - the artifact explicitly slotted as film - keeps the bare project
            //     name. Artifacts whose slot we inferred from their shards (extra WMA films, unslotted uploads)
            //     keep the "(slot)" suffix so they don't all collapse onto the project name.
            if (legacyBlueprintSlot != LegacyBlueprintsCorrection.FilmBlueprintSlot)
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

        private static void RenameShard(
            IDocumentSession db,
            LegacyShardInfoBase shard,
            LocalizedString artifactName,
            int? index = null
        )
        {
            if (shard.OriginalFileName is not null
                && shard.OriginalFileName != $"{shard.Id}{shard.FileExtension}")
            {
                return;
            }

            var fileName = !LocalizedString.IsNullOrEmpty(artifactName)
                ? artifactName.Invariant
                : shard.Id;

            fileName = SanitizeShardFileName(fileName);
            if (index is not null)
            {
                fileName += $"_{index}";
            }

            fileName += shard.FileExtension ?? Const.FallbackFileExtension;

            db.Events.KafeAppend(
                shard.Id,
                new ShardInfoChanged(
                    shard.Id,
                    fileName,
                    FileLength: null,
                    MimeType: null
                )
            );
        }

        private static void RenameAllShards(IDocumentSession db, LegacyArtifactDataModel model, ArtifactBuilder ab)
        {
            var shardProperties = ab.PropertiesBuilder
                .Where(p => p.Value.Type with { IsArray = false } == CommonMod.Types.Scalar.ShardRef);
            foreach (var shardProp in shardProperties)
            {
                if (!shardProp.Value.Type.IsArray)
                {
                    var shard = model.Shards[((ShardReference)shardProp.Value.Value).ShardId];
                    RenameShard(db, shard, ab.Name);
                    continue;
                }

                var shardRefs = (ImmutableArray<ShardReference>)shardProp.Value.Value;
                for (int i = 0; i < shardRefs.Length; ++i)
                {
                    var shard = model.Shards[shardRefs[i].ShardId];
                    RenameShard(db, shard, ab.Name, i + 1);
                }
            }
        }

        private static string SanitizeShardFileName(string name)
        {
            var normalized = name.Normalize(NormalizationForm.FormD);
            var result = new StringBuilder(normalized.Length);
            var hasPendingSpace = false;
            foreach (var c in normalized)
            {
                if (char.IsWhiteSpace(c))
                {
                    hasPendingSpace = result.Length > 0;
                    continue;
                }

                if (char.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
                {
                    continue;
                }

                if (!char.IsLetterOrDigit(c))
                {
                    continue;
                }

                if (hasPendingSpace)
                {
                    result.Append('_');
                    hasPendingSpace = false;
                }

                result.Append(c);
            }

            return result.ToString().Normalize(NormalizationForm.FormC);
        }
    }
}
