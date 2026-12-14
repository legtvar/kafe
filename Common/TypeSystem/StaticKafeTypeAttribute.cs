using System;

namespace Kafe;

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct | AttributeTargets.Interface, Inherited = false)]
public sealed class StaticKafeTypeAttribute : Attribute
{
    public StaticKafeTypeAttribute()
    {
    }

    public StaticKafeTypeAttribute(Type type)
    {
        Type = type;
    }

    /// <summary>
    /// The CLR type to register. Required when the attribute is placed on an interface.
    /// </summary>
    public Type? Type { get; }
}
