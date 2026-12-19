using System.Threading.Tasks;
using Kafe.Diagnostics;

namespace Kafe.Requirements;

/// <summary>
/// Requires an author reference to contain at least one role.
/// </summary>
[StaticKafeType, RequirementHandler(typeof(AuthorHasRoleRequirementHandler))]
public sealed record AuthorHasRoleRequirement : IRequirement
{
    public static string Moniker => "author-has-role";
}

public sealed class AuthorHasRoleRequirementHandler : RequirementHandlerBase<AuthorHasRoleRequirement>
{
    public override ValueTask Handle(IRequirementContext<AuthorHasRoleRequirement> context)
    {
        if (context.Target is not AuthorReference author)
        {
            context.ReportIncompatible();
            return ValueTask.CompletedTask;
        }

        if (author.Roles.IsDefaultOrEmpty)
        {
            context.Report(new AuthorHasNoRolesDiagnostic(author));
        }

        return ValueTask.CompletedTask;
    }
}
