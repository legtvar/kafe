using System;
using System.Globalization;

namespace Kafe;

public sealed class KafeTypeFormatter(KafeTypeRegistry typeRegistry) : IKafeFormatter
{
    public const string UniversalFormat = "U";

    public const string HumanReadableFormat = "h";

    public static readonly LocalizedString FallbackName = LocalizedString.Create(
        (Const.InvariantCulture, "object of type '{0}'"),
        (Const.CzechCulture, "objekt typu '{0}'")
    );

    public bool CanFormat(string? format, Type argType)
    {
        return argType == typeof(KafeType) && format == HumanReadableFormat;
    }

    public string Format(string? format, object? arg, IFormatProvider? formatProvider)
    {
        if (arg is not KafeType kafeType)
        {
            throw new ArgumentException($"Expected a {nameof(KafeType)} value.", nameof(arg));
        }

        var culture = formatProvider switch
        {
            AggregateFormatProvider { Base: CultureInfo aggregateCulture } => aggregateCulture,
            CultureInfo directCulture => directCulture,
            _ => Const.InvariantCulture
        };

        return typeRegistry.GetTypeTitle(kafeType, culture);
    }
}
