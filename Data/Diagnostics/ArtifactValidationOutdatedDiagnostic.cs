namespace Kafe.Data.Diagnostics;

[StaticKafeType]
public sealed record ArtifactValidationOutdatedDiagnostic(
    Hrib ArtifactId
) : IDiagnosticPayload
{
    public static string Moniker => "artifact-validation-outdated";

    public static DiagnosticSeverity Severity => DiagnosticSeverity.Warning;

    public static LocalizedString Title { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "Artifact Validation is Outdated"),
        (Const.CzechCulture, "Kontrola artefaktu je zastaralá"),
        (Const.SlovakCulture, "Kontrola artefaktu je zastaralá")
    );

    public static LocalizedString MessageFormat { get; } = LocalizedString.Create(
        (Const.InvariantCulture,
            "Validation results for artifact '{ArtifactId}' may not be up to date. They will be eventually automatically updated."),
        (Const.CzechCulture,
            "Výsledky kontroly artefaktu '{ArtifactId}' nemusí být aktuální. Budou dříve či později automaticky aktualizovány."),
        (Const.SlovakCulture,
            "Výsledky kontroly artefaktu '{ArtifactId}' nemusia byť aktuálne. Budou skôr či neskôr automaticky aktualizované.")
    );
}
