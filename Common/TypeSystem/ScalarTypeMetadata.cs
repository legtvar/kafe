using System;
using System.Collections.Immutable;

namespace Kafe;

public record ScalarTypeMetadata : KafeTypeMetadata
{
    public ImmutableArray<IRequirement> DefaultRequirements { get; init; } = [];

    public ImmutableArray<Type> DefaultRequirementTypes { get; init; } = [];
}
