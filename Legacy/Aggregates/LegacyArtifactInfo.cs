using System;
using Kafe.Data.Aggregates;
using Kafe.Data.Events;
using Marten.Events.Aggregation;

namespace Kafe.Legacy.Aggregates;

/// <summary>
/// The <see cref="ArtifactInfo"/> aggregate from before the universal artifact and shard system.
/// </summary>
internal sealed record LegacyArtifactInfo
{
    [Hrib]
    public required string Id { get; init; }
    public required LocalizedString Name { get; init; }
    public required DateTimeOffset AddedOn { get; init; }
}

internal sealed class LegacyArtifactInfoProjection : SingleStreamProjection<LegacyArtifactInfo, string>
{
    public static LegacyArtifactInfo Create(ArtifactCreated e)
    {
        return new LegacyArtifactInfo
        {
            Id = e.ArtifactId,
            Name = e.Name,
            AddedOn = e.AddedOn
        };
    }
}
