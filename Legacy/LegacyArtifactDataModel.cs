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
    /// Mapping: project HRIB -> the project's artifacts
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

    /// <summary>
    /// Fallback localized names for blueprint properties, taken from the first blueprint (ordered by ID)
    /// that declares a non-empty name for the property.
    /// </summary>
    public required ImmutableDictionary<string, LocalizedString> BlueprintPropertyNames { get; init; }

    /// <summary>
    /// Artifact names to assign during the migration. Seeded from the legacy artifact names and
    /// overwritten with project-derived names; the shard renaming reads from it.
    /// </summary>
    public Dictionary<string, LocalizedString> ArtifactNames { get; init; } = new();

    /// <summary>
    /// The main artifact chosen (or created) for each project. Filled by the migration phase,
    /// consumed by the pruning phase.
    /// </summary>
    public List<(LegacyProjectInfo Project, Hrib ArtifactId)> ProjectArtifactAssignments { get; init; } = new();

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
        var artifactShards = shards.Values
            .GroupBy(s => s.ArtifactId)
            .ToImmutableDictionary(g => (Hrib)g.Key, g => (IReadOnlyList<LegacyShardInfoBase>)g.ToArray());
        var projectGroups = (await db.Query<ProjectGroupInfo>().ToListAsync(ct))
            .ToImmutableDictionary(g => (Hrib)g.Id);
        var blueprints = (await db.Query<BlueprintInfo>().ToListAsync(ct))
            .ToImmutableDictionary(b => (Hrib)b.Id);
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
            BlueprintPropertyNames = blueprintPropertyNames.ToImmutableDictionary(),
            ArtifactNames = artifacts.ToDictionary(a => a.Key.ToString(), a => a.Value.Name)
        };
    }

    /// <summary>
    /// Appends an event setting a single artifact property, overwriting any existing value.
    /// </summary>
    public void SetArtifactProperty(
        IDocumentSession db,
        Hrib artifactId,
        string propertyName,
        object value
    )
    {
        db.Events.KafeAppend(artifactId, new ArtifactPropertiesSet(
            artifactId.ToString(),
            new Dictionary<string, ArtifactPropertySetter>
            {
                [propertyName] = new(objectFactory.Wrap(value), ExistingValueHandling.OverwriteExisting)
            }.ToImmutableDictionary()
        ));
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
