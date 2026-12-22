namespace Kafe;

public sealed record UninitializedErrDiagnostic : IDiagnosticPayload
{
    public static string Moniker => "uninitialized-err";

    public static DiagnosticSeverity Severity => DiagnosticSeverity.Error;

    public static LocalizedString Title { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "Uninitialized Result"),
        (Const.CzechCulture, "Neinicializovaný výsledek"),
        (Const.SlovakCulture, "Neinicializovaný výsledok")
    );

    public static LocalizedString MessageFormat { get; } = LocalizedString.Create(
        (
            Const.InvariantCulture,
            "An operation returned no value without specifying an error. "
                + "This usually indicates an uninitialized result."
        ),
        (
            Const.CzechCulture,
            "Operace nevrátila hodnotu a neurčila chybu. "
                + "Obvykle to znamená neinicializovaný výsledek."
        ),
        (
            Const.SlovakCulture,
            "Operácia nevrátila hodnotu a neurčila chybu. "
                + "Obvykle to znamená neinicializovaný výsledok."
        )
    );
}
