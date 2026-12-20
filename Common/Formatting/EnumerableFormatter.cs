using System;
using System.Collections;
using System.Linq;

namespace Kafe;

public sealed class EnumerableFormatter : IKafeFormatter
{
    public bool CanFormat(string? format, Type argType)
    {
        return argType != typeof(string)
            && !typeof(IFormattable).IsAssignableFrom(argType)
            && typeof(IEnumerable).IsAssignableFrom(argType);
    }

    public string Format(string? format, object? arg, IFormatProvider? formatProvider)
    {
        if (arg is not IEnumerable sequence)
        {
            throw new ArgumentException("Expected an enumerable value.", nameof(arg));
        }

        return string.Join(", ", sequence.Cast<object?>().Select(item =>
        {
            if (item is null)
            {
                return string.Empty;
            }
            if (formatProvider is ICustomFormatter customFormatter)
            {
                return customFormatter.Format(format, item, formatProvider);
            }
            return item is IFormattable formattable
                ? formattable.ToString(format, formatProvider)
                : item.ToString() ?? string.Empty;
        }));
    }
}
