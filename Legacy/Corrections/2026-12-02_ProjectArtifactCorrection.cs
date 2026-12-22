#pragma warning disable 0618

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using JasperFx.Events;
using Kafe.Data;
using Kafe.Data.Aggregates;
using Kafe.Data.Events;
using Kafe.Legacy.Aggregates;
using Kafe.Legacy.Events;
using Kafe.Legacy.Upcasts;
using Kafe.Media;
using Kafe.Requirements;
using Marten;
using Marten.Events;
using Marten.Events.Aggregation;
using Microsoft.Extensions.Logging;

namespace Kafe.Legacy.Corrections
{
    [AutoCorrection("2026-12-02")]
    public sealed class ProjectArtifactCorrection(
        KafeObjectFactory objectFactory,
        ILogger<ProjectArtifactCorrection> logger
    ) : IEventCorrection
    {
        private static readonly ImmutableDictionary<string, string> BlueprintSlotProperties =
            new Dictionary<string, string>
            {
                [LegacyBlueprintsCorrection.FilmBlueprintSlot] = LegacyBlueprintsCorrection.FilmProp,
                [LegacyBlueprintsCorrection.VideoAnnotationBlueprintSlot] = LegacyBlueprintsCorrection.VideoAnnotationProp,
                [LegacyBlueprintsCorrection.CoverPhotoBlueprintSlot] = LegacyBlueprintsCorrection.CoverPhotosProp,
                [LegacyBlueprintsCorrection.BtsPhotoBlueprintSlot] = LegacyBlueprintsCorrection.BtsPhotosProp,
                [LegacyBlueprintsCorrection.LicenseFileBlueprintSlot] = LegacyBlueprintsCorrection.LicensesProp,
                [LegacyBlueprintsCorrection.BlendBlueprintSlot] = LegacyBlueprintsCorrection.BlendProp,
                [LegacyBlueprintsCorrection.TextureBlueprintSlot] = LegacyBlueprintsCorrection.TexturesProp,
                [LegacyBlueprintsCorrection.RenderedImageBlueprintSlot] = LegacyBlueprintsCorrection.RenderedImagesProp,
                [LegacyBlueprintsCorrection.RenderedAnimationBlueprintSlot] = LegacyBlueprintsCorrection.RenderedAnimationsProp
            }.ToImmutableDictionary();

        public async Task Apply(IDocumentSession db, CancellationToken ct = default)
        {
            logger.LogInformation("Aggregating legacy shards.");
            var projects = await AggregateAll<LegacyProjectInfo, LegacyProjectCreated>(db, ct);
            if (projects.Count == 0)
            {
                logger.LogInformation(
                    "No projects were found. Nothing can be migrated to the universal shard and artifact abstraction."
                );
                return;
            }

            var artifacts = await AggregateAll<LegacyArtifactInfo, ArtifactCreated>(db, ct);
            var artifactAddedEvents = await db.Events.QueryAllRawEvents()
                .Where(x => x.EventTypesAre(typeof(ProjectArtifactAdded)))
                .ToListAsync(ct);
            var artifactIdsByProjectId = artifactAddedEvents
                .GroupBy(
                    e => e.StreamKey ?? throw new InvalidOperationException(
                        "An event without a StreamKey was encountered. This should never happen in KAFE."
                    ),
                    e => ((ProjectArtifactAdded)e.Data).ArtifactId
                )
                .ToImmutableDictionary(g => g.Key, g => g.ToImmutableHashSet());
            var artifactAssignmentsByProjectId = artifactAddedEvents
                .GroupBy(e => e.StreamKey ?? throw new InvalidOperationException(
                    "An event without a StreamKey was encountered. This should never happen in KAFE."
                ))
                .ToImmutableDictionary(
                    g => g.Key,
                    g => (IReadOnlyList<LegacyProjectInfo.ProjectArtifactInfo>)g
                        .GroupBy(e => ((ProjectArtifactAdded)e.Data).ArtifactId)
                        .Select(a => a.OrderByDescending(e => e.Sequence).First())
                        .Select(e => new LegacyProjectInfo.ProjectArtifactInfo
                        {
                            Id = ((ProjectArtifactAdded)e.Data).ArtifactId,
                            BlueprintSlot = ((ProjectArtifactAdded)e.Data).BlueprintSlot
                        })
                        .ToArray()
                );
            var playlistArtifactIds = (await db.Query<PlaylistInfo>().ToListAsync(ct))
                .SelectMany(p => p.EntryIds)
                .Select(e => e.ArtifactId.ToString())
                .ToImmutableHashSet();
            var shards = await AggregateAllShards(db, ct);
            var shardsByArtifactId = shards.Values
                .GroupBy(s => s.ArtifactId)
                .ToImmutableDictionary(g => g.Key, g => (IReadOnlyList<LegacyShardInfoBase>)g.ToArray());
            var projectArtifactAssignments = new List<(LegacyProjectInfo Project, Hrib ArtifactId)>();
            var artifactNames = artifacts.ToDictionary(a => a.Key.ToString(), a => a.Value.Name);
            var arrayShardIndices = new Dictionary<string, int>();
            var projectGroups = (await db.Query<ProjectGroupInfo>().ToListAsync(ct))
                .ToImmutableDictionary(g => g.Id);
            var blueprints = (await db.Query<BlueprintInfo>().ToListAsync(ct))
                .ToImmutableDictionary(b => b.Id);
            var blueprintPropertyNames = new Dictionary<string, LocalizedString>();
            foreach (var propertyName in BlueprintSlotProperties.Values.Distinct())
            {
                var name = blueprints.Values
                    .OrderBy(b => b.Id, StringComparer.Ordinal)
                    .Select(b => b.Properties.GetValueOrDefault(propertyName).Name)
                    .FirstOrDefault(n => !LocalizedString.IsNullOrEmpty(n));
                if (name is not null)
                {
                    blueprintPropertyNames.Add(propertyName, name);
                }
            }

            var filmArtifactIds = new HashSet<string>();
            var linkedSubtitleCount = 0;
            var deletedArtifactsCount = 0;
            foreach (var project in projects.Values)
            {
                var blueprint = projectGroups.GetValueOrDefault(project.ProjectGroupId)?.BlueprintId is string blueprintId
                    ? blueprints.GetValueOrDefault(blueprintId)
                    : null;
                var artifactId = GetMainArtifactId(project, shardsByArtifactId);
                var creationTimestamp = project.CreatedAt;
                var properties = new Dictionary<string, KafeObject>();
                var mainArtifactName = RenameProjectArtifacts(
                    db,
                    project,
                    artifactId,
                    artifactNames,
                    artifactAssignmentsByProjectId,
                    blueprintPropertyNames,
                    blueprint,
                    shardsByArtifactId
                );
                AddTextProperties(properties, project, mainArtifactName);

                var projectShards = project.Artifacts
                    .SelectMany(a => shardsByArtifactId.GetValueOrDefault(a.Id, [])
                        .Select(s => (artifact: a, shard: s)))
                    .ToArray();

                var isWma = blueprint?.Id == LegacyBlueprintsCorrection.WmaBlueprintId.ToString();
                if (isWma)
                {
                    AddWmaVideoReferences(
                        db,
                        properties,
                        project,
                        artifactId,
                        artifacts,
                        artifactIdsByProjectId,
                        shardsByArtifactId,
                        filmArtifactIds
                    );
                }
                else
                {
                    AddShardReferences(properties, projectShards, blueprint);
                }
                linkedSubtitleCount += MigrateSubtitleLinks(db, projectShards);
                CollectArrayShardIndices(properties, arrayShardIndices);

                AddAuthorReferences(properties, project.Authors, blueprint);

                if (artifactId.IsEmpty)
                {
                    // NB: there is no main artifact to re-use, so we create a new one.
                    artifactId = CreateLegacyId("main-project-artifact", project.Id);
                    db.Events.KafeStartStream<ArtifactInfo>(
                        artifactId,
                        new ArtifactCreated(
                            artifactId.ToString(),
                            CreationMethod.Correction,
                            project.Name ?? Const.UnnamedProjectName,
                            creationTimestamp
                        )
                    );
                }

                projectArtifactAssignments.Add((project, artifactId));

                if (properties.Count > 0)
                {
                    var propertySetters = properties.ToImmutableDictionary(
                        p => p.Key,
                        p => new ArtifactPropertySetter(p.Value, ExistingValueHandling.OverwriteExisting)
                    );
                    db.Events.KafeAppend(artifactId, new ArtifactPropertiesSet(
                        artifactId.ToString(),
                        propertySetters
                    ));
                }

            }

            AddPlaylistFilmReferences(
                db,
                playlistArtifactIds.Except(filmArtifactIds),
                shardsByArtifactId
            );
            RenameShardsFromArtifacts(db, shards.Values, artifactNames, arrayShardIndices);

            // New main artifacts must exist before permission processing sees their project assignments.
            await db.SaveChangesAsync(ct);

            var mainArtifactIds = projectArtifactAssignments
                .Select(a => a.ArtifactId.ToString())
                .ToImmutableHashSet();
            var keepArtifactIds = await GetReachableArtifactIds(
                db,
                mainArtifactIds.Concat(playlistArtifactIds),
                ct
            );
            var deletedArtifactIds = new HashSet<string>();
            foreach (var (project, artifactId) in projectArtifactAssignments)
            {
                db.Events.KafeAppend(
                    project.Id,
                    new ProjectArtifactSet(project.Id, artifactId.ToString())
                );

                // Delete every artifact ever attached to the project, except main and playlist-linked artifacts.
                var artifactIdsToDelete = artifactIdsByProjectId.GetValueOrDefault(project.Id, [])
                    .Concat(project.Artifacts.Select(a => a.Id))
                    .Distinct()
                    .Where(id => !keepArtifactIds.Contains(id));
                foreach (var deletedArtifactId in artifactIdsToDelete)
                {
                    if (!deletedArtifactIds.Add(deletedArtifactId))
                    {
                        continue;
                    }

                    deletedArtifactsCount++;
                    db.Events.KafeAppend(
                        deletedArtifactId,
                        new ArtifactDeleted(nameof(ProjectArtifactCorrection), artifactId.ToString())
                    );
                }
            }

            // Artifacts that are unreachable from a project or playlist have no meaningful successor.
            foreach (var artifactId in artifacts.Keys.Select(id => id.ToString()))
            {
                if (keepArtifactIds.Contains(artifactId) || !deletedArtifactIds.Add(artifactId))
                {
                    continue;
                }

                deletedArtifactsCount++;
                db.Events.KafeAppend(
                    artifactId,
                    new ArtifactDeleted(nameof(ProjectArtifactCorrection), SuccessorArtifactId: null)
                );
            }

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

            logger.LogInformation("Completed migration to the universal shard and artifact abstraction.");
            logger.LogInformation(
                """
                Stats:
                    - {ProjectCount} old projects were wrapped into artifacts,
                    - {SubtitleLinkCount} subtitle shards were linked to their video shards,
                    - {DeletedArtifactCount} artifacts were deleted.
                """,
                projects.Count,
                linkedSubtitleCount,
                deletedArtifactsCount
            );

            await db.SaveChangesAsync(ct);
        }

        private static Hrib GetMainArtifactId(
            LegacyProjectInfo project,
            IReadOnlyDictionary<string, IReadOnlyList<LegacyShardInfoBase>> shardsByArtifactId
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
                    && shardsByArtifactId.GetValueOrDefault(a.Id, []).Any(s => s.Kind == ShardKind.Video)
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

        private void AddTextProperties(
            IDictionary<string, KafeObject> properties,
            LegacyProjectInfo project,
            LocalizedString artifactName
        )
        {
            void AddProperty(string key, object? value)
            {
                if (value is null)
                {
                    return;
                }

                properties[key] = objectFactory.Wrap(value);
            }

            AddProperty(LegacyBlueprintsCorrection.NameProp, artifactName);
            AddProperty(LegacyBlueprintsCorrection.DescriptionProp, project.Description);
            AddProperty(LegacyBlueprintsCorrection.GenreProp, project.Genre);
            AddProperty(LegacyBlueprintsCorrection.AiUsageDeclarationProp, project.AiUsageDeclaration);
            AddProperty(LegacyBlueprintsCorrection.HearAboutUsProp, project.HearAboutUs);
            AddProperty(LegacyBlueprintsCorrection.IsPublishedForUnlimitedTimeProp, project.IsPublishedForUnlimitedTime);

            if (project.ReleasedOn is { } releasedOn && releasedOn != default)
            {
                AddProperty(LegacyBlueprintsCorrection.ReleasedOnProp, releasedOn);
            }
        }

        private void AddWmaVideoReferences(
            IDocumentSession db,
            IDictionary<string, KafeObject> properties,
            LegacyProjectInfo project,
            Hrib mainArtifactId,
            IReadOnlyDictionary<Hrib, LegacyArtifactInfo> artifacts,
            IReadOnlyDictionary<string, ImmutableHashSet<string>> artifactIdsByProjectId,
            IReadOnlyDictionary<string, IReadOnlyList<LegacyShardInfoBase>> shardsByArtifactId,
            ISet<string> filmArtifactIds
        )
        {
            var videoArtifacts = artifactIdsByProjectId.GetValueOrDefault(project.Id, [])
                .Concat(project.Artifacts.Select(a => a.Id))
                .Distinct()
                .Select(id => (
                    Artifact: artifacts.GetValueOrDefault(id),
                    Shards: shardsByArtifactId.GetValueOrDefault(id, [])
                        .Where(s => s.Kind == ShardKind.Video)
                        .OrderBy(s => s.CreatedAt)
                        .ThenBy(s => s.Id, StringComparer.Ordinal)
                        .ToArray()
                ))
                .Where(x => x.Artifact is not null && x.Shards.Length > 0)
                .OrderBy(x => x.Artifact.AddedOn)
                .ThenBy(x => x.Artifact.Id, StringComparer.Ordinal)
                .ToArray();

            properties[LegacyBlueprintsCorrection.VideosProp] = new KafeObject(
                CommonMod.Types.Scalar.ArtifactRef with { IsArray = true },
                videoArtifacts
                    .Where(x => x.Artifact.Id != mainArtifactId.ToString())
                    .Select(x => new ArtifactReference(x.Artifact.Id))
                    .ToImmutableArray()
            );

            foreach (var (artifact, shards) in videoArtifacts)
            {
                filmArtifactIds.Add(artifact.Id);
                var shard = shards.Single();
                db.Events.KafeAppend(artifact.Id, new ArtifactPropertiesSet(
                    artifact.Id,
                    new Dictionary<string, ArtifactPropertySetter>
                    {
                        [LegacyBlueprintsCorrection.FilmProp] = new(
                            objectFactory.Wrap(new ShardReference(shard.Id)),
                            ExistingValueHandling.OverwriteExisting
                        )
                    }.ToImmutableDictionary()
                ));
            }
        }

        private void AddPlaylistFilmReferences(
            IDocumentSession db,
            IEnumerable<string> playlistArtifactIds,
            IReadOnlyDictionary<string, IReadOnlyList<LegacyShardInfoBase>> shardsByArtifactId
        )
        {
            foreach (var artifactId in playlistArtifactIds)
            {
                var shard = shardsByArtifactId.GetValueOrDefault(artifactId, [])
                    .Where(s => s.Kind == ShardKind.Video)
                    .SingleOrDefault();
                if (shard is null)
                {
                    continue;
                }

                db.Events.KafeAppend(artifactId, new ArtifactPropertiesSet(
                    artifactId,
                    new Dictionary<string, ArtifactPropertySetter>
                    {
                        [LegacyBlueprintsCorrection.FilmProp] = new(
                            objectFactory.Wrap(new ShardReference(shard.Id)),
                            ExistingValueHandling.OverwriteExisting
                        )
                    }.ToImmutableDictionary()
                ));
            }
        }

        private static async Task<ImmutableHashSet<string>> GetReachableArtifactIds(
            IDocumentSession db,
            IEnumerable<string> rootArtifactIds,
            CancellationToken ct
        )
        {
            var reached = new HashSet<string>(rootArtifactIds);
            var queue = new Queue<string>(reached);
            while (queue.TryDequeue(out var artifactId))
            {
                var artifact = await db.LoadAsync<ArtifactInfo>(artifactId, ct);
                if (artifact is null)
                {
                    continue;
                }

                var references = artifact.Properties.Values.SelectMany(property => property.Value switch
                {
                    ArtifactReference reference => [reference.ArtifactId.ToString()],
                    IEnumerable<ArtifactReference> references => references.Select(r => r.ArtifactId.ToString()),
                    _ => []
                });
                foreach (var reference in references)
                {
                    if (reached.Add(reference))
                    {
                        queue.Enqueue(reference);
                    }
                }
            }

            return reached.ToImmutableHashSet();
        }

        private static void AddAuthorReferences(
            IDictionary<string, KafeObject> properties,
            ImmutableArray<LegacyProjectInfo.ProjectAuthorInfo> authors,
            BlueprintInfo? blueprint
        )
        {
            AddAuthorGroup(authors, ProjectAuthorKind.Cast);
            AddAuthorGroup(authors, ProjectAuthorKind.Crew);

            void AddAuthorGroup(IEnumerable<LegacyProjectInfo.ProjectAuthorInfo> references, ProjectAuthorKind kind)
            {
                var propertyName = kind == ProjectAuthorKind.Cast
                    ? LegacyBlueprintsCorrection.CastProp
                    : LegacyBlueprintsCorrection.CrewProp;
                var objects = references
                    .Where(a => a.Kind == kind)
                    .Select(a => new AuthorReference(a.Id, name: null, a.Roles))
                    .ToImmutableArray();
                if (objects.Length > 0 || DeclaresRequiredArray(blueprint, propertyName))
                {
                    properties[propertyName] = new KafeObject(
                        CommonMod.Types.Scalar.AuthorRef with { IsArray = true },
                        objects
                    );
                }
            }
        }

        private static void AddShardReferences(
            IDictionary<string, KafeObject> properties,
            IEnumerable<(LegacyProjectInfo.ProjectArtifactInfo artifact, LegacyShardInfoBase shard)> projectShards,
            BlueprintInfo? blueprint
        )
        {
            void AddReferences(
                string propertyName,
                IEnumerable<(LegacyProjectInfo.ProjectArtifactInfo artifact, LegacyShardInfoBase shard)> references
            )
            {
                var orderedReferences = references
                    .Select(p => p.shard)
                    .DistinctBy(s => s.Id)
                    .OrderBy(s => s.CreatedAt)
                    .ThenBy(s => s.Id, StringComparer.Ordinal)
                    .Select(s => new ShardReference(s.Id))
                    .ToImmutableArray();
                if (orderedReferences.Length == 0)
                {
                    if (DeclaresRequiredArray(blueprint, propertyName))
                    {
                        properties[propertyName] = new KafeObject(
                            CommonMod.Types.Scalar.ShardRef with { IsArray = true },
                            ImmutableArray<ShardReference>.Empty
                        );
                    }
                    return;
                }

                var declaresSingleReference = blueprint?.Properties.TryGetValue(propertyName, out var property) == true
                    && property.Requirements.Any(r => r.Value is TypeRequirement requirement
                        && requirement.Include.Contains(CommonMod.Types.Scalar.ShardRef));
                if (declaresSingleReference && orderedReferences.Length == 1)
                {
                    properties[propertyName] = new KafeObject(
                        CommonMod.Types.Scalar.ShardRef,
                        orderedReferences[0]
                    );
                    return;
                }

                // Keep arrays when required by the blueprint, when no type is declared, or when unexpected multiple
                // references need to remain visible to validation as a type mismatch.
                properties[propertyName] = new KafeObject(
                    CommonMod.Types.Scalar.ShardRef with { IsArray = true },
                    orderedReferences
                );
            }

            AddReferences(
                LegacyBlueprintsCorrection.FilmProp,
                projectShards.Where(p => p.shard.Kind == ShardKind.Video
                    && (p.artifact.BlueprintSlot is null || p.artifact.BlueprintSlot == LegacyBlueprintsCorrection.FilmBlueprintSlot))
            );
            AddReferences(
                LegacyBlueprintsCorrection.VideoAnnotationProp,
                projectShards.Where(p => p.shard.Kind == ShardKind.Video
                    && p.artifact.BlueprintSlot == LegacyBlueprintsCorrection.VideoAnnotationBlueprintSlot)
            );
            AddReferences(
                LegacyBlueprintsCorrection.CoverPhotosProp,
                projectShards.Where(p => p.shard.Kind == ShardKind.Image
                    && (p.artifact.BlueprintSlot is null || p.artifact.BlueprintSlot == LegacyBlueprintsCorrection.CoverPhotoBlueprintSlot))
            );
            AddReferences(
                LegacyBlueprintsCorrection.BtsPhotosProp,
                projectShards.Where(p => p.shard.Kind == ShardKind.Image
                    && p.artifact.BlueprintSlot == LegacyBlueprintsCorrection.BtsPhotoBlueprintSlot)
            );
            AddReferences(
                LegacyBlueprintsCorrection.BlendProp,
                projectShards.Where(p => p.shard.Kind == ShardKind.Blend)
            );
            AddReferences(
                LegacyBlueprintsCorrection.RenderedImagesProp,
                projectShards.Where(p => p.shard.Kind == ShardKind.Image
                    && p.artifact.BlueprintSlot == LegacyBlueprintsCorrection.RenderedImageBlueprintSlot)
            );
            AddReferences(
                LegacyBlueprintsCorrection.RenderedAnimationsProp,
                projectShards.Where(p => p.shard.Kind == ShardKind.Video
                    && p.artifact.BlueprintSlot == LegacyBlueprintsCorrection.RenderedAnimationBlueprintSlot)
            );
            AddReferences(
                LegacyBlueprintsCorrection.TexturesProp,
                projectShards.Where(p => p.shard.Kind == ShardKind.Image
                    && p.artifact.BlueprintSlot == LegacyBlueprintsCorrection.TextureBlueprintSlot)
            );
            AddReferences(
                LegacyBlueprintsCorrection.LicensesProp,
                projectShards.Where(p => p.shard.Kind == ShardKind.Blob)
            );
        }

        private static bool DeclaresRequiredArray(BlueprintInfo? blueprint, string propertyName)
        {
            if (blueprint?.Properties.TryGetValue(propertyName, out var property) != true)
            {
                return false;
            }

            return property.Requirements.Any(r => r.Value is RequiredRequirement)
                && property.Requirements.Any(r => r.Value is TypeRequirement requirement
                    && requirement.Include.Any(t => t.IsArray));
        }

        private int MigrateSubtitleLinks(
            IDocumentSession db,
            IEnumerable<(LegacyProjectInfo.ProjectArtifactInfo artifact, LegacyShardInfoBase shard)> projectShards
        )
        {
            var subtitleLinkCount = 0;
            foreach (var artifactGroup in projectShards.GroupBy(p => p.artifact.Id))
            {
                var videos = artifactGroup.Where(p => p.shard.Kind == ShardKind.Video).ToArray();
                var subtitles = artifactGroup.Where(p => p.shard.Kind == ShardKind.Subtitles).ToArray();
                foreach (var video in videos)
                {
                    foreach (var subtitle in subtitles)
                    {
                        db.Events.KafeAppend(video.shard.Id, new ShardLinkAdded(
                            video.shard.Id,
                            subtitle.shard.Id,
                            objectFactory.Wrap(new SubtitlesShardLink())
                        ));
                        subtitleLinkCount++;
                    }
                }
            }

            return subtitleLinkCount;
        }

        private LocalizedString RenameProjectArtifacts(
            IDocumentSession db,
            LegacyProjectInfo project,
            Hrib mainArtifactId,
            IDictionary<string, LocalizedString> artifactNames,
            IReadOnlyDictionary<string, IReadOnlyList<LegacyProjectInfo.ProjectArtifactInfo>> artifactAssignments,
            IReadOnlyDictionary<string, LocalizedString> blueprintPropertyNames,
            BlueprintInfo? blueprint,
            IReadOnlyDictionary<string, IReadOnlyList<LegacyShardInfoBase>> shardsByArtifactId
        )
        {
            var projectName = project.Name ?? Const.UnnamedProjectName;
            if (!mainArtifactId.IsEmpty)
            {
                artifactNames[mainArtifactId.ToString()] = projectName;
            }

            foreach (var artifact in artifactAssignments.GetValueOrDefault(project.Id, []))
            {
                if (!mainArtifactId.IsEmpty && artifact.Id == mainArtifactId.ToString())
                {
                    continue;
                }

                string? propertyName = null;
                if (artifact.BlueprintSlot is not null)
                {
                    BlueprintSlotProperties.TryGetValue(artifact.BlueprintSlot, out propertyName);
                }
                else
                {
                    var shardKinds = shardsByArtifactId.GetValueOrDefault(artifact.Id, [])
                        .Select(s => s.Kind)
                        .ToImmutableHashSet();
                    propertyName = shardKinds.Contains(ShardKind.Video)
                        ? LegacyBlueprintsCorrection.FilmProp
                        : shardKinds.Contains(ShardKind.Image)
                            ? LegacyBlueprintsCorrection.CoverPhotosProp
                            : shardKinds.Contains(ShardKind.Blob)
                                ? LegacyBlueprintsCorrection.LicensesProp
                                : null;
                }
                if (propertyName is null)
                {
                    continue;
                }

                LocalizedString? slotName = blueprint?.Properties.GetValueOrDefault(propertyName).Name;
                if (LocalizedString.IsNullOrEmpty(slotName)
                    && !blueprintPropertyNames.TryGetValue(propertyName, out slotName))
                {
                    continue;
                }

                var name = propertyName == LegacyBlueprintsCorrection.FilmProp
                    ? projectName
                    : LocalizedString.Concat(
                        projectName,
                        LocalizedString.CreateInvariant(" ("),
                        slotName,
                        LocalizedString.CreateInvariant(")")
                    );
                artifactNames[artifact.Id] = name;
                db.Events.KafeAppend(artifact.Id, new ArtifactPropertiesSet(
                    artifact.Id,
                    new Dictionary<string, ArtifactPropertySetter>
                    {
                        [LegacyBlueprintsCorrection.NameProp] = new(
                            objectFactory.Wrap(name),
                            ExistingValueHandling.OverwriteExisting
                        )
                    }.ToImmutableDictionary()
                ));
            }

            return projectName;
        }

        private static void CollectArrayShardIndices(
            IEnumerable<KeyValuePair<string, KafeObject>> properties,
            IDictionary<string, int> shardIndices
        )
        {
            foreach (var references in properties
                .Select(p => p.Value.Value)
                .OfType<IEnumerable<ShardReference>>())
            {
                var index = 0;
                foreach (var reference in references)
                {
                    shardIndices[reference.ShardId.ToString()] = ++index;
                }
            }
        }

        private static void RenameShardsFromArtifacts(
            IDocumentSession db,
            IEnumerable<LegacyShardInfoBase> shards,
            IReadOnlyDictionary<string, LocalizedString> artifactNames,
            IReadOnlyDictionary<string, int> arrayShardIndices
        )
        {
            foreach (var shard in shards)
            {
                if (shard.OriginalFileName is not null
                    || !artifactNames.TryGetValue(shard.ArtifactId, out var name)
                    || LocalizedString.IsNullOrEmpty(name)
                    || shard.FileExtension is null)
                {
                    continue;
                }

                var fileName = SanitizeShardFileName(name.Invariant);
                if (arrayShardIndices.TryGetValue(shard.Id, out var index))
                {
                    fileName += $"_{index}";
                }

                db.Events.KafeAppend(shard.Id, new ShardInfoChanged(
                    shard.Id,
                    $"{fileName}{shard.FileExtension}",
                    FileLength: null,
                    MimeType: null
                ));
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

        internal static async Task<ImmutableDictionary<Hrib, T>> AggregateAll<T, TCreateEvent>(
            IDocumentSession db,
            CancellationToken ct
        ) where T : class
        {
            var creationEvents = await db.Events.QueryAllRawEvents()
                .Where(x => x.EventTypesAre(typeof(TCreateEvent)))
                .ToListAsync(ct);

            var entities = ImmutableDictionary.CreateBuilder<Hrib, T>();

            foreach (var e in creationEvents)
            {
                var id = e.StreamKey
                    ?? throw new InvalidOperationException(
                        $"An event without a StreamKey was encountered. This should never happen in KAFE."
                    );
                var entity = await db.Events.AggregateStreamAsync<T>(id, token: ct)
                    ?? throw new InvalidOperationException(
                        $"Could not live-aggregate stream '{id}' as '{typeof(T).Name}'."
                    );
                entities.Add(id, entity);
            }

            return entities.ToImmutable();
        }

        internal static async Task<ImmutableDictionary<Hrib, LegacyShardInfoBase>> AggregateAllShards(
            IDocumentSession db,
            CancellationToken ct
        )
        {
            return
            [
                .. (await AggregateAll<LegacyVideoShardInfo, VideoShardCreated>(db, ct))
                    .Select(kv => new KeyValuePair<Hrib, LegacyShardInfoBase>(kv.Key, kv.Value)),
                .. (await AggregateAll<LegacyImageShardInfo, ImageShardCreated>(db, ct))
                    .Select(kv => new KeyValuePair<Hrib, LegacyShardInfoBase>(kv.Key, kv.Value)),
                .. (await AggregateAll<LegacySubtitlesShardInfo, SubtitlesShardCreated>(db, ct))
                    .Select(kv => new KeyValuePair<Hrib, LegacyShardInfoBase>(kv.Key, kv.Value)),
                .. (await AggregateAll<LegacyBlendShardInfo, BlendShardCreated>(db, ct))
                    .Select(kv => new KeyValuePair<Hrib, LegacyShardInfoBase>(kv.Key, kv.Value)),
                .. (await AggregateAll<LegacyBlobShardInfo, BlobShardCreated>(db, ct))
                    .Select(kv => new KeyValuePair<Hrib, LegacyShardInfoBase>(kv.Key, kv.Value)),
            ];
        }

        /// <summary>
        /// Create a deterministic HRIB for a legacy entity.
        /// </summary>
        public static Hrib CreateLegacyId(string kind, params string[] parts)
        {
            var input = $"{kind}:{string.Join(':', parts)}";
            var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(input)));
            return Hrib.Parse(hash[..Hrib.Length]);
        }

    }
}

