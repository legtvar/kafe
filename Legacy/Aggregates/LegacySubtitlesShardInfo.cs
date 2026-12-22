using System;
using System.Collections.Immutable;
using JasperFx.Events;
using Kafe.Data;
using Kafe.Data.Events;
using Kafe.Legacy.Events;
using Kafe.Legacy.Upcasts;
using Marten.Events.Aggregation;

namespace Kafe.Legacy.Aggregates;

internal sealed record LegacySubtitlesShardInfo : LegacyShardInfoBase
{
    public ImmutableDictionary<string, Media.Deprecated.SubtitlesInfo> Variants { get; init; }
        = ImmutableDictionary<string, Media.Deprecated.SubtitlesInfo>.Empty;
    public Media.Deprecated.SubtitlesInfo OriginalVariantInfo { get; init; } = null!;

    public override string? FileExtension => Variants.GetValueOrDefault(Const.OriginalShardVariant)?.FileExtension
        ?? OriginalVariantInfo?.FileExtension;
    public override long? OriginalFileLength => null;
    public override string? OriginalMimeType => Variants.GetValueOrDefault(Const.OriginalShardVariant)?.MimeType
        ?? OriginalVariantInfo?.MimeType;
    public override KafeObject OriginalPayload => LegacyPayloadMapper.Map(
        Variants.GetValueOrDefault(Const.OriginalShardVariant) ?? OriginalVariantInfo
    );
}


internal sealed class LegacySubtitlesShardInfoProjection : SingleStreamProjection<LegacySubtitlesShardInfo, string>
{
    public static LegacySubtitlesShardInfo Create(IEvent<ShardCreated> e)
    {
        var data = e.Data as LegacyShardCreated<Media.Deprecated.SubtitlesInfo>
            ?? throw new InvalidOperationException("Legacy subtitles shard metadata was not provided by its upcaster.");
        return new LegacySubtitlesShardInfo
        {
            Id = data.ShardId,
            ArtifactId = data.ArtifactId,
            CreatedAt = e.Timestamp,
            CreationMethod = data.CreationMethod,
            Kind = ShardKind.Subtitles,
            UploadFileName = data.OriginalFileName,
            OriginalVariantInfo = data.OriginalVariantInfo,
            Variants = ImmutableDictionary<string, Media.Deprecated.SubtitlesInfo>.Empty
                .Add(Const.OriginalShardVariant, data.OriginalVariantInfo)
        };
    }

    public LegacySubtitlesShardInfo Apply(LegacyShardVariantAdded<Media.Deprecated.SubtitlesInfo> e, LegacySubtitlesShardInfo s)
    {
        return s with { Variants = s.Variants.SetItem(e.Name, e.Info) };
    }

    public LegacySubtitlesShardInfo Apply(LegacyShardVariantRemoved e, LegacySubtitlesShardInfo s)
    {
        return s with { Variants = s.Variants.Remove(e.Name) };
    }
}
