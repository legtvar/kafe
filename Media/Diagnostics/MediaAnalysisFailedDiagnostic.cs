namespace Kafe.Media.Diagnostics;

[StaticKafeType]
public sealed record MediaAnalysisFailedDiagnostic(
    string? ErrorMessage
) : IDiagnosticPayload
{
    public static string Moniker => "media-analysis-failed";

    public static DiagnosticSeverity Severity => DiagnosticSeverity.Error;

    public static LocalizedString Title { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "Media Analysis Failed"),
        (Const.CzechCulture, "Analýza média selhala"),
        (Const.SlovakCulture, "Analýza média zlyhala")
    );

    public static LocalizedString MessageFormat { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "Media analysis failed{ErrorMessage:: {ErrorMessage}|}"),
        (Const.CzechCulture, "Analýza média selhala{ErrorMessage:: {ErrorMessage}|}"),
        (Const.SlovakCulture, "Analýza média zlyhala{ErrorMessage:: {ErrorMessage}|}")
    );
}
