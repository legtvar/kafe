using System;
using System.Collections.Immutable;
using JasperFx.Events;
using Kafe.Data;
using Kafe.Data.Events;
using Kafe.Legacy.Events;
using Kafe.Legacy.Upcasts;
using Marten.Events.Aggregation;

namespace Kafe.Legacy.Aggregates;

internal sealed record LegacyBlendShardInfo : LegacyShardInfoBase
{
    public ImmutableDictionary<string, Media.Deprecated.BlendInfo> Variants { get; init; }
        = ImmutableDictionary<string, Media.Deprecated.BlendInfo>.Empty;

    public override string? FileExtension => Variants.GetValueOrDefault(Const.OriginalShardVariant)?.FileExtension;
    public override long? OriginalFileLength => null;
    public override string? OriginalMimeType => Variants.GetValueOrDefault(Const.OriginalShardVariant)?.MimeType;
    public override KafeObject OriginalPayload => LegacyPayloadMapper.Map(
        Variants.GetValueOrDefault(Const.OriginalShardVariant)
            ?? throw new InvalidOperationException($"Blend shard '{Id}' has no original variant.")
    );
}

internal sealed class LegacyBlendShardInfoProjection : SingleStreamProjection<LegacyBlendShardInfo, string>
{
    public static LegacyBlendShardInfo Create(IEvent<ShardCreated> e)
    {
        var data = e.Data as LegacyShardCreated<Media.Deprecated.BlendInfo>
            ?? throw new InvalidOperationException("Legacy blend shard metadata was not provided by its upcaster.");
        return new LegacyBlendShardInfo
        {
            Id = data.ShardId,
            ArtifactId = data.ArtifactId,
            CreatedAt = e.Timestamp,
            CreationMethod = data.CreationMethod,
            Kind = ShardKind.Blend,
            FileName = null,
            Variants = ImmutableDictionary<string, Media.Deprecated.BlendInfo>.Empty
                .Add(Const.OriginalShardVariant, data.OriginalVariantInfo)
        };
    }

    public LegacyBlendShardInfo Apply(LegacyShardVariantAdded<Media.Deprecated.BlendInfo> e, LegacyBlendShardInfo s)
    {
        return s with { Variants = s.Variants.SetItem(e.Name, e.Info) };
    }

    public LegacyBlendShardInfo Apply(LegacyShardVariantRemoved e, LegacyBlendShardInfo s)
    {
        return s with { Variants = s.Variants.Remove(e.Name) };
    }
}
