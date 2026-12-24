using System;

namespace Kafe.Data.Events;

public record ShardCreated(
    [Hrib] string ShardId,
    string FileName,
    CreationMethod CreationMethod,
    long? FileLength,
    string? MimeType,
    KafeObject Payload,
    DateTimeOffset? CreatedAt = null
);

public record ShardPayloadSet(
    [Hrib] string ShardId,
    KafeObject Payload,
    ExistingValueHandling ExistingValueHandling
);

public record ShardInfoChanged(
    [Hrib] string ShardId,
    string? FileName,
    long? FileLength,
    string? MimeType
);

public record ShardLinkAdded(
    [Hrib] string SourceShardId,
    [Hrib] string DestinationShardId,
    KafeObject LinkPayload
);

/// <summary>
/// Removes a shard link. <see cref="DestinationShardId"/> and <see cref="LinkPayload"/> can be used to specify which
/// links will be removed.
/// </summary>
public record ShardLinkRemoved(
    [Hrib] string SourceShardId,
    [Hrib] string? DestinationShardId,
    KafeObject? LinkPayload
);
