using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Text.Json.Serialization;
using JasperFx.Core;
using JasperFx.Events;
using Kafe.Data.Events;
using Marten;
using Marten.Events;
using Marten.Events.Aggregation;
using Marten.Events.CodeGeneration;

namespace Kafe.Data.Aggregates;

[StaticKafeType]
public record BlueprintInfo(
    [Hrib]
    string Id,

    CreationMethod CreationMethod,

    DateTimeOffset CreatedAt,

    [Hrib]
    string? OrganizationId,

    [property: LocalizedString]
    [property: Sortable]
    ImmutableDictionary<string, string> Name,

    [property: LocalizedString]
    [property: Sortable]
    ImmutableDictionary<string, string>? Description,

    [property: JsonConverter(typeof(VerbatimImmutableDictionaryJsonConverter<BlueprintProperty>))]
    ImmutableDictionary<string, BlueprintProperty> Properties,
    bool AllowAdditionalProperties
) : IBlueprint
{
    public static readonly BlueprintInfo Invalid = new();

    public BlueprintInfo() : this(
        Id: Hrib.InvalidValue,
        CreationMethod: CreationMethod.Unknown,
        CreatedAt: default,
        OrganizationId: null,
        Name: LocalizedString.CreateInvariant(Const.InvalidName),
        Description: null,
        Properties: ImmutableDictionary<string, BlueprintProperty>.Empty,
        AllowAdditionalProperties: false
    )
    {
    }

    public bool IsValid => ((IEntity)this).Id.IsValid;

    /// <summary>
    /// The organization that owns this blueprint, or <see cref="Hrib.System"/> when <see cref="OrganizationId"/> is
    /// null. Authorization for system-owned blueprints must check Write permission on <see cref="Hrib.System"/>.
    /// </summary>
    [JsonIgnore]
    public Hrib OwnerId => OrganizationId is null ? Hrib.System : Hrib.Parse(OrganizationId);

    Hrib IEntity.Id => Id;

    LocalizedString IBlueprint.Name => Name;

    IReadOnlyDictionary<string, IBlueprintProperty> IBlueprint.Properties
        => Properties.ToImmutableDictionary(
            p => p.Key,
            p => (IBlueprintProperty)p.Value
        );

    [MartenIgnore]
    [JasperFxIgnore]
    public static BlueprintInfo Create(Hrib? organizationId, LocalizedString name)
    {
        return new BlueprintInfo
        {
            Id = Hrib.EmptyValue,
            OrganizationId = organizationId?.RawValue,
            Name = name,
            Description = null,
            Properties = ImmutableDictionary<string, BlueprintProperty>.Empty,
            AllowAdditionalProperties = false
        };
    }
}

public readonly record struct BlueprintProperty(
    [LocalizedString]
    ImmutableDictionary<string, string>? Name,
    [LocalizedString]
    ImmutableDictionary<string, string>? Description,
    ImmutableArray<KafeObject> Requirements
) : IBlueprintProperty
{
    public ImmutableArray<KafeObject> Requirements { get; init; }
        = Requirements.IsDefaultOrEmpty ? [] : Requirements;

    public BlueprintProperty()
        : this(name: null, description: null, requirements: default)
    {
    }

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


public class BlueprintInfoProjection : SingleStreamProjection<BlueprintInfo, string>
{
    public static BlueprintInfo Create(IEvent<BlueprintCreated> e)
    {
        return new BlueprintInfo(
            Id: e.Data.BlueprintId,
            CreationMethod: e.Data.CreationMethod,
            CreatedAt: e.Timestamp,
            OrganizationId: e.Data.OrganizationId,
            Name: e.Data.Name,
            Description: null,
            Properties: ImmutableDictionary<string, BlueprintProperty>.Empty,
            AllowAdditionalProperties: false
        );
    }

    public BlueprintInfo Apply(BlueprintInfoChanged e, BlueprintInfo blueprint)
    {
        return blueprint with
        {
            Name = e.Name,
            Description = e.Description,
            AllowAdditionalProperties = e.AllowAdditionalProperties
        };
    }

    public BlueprintInfo Apply(BlueprintPropertiesSet e, BlueprintInfo blueprint)
    {
        return blueprint with { Properties = e.Properties };
    }
}
