using System;

namespace Kafe;

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, Inherited = false, AllowMultiple = true)]
public sealed class ShardAnalyzerAttribute(Type analyzerType) : Attribute
{
    public Type AnalyzerType { get; } = analyzerType;
}
