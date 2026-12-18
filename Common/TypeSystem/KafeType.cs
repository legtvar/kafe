using System;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Text.RegularExpressions;

namespace Kafe;

public readonly record struct KafeType(
    string Mod,
    string Category,
    string Moniker,
    bool IsArray = false
) : IParsable<KafeType>, IInvalidable<KafeType>
{
    public const char ModCategorySeparator = ':';
    public const char CategoryMonikerSeparator = '/';
    public const string ArraySuffix = "[]";

    public static readonly Regex Regex = new(
        $@"^(?<{nameof(Mod)}>[\w\-]+):(?<{nameof(Category)}>[\w\-]+)"
        + $@"\/(?<{nameof(Moniker)}>[\w\-]+)(?<{nameof(IsArray)}>\[\])?$",
        RegexOptions.Compiled
    );

    public static KafeType Invalid { get; } = new(Const.InvalidId, Const.InvalidId, Const.InvalidId);

    public bool IsValid => !string.IsNullOrEmpty(Mod)
        && !string.IsNullOrEmpty(Category)
        && !string.IsNullOrEmpty(Moniker)
        && Mod != Const.InvalidId
        && Category != Const.InvalidId
        && Moniker != Const.InvalidId;

    public bool IsDefault => Mod == null && Category == null && Moniker == null && IsArray == false;

    internal string RawValue => ToString();

    public override string ToString()
    {
        var sb = new StringBuilder(Mod.Length + 1 + Category.Length + 1 + Moniker.Length + 2);
        sb.Append(Mod);
        sb.Append(ModCategorySeparator);
        sb.Append(Category);
        sb.Append(CategoryMonikerSeparator);
        sb.Append(Moniker);

        if (IsArray)
        {
            sb.Append(ArraySuffix);
        }

        return sb.ToString();
    }

    public KafeType GetElementType()
    {
        if (!IsArray)
        {
            throw new NotSupportedException("Only array KAFE types may have element type.");
        }

        return new KafeType(Mod, Category, Moniker, false);
    }

    public static bool TryParse(
        [NotNullWhen(true)] string? s,
        [MaybeNullWhen(false)] out KafeType kafeType
    )
    {
        if (string.IsNullOrEmpty(s))
        {
            kafeType = Invalid;
            return false;
        }

        var match = Regex.Match(s);
        if (!match.Success)
        {
            kafeType = Invalid;
            return false;
        }

        kafeType = new KafeType(
            Mod: match.Groups[nameof(Mod)].Value,
            Category: match.Groups[nameof(Category)].Value,
            Moniker: match.Groups[nameof(Moniker)].Value,
            IsArray: match.Groups[nameof(IsArray)].Success
        );
        return true;
    }

    public static KafeType Parse(
        string s,
        IFormatProvider? provider = null
    )
    {
        if (!TryParse(s, out var kafeType))
        {
            throw new ArgumentException($"Could not parse '{s}' as a KafeType.", nameof(s));
        }

        return kafeType;
    }

    public static bool TryParse(
        [NotNullWhen(true)] string? s,
        IFormatProvider? provider,
        [MaybeNullWhen(false)] out KafeType result
    )
    {
        return TryParse(s, out result);
    }
}
