using System;
using System.Collections.Immutable;
using JasperFx.Core;
using JasperFx.Events;
using Kafe.Data.Events;
using Marten.Events;
using Marten.Events.Aggregation;
using Marten.Events.CodeGeneration;

namespace Kafe.Data.Aggregates;

[StaticKafeType]
public record OrganizationInfo(
    [Hrib] string Id,

    CreationMethod CreationMethod,

    [property:LocalizedString]
    [property:Sortable]
    ImmutableDictionary<string, string> Name,

    [property:Sortable]
    DateTimeOffset CreatedOn,

    Permission GlobalPermissions = Permission.None
) : IVisibleEntity
{
    public static readonly OrganizationInfo Invalid = new();

    public OrganizationInfo() : this(
        Id: Hrib.InvalidValue,
        CreationMethod: CreationMethod.Unknown,
        Name: LocalizedString.CreateInvariant(Const.InvalidName),
        CreatedOn: default,
        GlobalPermissions: Permission.None
    )
    {
    }

    Hrib IEntity.Id => Id;

    /// <summary>
    /// Creates a bare-bones but valid <see cref="OrganizationInfo"/>.
    /// </summary>
    [MartenIgnore]
    [JasperFxIgnore]
    public static OrganizationInfo Create(LocalizedString name)
    {
        return new OrganizationInfo() with
        {
            Id = Hrib.EmptyValue,
            Name = name
        };
    }
}

public class OrganizationInfoProjection : SingleStreamProjection<OrganizationInfo, string>
{
    public OrganizationInfoProjection()
    {
    }

    public static OrganizationInfo Create(IEvent<OrganizationCreated> e)
    {
        return new OrganizationInfo(
            Id: e.Data.OrganizationId,
            CreationMethod: e.Data.CreationMethod,
            Name: e.Data.Name,
            CreatedOn: e.Timestamp);
    }

    public OrganizationInfo Apply(OrganizationInfoChanged e, OrganizationInfo o)
    {
        return o with
        {
            Name = e.Name ?? o.Name
        };
    }

    public OrganizationInfo Apply(OrganizationGlobalPermissionsChanged e, OrganizationInfo o)
    {
        return o with
        {
            GlobalPermissions = e.GlobalPermissions
        };
    }
}
