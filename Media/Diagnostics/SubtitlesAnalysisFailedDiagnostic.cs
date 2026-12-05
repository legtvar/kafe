namespace Kafe.Media.Diagnostics;

[StaticKafeType]
public sealed record SubtitlesAnalysisFailedDiagnostic(
    string Reason
) : IDiagnosticPayload
{
    public static string Moniker => "subtitles-analysis-failed";

    public static DiagnosticSeverity Severity => DiagnosticSeverity.Error;

    public static LocalizedString Title { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "Subtitle Analysis Failed"),
        (Const.CzechCulture, "Analýza titulků selhala")
    );

    public static LocalizedString MessageFormat { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "The subtitle file could not be analyzed. {Reason}"),
        (Const.CzechCulture, "Soubor s titulky se nepodařilo analyzovat. {Reason}")
    );
}
