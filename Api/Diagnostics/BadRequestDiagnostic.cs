namespace Kafe.Api.Diagnostics;

/// <summary>
/// A <see cref="Diagnostic"/>-land equivalent of a HTTP 400 (i.e., the client messed up the request).
/// </summary>
[StaticKafeType]
public record BadRequestDiagnostic : IDiagnosticPayload
{
    public static string Moniker => "bad-request";

    public static DiagnosticSeverity Severity => DiagnosticSeverity.Error;

    public static LocalizedString Title { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "Bad Request"),
        (Const.CzechCulture, "Chybný dotaz"),
        (Const.SlovakCulture, "Chybná žiadosť")
    );

    public static LocalizedString MessageFormat { get; } = LocalizedString.Create(
        (Const.InvariantCulture, $"The request contains errors. See '{nameof(Diagnostic.Children)}' for details."),
        (Const.CzechCulture, $"Dotaz obsahuje chyby. Pro podrobnosti nahlédněte do '{nameof(Diagnostic.Children)}'."),
        (Const.SlovakCulture, $"Žiadosť obsahuje chyby. Pre podrobnosti nahliadnite do '{nameof(Diagnostic.Children)}'.")
    );
}
