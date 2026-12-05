namespace Kafe.Media.Diagnostics;

[StaticKafeType]
public sealed record ImageAnalysisFailedDiagnostic : IDiagnosticPayload
{
    public static string Moniker => "image-analysis-failed";

    public static DiagnosticSeverity Severity => DiagnosticSeverity.Error;

    public static LocalizedString Title { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "Image Analysis Failed"),
        (Const.CzechCulture, "Analýza obrázku selhala")
    );

    public static LocalizedString MessageFormat { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "The image could not be analyzed. It may be corrupted or unsupported."),
        (Const.CzechCulture, "Obrázek se nepodařilo analyzovat. Může být poškozený nebo nepodporovaný.")
    );
}
