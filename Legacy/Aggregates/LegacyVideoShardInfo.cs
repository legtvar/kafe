using System;
using System.Collections.Immutable;
using JasperFx.Events;
using Kafe.Data;
using Kafe.Data.Events;
using Kafe.Legacy.Events;
using Kafe.Legacy.Upcasts;
using Marten.Events.Aggregation;

namespace Kafe.Legacy.Aggregates;

internal sealed record LegacyVideoShardInfo : LegacyShardInfoBase
{
    public ImmutableDictionary<string, Media.Deprecated.MediaInfo> Variants { get; init; }
        = ImmutableDictionary<string, Media.Deprecated.MediaInfo>.Empty;

    public override string? FileExtension => Variants.GetValueOrDefault(Const.OriginalShardVariant)?.FileExtension;
    public override long? OriginalFileLength => Variants.GetValueOrDefault(Const.OriginalShardVariant)?.FileLength;
    public override string? OriginalMimeType => Variants.GetValueOrDefault(Const.OriginalShardVariant)?.MimeType;
    public override KafeObject OriginalPayload => LegacyPayloadMapper.Map(
        Variants.GetValueOrDefault(Const.OriginalShardVariant)
            ?? throw new InvalidOperationException($"Video shard '{Id}' has no original variant.")
    );
}

internal sealed class LegacyVideoShardInfoProjection : SingleStreamProjection<LegacyVideoShardInfo, string>
{
    public static LegacyVideoShardInfo Create(IEvent<ShardCreated> e)
    {
        var data = e.Data as LegacyShardCreated<Media.Deprecated.MediaInfo>
            ?? throw new InvalidOperationException("Legacy video shard metadata was not provided by its upcaster.");
        return new LegacyVideoShardInfo
        {
            Id = data.ShardId,
            ArtifactId = data.ArtifactId,
            CreatedAt = e.Timestamp,
            CreationMethod = data.CreationMethod,
            Kind = ShardKind.Video,
            UploadFileName = data.OriginalFileName,
            Variants = ImmutableDictionary<string, Media.Deprecated.MediaInfo>.Empty
                .Add(Const.OriginalShardVariant, data.OriginalVariantInfo)
        };
    }

    public LegacyVideoShardInfo Apply(LegacyShardVariantAdded<Media.Deprecated.MediaInfo> e, LegacyVideoShardInfo s)
    {
        return s with { Variants = s.Variants.SetItem(e.Name, e.Info) };
    }

    public LegacyVideoShardInfo Apply(LegacyShardVariantRemoved e, LegacyVideoShardInfo s)
    {
        return s with { Variants = s.Variants.Remove(e.Name) };
    }
}
