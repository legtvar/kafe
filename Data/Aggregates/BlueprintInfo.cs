using System;
using System.Collections;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Text.Json.Serialization;

namespace Kafe.Data.Aggregates;

[method: JsonConstructor]
public record BlueprintInfo(
    [Hrib]
    string Id,
    [LocalizedString]
    ImmutableDictionary<string, string> Name,
    [LocalizedString]
    ImmutableDictionary<string, string>? Description,
    ImmutableDictionary<string, BlueprintProperty> Properties,
    bool AllowAdditionalProperties
) : IBlueprint
{
    public static readonly BlueprintInfo Invalid = new();

    private readonly Lazy<IReadOnlyDictionary<string, IBlueprintProperty>> lazyAbstractProperties
        = new(() =>
            Properties.Select(p => new KeyValuePair<string, IBlueprintProperty>(p.Key, p.Value)).ToImmutableDictionary()
        );

    public BlueprintInfo() : this(
        Id: Hrib.InvalidValue,
        Name: LocalizedString.CreateInvariant(Const.InvalidName),
        Description: null,
        Properties: ImmutableDictionary<string, BlueprintProperty>.Empty,
        AllowAdditionalProperties: false
    )
    {
    }

    public bool IsValid => ((IEntity)this).Id.IsValid;

    Hrib IEntity.Id => Id;

    LocalizedString IBlueprint.Name => Name;

    IReadOnlyDictionary<string, IBlueprintProperty> IBlueprint.Properties
        => lazyAbstractProperties.Value;
}

public readonly record struct BlueprintProperty(
    [LocalizedString]
    ImmutableDictionary<string, string>? Name,
    [LocalizedString]
    ImmutableDictionary<string, string>? Description,
    ImmutableArray<KafeObject> Requirements
) : IBlueprintProperty
{
    public BlueprintProperty(
        LocalizedString? name = null,
        LocalizedString? description = null,
        ImmutableArray<KafeObject> requirements = default
    )
        : this(
            Name: name,
            Description: description,
            Requirements: requirements.IsDefaultOrEmpty ? [] : requirements
        )
    {
    }

    LocalizedString? IBlueprintProperty.Name => Name;

    LocalizedString? IBlueprintProperty.Description => Description;

    IReadOnlyList<KafeObject> IBlueprintProperty.Requirements => Requirements;
}
