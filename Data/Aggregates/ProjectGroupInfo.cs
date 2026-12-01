using Kafe.Data.Events;
using Marten.Events.Aggregation;
using Marten.Events.CodeGeneration;
using System;
using System.Collections.Immutable;

namespace Kafe.Data.Aggregates;

[StaticKafeType]
public record ProjectGroupInfo(
    [Hrib] string Id,

    CreationMethod CreationMethod,

    [Hrib] string OrganizationId,

    [property:Sortable]
    [property:LocalizedString]
    ImmutableDictionary<string, string> Name,

    [property:Sortable]
    [property:LocalizedString]
    ImmutableDictionary<string, string>? Description = null,

    [Hrib] string? BlueprintId = null,

    [property:Sortable]
    DateTimeOffset Deadline = default,

    [property:Sortable]
    bool IsOpen = false,

    Permission GlobalPermissions = Permission.None,

    ProjectValidationSettings? ValidationSettings = null
) : IVisibleEntity
{
    public static readonly ProjectGroupInfo Invalid = new();

    public ProjectGroupInfo() : this(
        Id: Hrib.InvalidValue,
        CreationMethod: CreationMethod.Unknown,
        OrganizationId: Hrib.InvalidValue,
        Name: LocalizedString.CreateInvariant(Const.InvalidName),
        Description: null
    )
    {
    }

    Hrib IEntity.Id => Id;

    /// <summary>
    /// Creates a bare-bones but valid <see cref="ProjectGroupInfo"/>.
    /// </summary>
    [MartenIgnore]
    public static ProjectGroupInfo Create(Hrib organizationId, LocalizedString name)
    {
        return new ProjectGroupInfo
        {
            Id = Hrib.EmptyValue,
            Name = name,
            OrganizationId = organizationId.RawValue
        };
    }
}

public class ProjectGroupInfoProjection : SingleStreamProjection<ProjectGroupInfo, string>
{
    public ProjectGroupInfoProjection()
    {
    }

    public static ProjectGroupInfo Create(ProjectGroupCreated e)
    {
        return new ProjectGroupInfo(
            Id: e.ProjectGroupId,
            CreationMethod: e.CreationMethod,
            OrganizationId: e.OrganizationId ?? Hrib.InvalidValue,
            Name: e.Name,
            BlueprintId: e.BlueprintId
        );
    }

    public ProjectGroupInfo Apply(ProjectGroupInfoChanged e, ProjectGroupInfo g)
    {
        return g with
        {
            Name = e.Name ?? g.Name,
            Description = e.Description ?? g.Description,
            BlueprintId = e.BlueprintId ?? g.BlueprintId,
            Deadline = e.Deadline ?? g.Deadline,
        };
    }

    public ProjectGroupInfo Apply(ProjectGroupOpened e, ProjectGroupInfo g)
    {
        return g with { IsOpen = true };
    }

    public ProjectGroupInfo Apply(ProjectGroupClosed e, ProjectGroupInfo g)
    {
        return g with { IsOpen = false };
    }

    public ProjectGroupInfo Apply(ProjectGroupGlobalPermissionsChanged e, ProjectGroupInfo a)
    {
        return a with
        {
            GlobalPermissions = e.GlobalPermissions
        };
    }

    public ProjectGroupInfo Apply(ProjectGroupMovedToOrganization e, ProjectGroupInfo p)
    {
        return p with
        {
            OrganizationId = e.OrganizationId
        };
    }

    public ProjectGroupInfo Apply(ProjectGroupValidationSettingsChanged e, ProjectGroupInfo g)
    {
        return g with
        {
            ValidationSettings = e.ValidationSettings
        };
    }
}
