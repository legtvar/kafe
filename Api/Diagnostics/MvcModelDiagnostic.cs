namespace Kafe.Api.Diagnostics;

[StaticKafeType]
public record MvcModelDiagnostic(
    string Message
) : IDiagnosticPayload
{
    public static string Moniker => "mvc-model";

    public static DiagnosticSeverity Severity => DiagnosticSeverity.Error;

    public static LocalizedString Title { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "Model Diagnostic"),
        (Const.CzechCulture, "Chyba modelu"),
        (Const.SlovakCulture, "Chyba modelu")
    );

    public static LocalizedString MessageFormat { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "{Message}")
    );
}
