using System.Collections.Immutable;
using System.Linq;
using System.Threading.Tasks;
using Kafe.Diagnostics;

namespace Kafe.Requirements;

/// <summary>
/// Requires the union of roles in an author-reference array to contain all specified roles.
/// </summary>
[StaticKafeType, RequirementHandler(typeof(RequiredAuthorRolesRequirementHandler))]
public sealed record RequiredAuthorRolesRequirement(
    ImmutableArray<string> RequiredRoles
) : IRequirement
{
    public static string Moniker => "required-author-roles";
}

public sealed class RequiredAuthorRolesRequirementHandler
    : RequirementHandlerBase<RequiredAuthorRolesRequirement>
{
    public override ValueTask Handle(IRequirementContext<RequiredAuthorRolesRequirement> context)
    {
        if (context.Target is not ImmutableArray<AuthorReference> authors)
        {
            context.ReportIncompatible();
            return ValueTask.CompletedTask;
        }

        var actualRoles = authors.SelectMany(a => a.Roles).ToImmutableHashSet();
        var missingRoles = context.Requirement.RequiredRoles
            .Where(r => !actualRoles.Contains(r))
            .ToImmutableArray();
        if (missingRoles.Length > 0)
        {
            context.Report(new MissingRequiredAuthorRolesDiagnostic(
                context.Requirement.RequiredRoles,
                missingRoles
            ));
        }

        return ValueTask.CompletedTask;
    }
}
