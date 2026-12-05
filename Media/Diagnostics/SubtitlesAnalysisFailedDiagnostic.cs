namespace Kafe.Media.Diagnostics;

[StaticKafeType]
public sealed record SubtitlesAnalysisFailedDiagnostic(
    int StreamCount
) : IDiagnosticPayload
{
    public static string Moniker => "subtitles-analysis-failed";

    public static DiagnosticSeverity Severity => DiagnosticSeverity.Error;

    public static LocalizedString Title { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "Subtitle Analysis Failed"),
        (Const.CzechCulture, "Analýza titulků selhala")
    );

    public static LocalizedString MessageFormat { get; } = LocalizedString.Create(
        (
            Const.InvariantCulture,
            "Subtitle analysis requires exactly one subtitle stream, but {StreamCount} streams were found."
        ),
        (
            Const.CzechCulture,
            "Analýza titulků vyžaduje právě jeden titulkový proud, ale byly nalezeny {StreamCount} proudy."
        )
    );
}
