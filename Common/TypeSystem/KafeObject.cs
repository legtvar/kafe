using System.Text.Json.Serialization;

namespace Kafe;

/// <summary>
/// A storage and transport wrapper for <see cref="IKafeTypeMetadata"/>.
/// </summary>
public readonly record struct KafeObject(
    KafeType Type,
    object Value
) : IInvalidable
{
    public static readonly KafeObject Invalid = new(
        Type: KafeType.Invalid,
        Value: null!
    );

    [JsonIgnore]
    public bool IsValid => Type != KafeType.Invalid && Value is not null;
}
