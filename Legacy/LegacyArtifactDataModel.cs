#pragma warning disable 0618

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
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
using Kafe.Legacy.Corrections;
using Marten;
using Marten.Events;

namespace Kafe.Legacy;

/// <summary>
/// The legacy state that <see cref="Corrections.ProjectArtifactCorrection"/> migrates away from,
/// plus the run state its migration phases share.
/// </summary>
internal sealed class LegacyArtifactDataModel(KafeObjectFactory objectFactory)
{
    /// <summary>
    /// Maps legacy blueprint slots to the artifact properties they are migrated into.
    /// </summary>
    internal static readonly ImmutableDictionary<string, string> BlueprintSlotProperties =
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

    public required ImmutableDictionary<Hrib, LegacyProjectInfo> Projects { get; init; }

    public required ImmutableDictionary<Hrib, LegacyArtifactInfo> Artifacts { get; init; }

    /// <summary>
    /// Mapping: project HRIB -> the project's artifacts (both current and past)
    /// </summary>
    public required ImmutableDictionary<Hrib, IReadOnlyList<LegacyProjectInfo.ProjectArtifactInfo>> ProjectArtifacts { get; init; }

    /// <summary>
    /// Artifact IDs referenced by playlists. These must survive the pruning phase.
    /// </summary>
    public required ImmutableHashSet<Hrib> ArtifactsInPlaylists { get; init; }

    public required ImmutableDictionary<Hrib, LegacyShardInfoBase> Shards { get; init; }

    /// <summary>
    /// Mapping: artifact HRIB -> the artifact's shards
    /// </summary>
    public required ImmutableDictionary<Hrib, IReadOnlyList<LegacyShardInfoBase>> ArtifactShards { get; init; }

    public required ImmutableDictionary<Hrib, ProjectGroupInfo> ProjectGroups { get; init; }

    public required ImmutableDictionary<Hrib, BlueprintInfo> Blueprints { get; init; }

    public required ImmutableDictionary<Hrib, MigrationInfo> Migrations { get; init; }

    /// <summary>
    /// Reads all legacy state the migration needs.
    /// </summary>
    public static async Task<LegacyArtifactDataModel> Load(
        IDocumentSession db,
        KafeObjectFactory objectFactory,
        CancellationToken ct
    )
    {
        var projects = await AggregateAll<LegacyProjectInfo, LegacyProjectCreated>(db, ct);
        var artifacts = await AggregateAll<LegacyArtifactInfo, ArtifactCreated>(db, ct);
        var artifactAddedEvents = await db.Events.QueryAllRawEvents()
            .Where(x => x.EventTypesAre(typeof(ProjectArtifactAdded)))
            .ToListAsync(ct);
        var projectArtifacts = artifactAddedEvents
            .GroupBy(e => e.StreamKey ?? throw new InvalidOperationException(
                "An event without a StreamKey was encountered. This should never happen in KAFE."
            ))
            .ToImmutableDictionary(
                g => (Hrib)g.Key,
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
        var artifactsInPlaylists = (await db.Query<PlaylistInfo>().ToListAsync(ct))
            .SelectMany(p => p.EntryIds)
            .Select(e => e.ArtifactId)
            .ToImmutableHashSet();
        var shards = await AggregateAllShards(db, ct);
        var shardsByArtifactId = shards.Values
            .GroupBy(s => s.ArtifactId)
            .ToImmutableDictionary(g => (Hrib)g.Key, g => (IReadOnlyList<LegacyShardInfoBase>)g.ToArray());
        // Every artifact gets an entry, even those with no shards.
        var artifactShards = artifacts.Keys.ToImmutableDictionary(
            artifactId => artifactId,
            artifactId => shardsByArtifactId.GetValueOrDefault(artifactId, [])
        );
        var projectGroups = (await db.Query<ProjectGroupInfo>().ToListAsync(ct))
            .ToImmutableDictionary(g => (Hrib)g.Id);
        var blueprints = (await db.Query<BlueprintInfo>().ToListAsync(ct))
            .ToImmutableDictionary(b => (Hrib)b.Id);
        var migrations = (await db.Query<MigrationInfo>().ToListAsync(ct))
            .ToImmutableDictionary(b => (Hrib)b.Id);

        return new LegacyArtifactDataModel(objectFactory)
        {
            Projects = projects,
            Artifacts = artifacts,
            ProjectArtifacts = projectArtifacts,
            ArtifactsInPlaylists = artifactsInPlaylists,
            Shards = shards,
            ArtifactShards = artifactShards,
            ProjectGroups = projectGroups,
            Blueprints = blueprints,
            Migrations = migrations
        };
    }

    public LocalizedString GetLocalizedBlueprintPropertyName(Hrib artifactId, string propertyName)
    {
        var references = ProjectArtifacts
            .SelectMany(p =>
                p.Value.Where(a => a.Id == artifactId).Select(a => (projectId: (Hrib)p.Key, artifact: a))
            )
            .ToImmutableArray();
        foreach (var reference in references)
        {
            var referencingProject = Projects[reference.projectId];
            var projectGroup = ProjectGroups[referencingProject.ProjectGroupId];
            var blueprint = projectGroup.BlueprintId is null ? null : Blueprints[projectGroup.BlueprintId];

            var localizedPropertyName = blueprint?.Properties
                .GetValueOrDefault(propertyName).Name;

            if (!LocalizedString.IsNullOrEmpty(localizedPropertyName))
            {
                return localizedPropertyName;
            }
        }

        var otherBlueprint = Blueprints.Values
            .OrderByDescending(b => b.CreatedAt)
            .FirstOrDefault(b => b.Properties.ContainsKey(propertyName));
        return otherBlueprint?.Properties[propertyName].Name ?? LocalizedString.CreateInvariant(propertyName);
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
}
