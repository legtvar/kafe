namespace Kafe.Diagnostics;

[StaticKafeType]
public sealed record LanguageNotAllowedDiagnostic(
    string Language
) : IDiagnosticPayload
{
    public static string Moniker => "language-not-allowed";

    public static DiagnosticSeverity Severity => DiagnosticSeverity.Error;

    public static LocalizedString Title { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "Language Not Allowed"),
        (Const.CzechCulture, "Nepovolený jazyk"),
        (Const.SlovakCulture, "Nepovolený jazyk")
    );

    public static LocalizedString MessageFormat { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "The '{Language}' language is not allowed."),
        (Const.CzechCulture, "Jazyk '{Language}' není povolen."),
        (Const.SlovakCulture, "Jazyk '{Language}' nie je povolený.")
    );
}
