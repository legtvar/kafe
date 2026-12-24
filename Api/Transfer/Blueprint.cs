using System.Collections.Immutable;
using System.Text.Json.Serialization;
using Kafe.Data;
using Kafe.Data.Aggregates;

namespace Kafe.Api.Transfer;

public record BlueprintListDto(
    Hrib Id,
    Hrib? OrganizationId,
    LocalizedString Name
);

public record BlueprintDetailDto(
    Hrib Id,
    Hrib? OrganizationId,
    LocalizedString Name,
    LocalizedString? Description,
    [property: JsonConverter(typeof(VerbatimImmutableDictionaryJsonConverter<BlueprintProperty>))]
    ImmutableDictionary<string, BlueprintProperty> Properties,
    bool AllowAdditionalProperties
);

public record BlueprintCreationDto(
    Hrib? OrganizationId,
    LocalizedString Name,
    LocalizedString? Description,
    [property: JsonConverter(typeof(VerbatimImmutableDictionaryJsonConverter<BlueprintProperty>))]
    ImmutableDictionary<string, BlueprintProperty> Properties,
    bool AllowAdditionalProperties
);

public record BlueprintEditDto(
    Hrib Id,
    LocalizedString? Name,
    LocalizedString? Description,
    [property: JsonConverter(typeof(VerbatimImmutableDictionaryJsonConverter<BlueprintProperty>))]
    ImmutableDictionary<string, BlueprintProperty>? Properties,
    bool? AllowAdditionalProperties
);
