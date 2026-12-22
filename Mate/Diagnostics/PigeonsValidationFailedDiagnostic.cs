namespace Kafe.Mate.Diagnostics;

[StaticKafeType]
public record PigeonsValidationFailedDiagnostic : IDiagnosticPayload
{
    public static string Moniker => "pigeons-validation-failed";

    public static DiagnosticSeverity Severity => DiagnosticSeverity.Error;

    public static LocalizedString Title { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "PIGEOnS Validation Failed"),
        (Const.CzechCulture, "Validace PIGEOnS selhala"),
        (Const.SlovakCulture, "Validácia PIGEOnS zlyhala")
    );

    public static LocalizedString MessageFormat { get; } = LocalizedString.Create(
        (Const.InvariantCulture,
            $"PIGEOnS validation reported one or more problems. See '{nameof(Diagnostic.Children)}' for details."),
        (Const.CzechCulture,
            $"Validace PIGEOnS nahlásila jeden nebo více problémů. "
            + $"Podrobnosti naleznete v '{nameof(Diagnostic.Children)}'."),
        (Const.SlovakCulture,
            $"Validácia PIGEOnS nahlásila jeden alebo viac problémov. "
            + $"Podrobnosti nájdete v '{nameof(Diagnostic.Children)}'.")
    );
}
