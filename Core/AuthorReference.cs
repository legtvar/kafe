using System;
using System.Collections;
using System.Collections.Immutable;
using System.Threading.Tasks;
using Kafe.Core.Diagnostics;

namespace Kafe.Core;

[StaticKafeType, DefaultRequirement(typeof(AuthorReferenceNameOrIdRequirement))]
public record AuthorReference(
    Hrib? AuthorId,
    string? Name,
    // TODO: Replace/add Tags once implemented.
    ImmutableArray<string> Roles
) : IScalar
{
    public static string Moniker => "author-ref";
}

[StaticKafeType, RequirementHandler(typeof(AuthorReferenceNameOrIdRequirementHandler))]
public sealed record AuthorReferenceNameOrIdRequirement : IRequirement
{
    public static string Moniker => "author-ref-name-or-id";
}

public sealed class AuthorReferenceNameOrIdRequirementHandler
    : RequirementHandlerBase<AuthorReferenceNameOrIdRequirement>
{
    public override ValueTask Handle(IRequirementContext<AuthorReferenceNameOrIdRequirement> context)
    {
        void ValidateValue(object? value)
        {
            if (value is AuthorReference reference && (reference.Name is not null || reference.AuthorId is not null))
            {
                return;
            }

            context.Report(new MissingAuthorNameOrIdDiagnostic());
        }

        if (context.RawTarget.Type.IsArray && context.Target is IEnumerable references)
        {
            foreach (var reference in references)
            {
                ValidateValue(reference);
            }
        }
        else if (context.Target is AuthorReference reference)
        {
            ValidateValue(reference);
        }
        else
        {
            context.Report(new IncompatibleRequirementDiagnostic(
                context.Requirement.GetType(),
                context.Target.GetType()));
        }

        return ValueTask.CompletedTask;
    }
}
