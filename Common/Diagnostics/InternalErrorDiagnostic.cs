using System;
using System.Text.Json.Serialization;

namespace Kafe;

public record InternalErrorDiagnostic(
    [property: JsonConverter(typeof(OneWayReflectionTypeJsonConverter))]
    Type ExceptionType,
    string ExceptionMessage
) : IDiagnosticPayload
{
    public static string Moniker => "internal-error";

    public static DiagnosticSeverity Severity => DiagnosticSeverity.Error;

    public static LocalizedString Title { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "Internal Error"),
        (Const.CzechCulture, "Interní chyba"),
        (Const.SlovakCulture, "Interná chyba")
    );

    public static LocalizedString MessageFormat { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "Something not-all-that-great happened... and it's our fault. [{ExceptionType}]"),
        (Const.CzechCulture, "„Máme tady jeden takový ošklivý, nepěkná věc“ ...a je to naše chyba. [{ExceptionType}]"),
        (Const.SlovakCulture, "„Máme tu jeden taký ošklivý, nepekná vec“ ...a je to naša chyba. [{ExceptionType}]")
    );
}
