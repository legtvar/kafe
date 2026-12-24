using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;

namespace Kafe;

[JsonConverter(typeof(LocalizedStringJsonConverter))]
[ModelBinder(BinderType = typeof(LocalizedStringBinder))]
[StaticKafeType]
public sealed partial class LocalizedString : IEquatable<LocalizedString>, IFormattable, IScalar
{
    /// <summary>
    /// All available ISO 639 Set 1 language codes (and "iv" for the special invariant culture).
    /// </summary>
    public static ImmutableHashSet<string> AvailableIso639Set1Codes = CultureInfo
        .GetCultures(CultureTypes.AllCultures)
        .Select(c => c.TwoLetterISOLanguageName)
        .Where(c => c.Length == 2)
        // .NET does not enumerate these valid ISO 639-1 cultures on every platform.
        .Concat(["aa", "ab", "nd"])
        .ToImmutableHashSet();

    public static readonly LocalizedString Empty = new LocalizedString(
        ImmutableDictionary.CreateRange(
            [
                new KeyValuePair<string, string>(Const.InvariantCultureCode, string.Empty)
            ]
        )
    );

    public static string Moniker => "localized-string";

    public static LocalizedString Title { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "Localized string"),
        (Const.CzechCulture, "Lokalizovaný řetězec")
    );

    private readonly ImmutableDictionary<string, string> data;

    public string this[CultureInfo culture] => this[culture.TwoLetterISOLanguageName];

    public string this[string cultureCode]
        => ToString(cultureCode) ?? throw new NullReferenceException("This localized string is empty.");

    public string Invariant => this[Const.InvariantCultureCode];

    public ImmutableDictionary<string, string> GetRaw() => data;

    public int MaxLength { get; }

    public int MinLength { get; }

    private LocalizedString(ImmutableDictionary<string, string> data)
    {
        if (data.Count == 0)
        {
            throw new ArgumentException("A localized string must contain at least one language variant.");
        }

        foreach (var key in data.Keys)
        {
            if (!AvailableIso639Set1Codes.Contains(key))
            {
                throw new ArgumentException(
                    $"'{key}' is not a valid ISO 639 two-letter language code or the invariant culture code."
                );
            }
        }

        this.data = data;
        MaxLength = this.data.Values.Max(v => v.Length);
        MinLength = this.data.Values.Min(v => v.Length);
    }

    public static LocalizedString Create(IDictionary<string, string> data)
    {
        return new(data.ToImmutableDictionary());
    }

    public static LocalizedString Create(IReadOnlyDictionary<string, string> data)
    {
        return new(data.ToImmutableDictionary());
    }

    public static LocalizedString Create(IReadOnlyDictionary<CultureInfo, string> data)
    {
        return new(data.ToImmutableDictionary(c => c.Key.TwoLetterISOLanguageName, c => c.Value));
    }

    public static LocalizedString Create(params (CultureInfo localCulture, string localString)[] strings)
    {
        var builder = ImmutableDictionary.CreateBuilder<CultureInfo, string>();
        foreach (var pair in strings)
        {
            builder.Add(pair.localCulture, pair.localString);
        }

        return Create(builder.ToImmutable());
    }

    public static LocalizedString Create(string invariantString, CultureInfo localCulture, string localString)
    {
        return Create((CultureInfo.InvariantCulture, invariantString), (localCulture, localString));
    }

    public static LocalizedString CreateInvariant(string invariantString)
    {
        return Create((CultureInfo.InvariantCulture, invariantString));
    }

    public static bool IsNullOrEmpty([NotNullWhen(false)] LocalizedString? value)
    {
        return value is null || value.data.Values.All(string.IsNullOrEmpty);
    }

    /// <summary>
    /// Applies a <paramref name="fallback"/> to a possible null-or-empty <paramref name="value"/>.
    /// Effectively the same as a ternary over <see cref="IsNullOrEmpty"/> but more readable.
    /// </summary>
    public static LocalizedString Coalesce(LocalizedString? value, LocalizedString fallback)
    {
        return !IsNullOrEmpty(value) ? value : fallback;
    }

    public static LocalizedString Format(LocalizedString value, params IEnumerable<object?> args)
    {
        return new LocalizedString(
            value.data.ToImmutableDictionary(
                p => p.Key,
                p =>
                {
                    var arr = args.Select(a => a is LocalizedString lsa ? lsa[p.Key] : a).ToArray();
                    return string.Format(p.Value, arr);
                }
            )
        );
    }

    public LocalizedString RemoveSuffix(string suffix)
    {
        var builder = ImmutableDictionary.CreateBuilder<string, string>();
        foreach (var pair in this)
        {
            var localizedValue = pair.Value;
            if (localizedValue.EndsWith(suffix))
            {
                localizedValue = localizedValue[..^suffix.Length];
            }

            if (!string.IsNullOrEmpty(localizedValue))
            {
                builder[pair.Key] = localizedValue;
            }
        }

        return builder.ToImmutable();
    }

    [return: NotNullIfNotNull(nameof(localized))]
    public static implicit operator ImmutableDictionary<string, string>?(LocalizedString? localized)
    {
        if (localized is null)
        {
            return null;
        }

        return localized.data;
    }

    [return: NotNullIfNotNull(nameof(data))]
    public static implicit operator LocalizedString?(ImmutableDictionary<string, string>? data)
    {
        if (data is null)
        {
            return null;
        }

        return new(data);
    }

    [return: NotNullIfNotNull(nameof(localized))]
    public static explicit operator string?(LocalizedString? localized)
    {
        return localized?[CultureInfo.InvariantCulture];
    }

    [return: NotNullIfNotNull(nameof(invariantString))]
    public static explicit operator LocalizedString?(string? invariantString)
    {
        if (invariantString is null)
        {
            return null;
        }

        return CreateInvariant(invariantString);
    }

    public static bool operator ==(LocalizedString? lhs, LocalizedString? rhs)
    {
        if (lhs is null && rhs is null)
        {
            return true;
        }

        return EqualityComparer<LocalizedString>.Default.Equals(lhs, rhs);
    }

    public static bool operator !=(LocalizedString? lhs, LocalizedString? rhs)
    {
        return !(lhs == rhs);
    }

    public static bool operator ==(LocalizedString? lhs, IDictionary<string, string>? rhs)
    {
        if (lhs is null && rhs is null)
        {
            return true;
        }

        if (rhs is null)
        {
            return false;
        }

        var rhsLocalizedString = Create(rhs);
        return EqualityComparer<LocalizedString>.Default.Equals(lhs, rhsLocalizedString);
    }

    public static bool operator !=(LocalizedString? lhs, IDictionary<string, string>? rhs)
    {
        return !(lhs == rhs);
    }

    public override bool Equals(object? obj)
    {
        if (obj is not LocalizedString other)
        {
            return false;
        }

        return Equals(other);
    }

    public bool Equals(LocalizedString? other)
    {
        if (other is null || data.Count != other.data.Count)
        {
            return false;
        }

        foreach (var pair in data)
        {
            var otherValue = other.data.GetValueOrDefault(pair.Key);
            if (!EqualityComparer<string>.Default.Equals(pair.Value, otherValue))
            {
                return false;
            }
        }

        return true;
    }

    public override int GetHashCode()
    {
        return data.GetHashCode();
    }

    public override string? ToString()
    {
        return ((IFormattable)this).ToString(null, CultureInfo.CurrentCulture);
    }

    public string? ToString(CultureInfo culture)
    {
        return ToString(culture.TwoLetterISOLanguageName);
    }

    public string? ToString(string? cultureCode)
    {
        cultureCode ??= CultureInfo.CurrentCulture.TwoLetterISOLanguageName;

        return data.GetValueOrDefault(cultureCode)
            ?? data.GetValueOrDefault(Const.InvariantCultureCode)
            ?? data.GetValueOrDefault(Const.EnglishCultureName)
            ?? data.GetValueOrDefault(Const.CzechCultureName)
            ?? data.GetValueOrDefault(Const.SlovakCultureName)
            ?? data.Values.FirstOrDefault(); // return whatever is there
    }

    public string ToDebugString()
    {
        if (IsNullOrEmpty(this))
        {
            return "(empty)";
        }

        var sb = new StringBuilder();
        sb.Append('(');
        if (data.TryGetValue(Const.InvariantCultureCode, out var iv))
        {
            sb.Append($"iv=\"{Regex.Escape(iv)}\"");
        }

        foreach (var pair in data.OrderBy(p => p.Key, StringComparer.InvariantCulture))
        {
            if (pair.Key == Const.InvariantCultureCode)
            {
                continue;
            }

            if (sb.Length > 1)
            {
                sb.Append(", ");
            }

            sb.Append($"{pair.Key}=\"{Regex.Escape(pair.Value)}\"");
        }

        sb.Append(')');
        return sb.ToString();
    }

    public bool HasVariant(string cultureCode)
    {
        if (cultureCode == Const.CzechOrSlovakPseudoCultureName)
        {
            return data.ContainsKey(Const.CzechCultureName) || data.ContainsKey(Const.SlovakCultureName);
        }

        return data.ContainsKey(cultureCode);
    }

    public bool HasVariant(CultureInfo culture)
    {
        return data.ContainsKey(culture.TwoLetterISOLanguageName);
    }

    public LocalizedString Trim()
    {
        var builder = ImmutableDictionary.CreateBuilder<string, string>();
        foreach (var (lang, value) in data)
        {
            var trimmedValue = value.Trim();
            if (!string.IsNullOrEmpty(trimmedValue))
            {
                builder[lang] = trimmedValue;
            }
        }

        return builder.Count > 0 ? builder.ToImmutable() : Empty;
    }

    public static LocalizedString Merge(LocalizedString? old, LocalizedString? @new)
    {
        var isOldEmpty = IsNullOrEmpty(old);
        var isNewEmpty = IsNullOrEmpty(@new);

        return !isOldEmpty && isNewEmpty ? old!
            : isOldEmpty && !isNewEmpty ? @new!
            : !isOldEmpty && !isNewEmpty ? old!.data.SetItems(@new!)
            : LocalizedString.Empty;
    }

    /// <summary>
    /// Generates value that can be used in <c>*InfoChanged</c> events.
    /// </summary>
    ///
    /// <remarks>
    /// Returns <c>null</c> if no change should be made or <paramref name="new"/>
    /// if it should override <paramref name="old"/>.
    /// </remarks>
    public static LocalizedString? MakeOverride(LocalizedString? old, LocalizedString? @new)
    {
        var isOldEmpty = IsNullOrEmpty(old);
        var isNewEmpty = IsNullOrEmpty(@new);

        if (old == @new)
        {
            return null;
        }

        return !isOldEmpty && isNewEmpty ? null
            : isOldEmpty && !isNewEmpty ? @new
            : !isOldEmpty && !isNewEmpty ? @new
            : null;
    }

    public static LocalizedString Format(LocalizedString format, params object?[] args)
    {
        var formatted = format.data.Select(p => new KeyValuePair<string, string>(p.Key, string.Format(p.Value, args)))
            .ToImmutableDictionary();
        return new LocalizedString(formatted);
    }

    public static LocalizedString Concat(params IReadOnlyList<LocalizedString> strings)
    {
        var builder = ImmutableDictionary.CreateBuilder<string, string>();
        var cultures = strings.SelectMany(s => s.Keys).Distinct();
        foreach (var culture in cultures)
        {
            var sb = new StringBuilder();
            foreach (var str in strings)
            {
                sb.Append(str[culture]);
            }

            builder[culture] = sb.ToString();
        }

        return new LocalizedString(builder.ToImmutable());
    }

    string IFormattable.ToString(string? _, IFormatProvider? formatProvider)
    {
        formatProvider ??= CultureInfo.InvariantCulture;
        if (formatProvider is not CultureInfo culture)
        {
            throw new ArgumentException("Format provider must be a CultureInfo.", nameof(formatProvider));
        }

        return this[culture];
    }
}

public class LocalizedStringJsonConverter : JsonConverter<LocalizedString>
{
    public override LocalizedString? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var dictionary = JsonSerializer.Deserialize<Dictionary<string, string>?>(ref reader, options);
        if (dictionary is null)
        {
            return null;
        }

        try
        {
            return LocalizedString.Create((IDictionary<string, string>)dictionary);
        }
        catch (ArgumentException e)
        {
            throw new JsonException(e.Message, e);
        }
    }

    public override void Write(Utf8JsonWriter writer, LocalizedString value, JsonSerializerOptions options)
    {
        JsonSerializer.Serialize(writer, value.GetRaw(), options);
    }
}
