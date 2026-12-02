namespace Kafe.Core.Diagnostics;

[StaticKafeType]
public record InvalidArrayLengthDiagnostic(
    int Actual,
    int? Min,
    int? Max
) : IDiagnosticPayload
{
    public static string Moniker => "invalid-array-length";

    public static DiagnosticSeverity Severity => DiagnosticSeverity.Error;

    public static LocalizedString Title { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "Invalid Array Length"),
        (Const.CzechCulture, "Neplatná délka pole")
    );

    public static LocalizedString MessageFormat { get; } = LocalizedString.Create(
        (
            Const.InvariantCulture,
            "The array contains {Actual} items, but it must contain between {Min} and {Max} items."
        ),
        (
            Const.CzechCulture,
            "Pole obsahuje {Actual} prvků, ale musí obsahovat mezi {Min} a {Max} prvky."
        )
    );
}
