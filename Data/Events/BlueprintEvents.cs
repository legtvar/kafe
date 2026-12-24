using System.Collections.Immutable;
using Kafe.Data.Aggregates;

namespace Kafe.Data.Events;

public record BlueprintCreated(
    [Hrib] string BlueprintId,
    CreationMethod CreationMethod,
    [Hrib] string? OrganizationId,
    [LocalizedString] ImmutableDictionary<string, string> Name
);

public record BlueprintInfoChanged(
    [Hrib] string BlueprintId,
    [LocalizedString] ImmutableDictionary<string, string> Name,
    [LocalizedString] ImmutableDictionary<string, string>? Description,
    bool AllowAdditionalProperties
);

public record BlueprintPropertiesSet(
    [Hrib] string BlueprintId,
    ImmutableDictionary<string, BlueprintProperty> Properties
);
