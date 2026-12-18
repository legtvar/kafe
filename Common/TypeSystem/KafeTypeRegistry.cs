using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace Kafe;

public class KafeTypeRegistry : IFreezable
{
    private readonly Dictionary<KafeType, KafeTypeMetadata> types = new();

    private readonly Dictionary<Type, KafeType> dotnetTypeMap = new();

    public bool IsFrozen { get; private set; }

    public IReadOnlyDictionary<KafeType, KafeTypeMetadata> Types { get; }

    public IReadOnlyDictionary<Type, KafeType> DotnetTypeMap { get; }

    public KafeTypeRegistry()
    {
        Types = types.AsReadOnly();
        DotnetTypeMap = dotnetTypeMap.AsReadOnly();
    }

    public void Freeze()
    {
        IsFrozen = true;
    }

    public void Register(KafeType kafeType, KafeTypeMetadata metadata)
    {
        AssertUnfrozen();
        ArgumentNullException.ThrowIfNull(metadata);

        if (!kafeType.IsValid)
        {
            throw new ArgumentException("Only valid KAFE types can be registered.", nameof(kafeType));
        }

        if (kafeType.IsArray)
        {
            throw new ArgumentException(
                "Array KAFE types cannot be registered. Register their element type instead.",
                nameof(kafeType)
            );
        }

        if (metadata.DotnetType is null)
        {
            throw new ArgumentException("A CLR type is required for KAFE type registration.", nameof(metadata));
        }

        if (types.ContainsKey(kafeType))
        {
            throw new ArgumentException($"KafeType '{kafeType}' has been already registered.", nameof(kafeType));
        }

        if (dotnetTypeMap.TryGetValue(metadata.DotnetType, out var existing))
        {
            throw new ArgumentException(
                $"KafeType '{kafeType}' cannot be mapped to .NET type '{metadata.DotnetType.FullName}' "
                + $"because that .NET type has already been registered by '{existing}'.",
                nameof(metadata)
            );
        }

        var registeredDotnetTypes = new HashSet<Type> { metadata.DotnetType };
        foreach (var alias in metadata.DotnetTypeAliases)
        {
            if (!registeredDotnetTypes.Add(alias))
            {
                throw new ArgumentException(
                    $"Cannot assign '{alias}' as an alias to '{kafeType}' because that .NET type is already "
                    + "used by this registration.",
                    nameof(metadata)
                );
            }

            if (dotnetTypeMap.TryGetValue(alias, out existing))
            {
                throw new ArgumentException(
                    $"Cannot assign '{alias}' as an alias to '{kafeType}' because that .NET type has already "
                    + $"been registered by '{existing}'.",
                    nameof(metadata)
                );
            }
        }

        types.Add(kafeType, metadata);
        dotnetTypeMap.Add(metadata.DotnetType, kafeType);
        foreach (var alias in metadata.DotnetTypeAliases)
        {
            dotnetTypeMap.Add(alias, kafeType);
        }
    }

    public bool TryGetType(Type type, out KafeType kafeType)
    {
        return dotnetTypeMap.TryGetValue(type, out kafeType);
    }

    public bool TryGetMetadata(KafeType type, [NotNullWhen(true)] out KafeTypeMetadata? metadata)
    {
        if (type.IsArray)
        {
            type = type.GetElementType();
        }

        return types.TryGetValue(type, out metadata);
    }

    public bool TryGetDotnetType(KafeType kafeType, [NotNullWhen(true)] out Type? dotnetType)
    {
        if (!TryGetMetadata(kafeType, out var metadata))
        {
            dotnetType = null;
            return false;
        }

        dotnetType = kafeType.IsArray
            ? typeof(ImmutableArray<>).MakeGenericType(metadata.DotnetType)
            : metadata.DotnetType;
        return true;
    }

    public string GetTypeTitle(KafeType type, CultureInfo? culture = null)
    {
        culture ??= Const.InvariantCulture;
        var title = TryGetMetadata(type, out var metadata)
            ? metadata.Title
            : null;
        return title is not null
            ? title[culture]
            : string.Format(KafeTypeFormatter.FallbackName[culture], type.ToString());
    }

    private void AssertUnfrozen()
    {
        if (IsFrozen)
        {
            throw new InvalidOperationException(
                $"This {nameof(KafeTypeRegistry)} is frozen and can no longer be modified."
            );
        }
    }
}
