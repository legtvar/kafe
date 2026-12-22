using System;
using System.Collections.Immutable;
using JasperFx.Events;
using Kafe.Data;
using Kafe.Data.Events;
using Kafe.Legacy.Events;
using Kafe.Legacy.Upcasts;
using Marten.Events.Aggregation;

namespace Kafe.Legacy.Aggregates;

internal sealed record LegacyBlobShardInfo : LegacyShardInfoBase
{
    public Media.Deprecated.BlobInfo Info { get; init; } = null!;

    public override string? FileExtension => Info.FileExtension;
    public override long? OriginalFileLength => Info.FileLength;
    public override string? OriginalMimeType => Info.MimeType;
    public override KafeObject OriginalPayload => LegacyPayloadMapper.Map(Info);
}

internal sealed class LegacyBlobShardInfoProjection : SingleStreamProjection<LegacyBlobShardInfo, string>
{
    public static LegacyBlobShardInfo Create(IEvent<ShardCreated> e)
    {
        var data = e.Data as LegacyShardCreated<Media.Deprecated.BlobInfo>
            ?? throw new InvalidOperationException("Legacy blob shard metadata was not provided by its upcaster.");
        return new LegacyBlobShardInfo
        {
            Id = data.ShardId,
            ArtifactId = data.ArtifactId,
            CreatedAt = e.Timestamp,
            CreationMethod = data.CreationMethod,
            Kind = ShardKind.Blob,
            UploadFileName = data.OriginalFileName,
            Info = data.OriginalVariantInfo
        };
    }
}
