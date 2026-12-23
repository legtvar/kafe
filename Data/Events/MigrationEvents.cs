using System.Collections.Immutable;

namespace Kafe.Data.Events;

public record MigrationCreated(
    [Hrib] string MigrationId,
    [Hrib] string EntityId,
    string OriginalStorageName,
    object OriginalId,
    ImmutableDictionary<string, object>? MigrationMetadata
);

public record MigrationAmended(
    [Hrib] string MigrationId,
    string? OriginalStorageName,
    object? OriginalId,
    ImmutableDictionary<string, object>? MigrationMetadata
);

public record MigrationRetargeted(
    [Hrib] string MigrationId,
    string RetargetedEntityId
);
