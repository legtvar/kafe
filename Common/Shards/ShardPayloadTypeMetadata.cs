using System;
using System.Collections.Immutable;

namespace Kafe;

public record ShardPayloadTypeMetadata : KafeTypeMetadata
{
    public ImmutableArray<Type> AnalyzerTypes { get; init; } = [];
}
