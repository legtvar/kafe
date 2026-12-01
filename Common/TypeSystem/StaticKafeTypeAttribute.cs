using System;

namespace Kafe;

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, Inherited = false)]
public sealed class StaticKafeTypeAttribute : Attribute;
