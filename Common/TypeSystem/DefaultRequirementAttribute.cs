using System;

namespace Kafe;

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, Inherited = false, AllowMultiple = true)]
public sealed class DefaultRequirementAttribute(Type requirementType) : Attribute
{
    public Type RequirementType { get; } = requirementType;
}
