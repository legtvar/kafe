using System;
using System.Collections.Immutable;
using System.Text.Json.Serialization;

namespace Kafe;

public record KafeTypeMetadata
{
    public Type DotnetType { get; init; } = null!;

    public ImmutableHashSet<Type> DotnetTypeAliases { get; init; } = [];

    public LocalizedString? Title { get; init; }

    public JsonConverter? Converter { get; init; }

    // TODO: OpenAPI schema override
}
