namespace Kafe.Mate.Diagnostics;

[StaticKafeType]
public sealed record MissingPigeonsTestResultDiagnostic : IDiagnosticPayload
{
    public static string Moniker => "missing-pigeons-test-result";

    public static DiagnosticSeverity Severity => DiagnosticSeverity.Error;

    public static LocalizedString Title { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "Missing PIGEOnS Test Result"),
        (Const.CzechCulture, "Chybí výsledek PIGEOnS testu"),
        (Const.SlovakCulture, "Chýba výsledok PIGEOnS testu")
    );

    public static LocalizedString MessageFormat { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "No PIGEOnS test result could be found."),
        (Const.CzechCulture, "Výsledek PIGEOnS testu nebyl nalezen."),
        (Const.SlovakCulture, "Výsledok PIGEOnS testu sa nenašiel.")
    );
}
