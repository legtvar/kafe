namespace Kafe.Data.Diagnostics;

[StaticKafeType]
public sealed record ArtifactNotValidatedDiagnostic(
    Hrib ArtifactId
) : IDiagnosticPayload
{
    public static string Moniker => "artifact-not-validated";

    public static DiagnosticSeverity Severity => DiagnosticSeverity.Warning;

    public static LocalizedString Title { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "Artifact Not Validated Yet"),
        (Const.CzechCulture, "Artefakt ještě nebyl validován"),
        (Const.SlovakCulture, "Artefakt ešte nebol validovaný")
    );

    public static LocalizedString MessageFormat { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "Artifact '{ArtifactId}' has not been validated yet."),
        (Const.CzechCulture, "Artefakt '{ArtifactId}' ještě nebyl validován."),
        (Const.SlovakCulture, "Artefakt '{ArtifactId}' ešte nebol validovaný.")
    );
}
