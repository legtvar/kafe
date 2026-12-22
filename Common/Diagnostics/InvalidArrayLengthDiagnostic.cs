namespace Kafe.Diagnostics;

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
        (Const.CzechCulture, "Neplatná délka pole"),
        (Const.SlovakCulture, "Neplatná dĺžka poľa")
    );

    public static LocalizedString MessageFormat { get; } = LocalizedString.Create(
        (
            Const.InvariantCulture,
            "The array contains {Actual} items, but it must contain between {Min} and {Max} items."
        ),
        (
            Const.CzechCulture,
            "Pole obsahuje {Actual} prvků, ale musí obsahovat mezi {Min} a {Max} prvky."
        ),
        (
            Const.SlovakCulture,
            "Pole obsahuje {Actual} prvkov, ale musí obsahovať medzi {Min} a {Max} prvkami."
        )
    );
}
