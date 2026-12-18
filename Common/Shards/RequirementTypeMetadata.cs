using System;
using System.Collections.Immutable;

namespace Kafe;

public record RequirementTypeMetadata : KafeTypeMetadata
{
    public ImmutableArray<Type> HandlerTypes { get; init; } = [];
}
