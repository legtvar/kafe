using System;
using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace Kafe;

[StaticKafeType]
public record AuthorReference : IScalar
{
    [JsonConstructor]
    public AuthorReference(Hrib? authorId, string? name, ImmutableArray<string> roles)
    {
        if (authorId is null && name is null)
        {
            throw new ArgumentException("An author reference must have an author ID or a name.");
        }

        AuthorId = authorId;
        Name = name;
        Roles = roles;
    }

    public Hrib? AuthorId { get; }

    /// <summary>
    /// The author's name, or a display-name override when <see cref="AuthorId"/> is set.
    /// </summary>
    public string? Name { get; }

    // TODO: Replace/add Tags once implemented.
    public ImmutableArray<string> Roles { get; }

    public static string Moniker => "author-ref";
}
