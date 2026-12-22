using System;
using System.Collections.Immutable;
using JasperFx.Events;
using Kafe.Data;
using Kafe.Data.Events;
using Kafe.Legacy.Events;
using Kafe.Legacy.Upcasts;
using Marten.Events.Aggregation;

namespace Kafe.Legacy.Aggregates;

internal sealed record LegacyImageShardInfo : LegacyShardInfoBase
{
    public ImmutableDictionary<string, Media.Deprecated.ImageInfo> Variants { get; init; }
        = ImmutableDictionary<string, Media.Deprecated.ImageInfo>.Empty;
    public Media.Deprecated.ImageInfo OriginalVariantInfo { get; init; } = null!;

    public override string? FileExtension => Variants.GetValueOrDefault(Const.OriginalShardVariant)?.FileExtension
        ?? OriginalVariantInfo?.FileExtension;
    public override long? OriginalFileLength => null;
    public override string? OriginalMimeType => Variants.GetValueOrDefault(Const.OriginalShardVariant)?.MimeType
        ?? OriginalVariantInfo?.MimeType;
    public override KafeObject OriginalPayload => LegacyPayloadMapper.Map(
        Variants.GetValueOrDefault(Const.OriginalShardVariant) ?? OriginalVariantInfo
    );
}

internal sealed class LegacyImageShardInfoProjection : SingleStreamProjection<LegacyImageShardInfo, string>
{
    public static LegacyImageShardInfo Create(IEvent<ShardCreated> e)
    {
        var data = e.Data as LegacyShardCreated<Media.Deprecated.ImageInfo>
            ?? throw new InvalidOperationException("Legacy image shard metadata was not provided by its upcaster.");
        return new LegacyImageShardInfo
        {
            Id = data.ShardId,
            ArtifactId = data.ArtifactId,
            CreatedAt = e.Timestamp,
            CreationMethod = data.CreationMethod,
            Kind = ShardKind.Image,
            UploadFileName = data.OriginalFileName,
            OriginalVariantInfo = data.OriginalVariantInfo,
            Variants = ImmutableDictionary<string, Media.Deprecated.ImageInfo>.Empty
                .Add(Const.OriginalShardVariant, data.OriginalVariantInfo)
        };
    }

    public LegacyImageShardInfo Apply(LegacyShardVariantAdded<Media.Deprecated.ImageInfo> e, LegacyImageShardInfo s)
    {
        return s with { Variants = s.Variants.SetItem(e.Name, e.Info) };
    }

    public LegacyImageShardInfo Apply(LegacyShardVariantRemoved e, LegacyImageShardInfo s)
    {
        return s with { Variants = s.Variants.Remove(e.Name) };
    }
}
