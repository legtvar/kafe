using System;
using Kafe.Data;
using Kafe.Data.Aggregates;

namespace Kafe.Legacy.Aggregates;

/// <summary>
/// The <see cref="ShardInfo"/> aggregate from before the universal artifact and shard system.
/// </summary>
internal abstract record LegacyShardInfoBase
{
    [Hrib]
    public required string Id { get; init; }

    [Hrib]
    public required string ArtifactId { get; init; }

    public required DateTimeOffset CreatedAt { get; init; }
    public required CreationMethod CreationMethod { get; init; }
    public required ShardKind Kind { get; init; }
    public string? FileName { get; init; }
    public string? UploadFileName { get; init; }
    public string? OriginalFileName => FileName ?? UploadFileName;
    public abstract string? FileExtension { get; }
    public string FileNameOrDefault => OriginalFileName ?? $"{Id}{FileExtension}";
    public abstract long? OriginalFileLength { get; }
    public abstract string? OriginalMimeType { get; }
    public abstract KafeObject OriginalPayload { get; }
}
