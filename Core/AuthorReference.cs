using System;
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
        if (context.Target is not AuthorReference authorRef)
        {
            throw new InvalidOperationException($"{nameof(AuthorReferenceNameOrIdRequirement)} is not valid "
                + $"on objects of type '{context.Target.GetType()}'.");
        }

        if (authorRef.Name is null && authorRef.AuthorId is null)
        {
            context.Report(new MissingAuthorNameOrIdDiagnostic());
        }

        return ValueTask.CompletedTask;
    }
}
