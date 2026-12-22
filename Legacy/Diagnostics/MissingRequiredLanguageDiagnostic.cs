namespace Kafe.Legacy.Diagnostics;

[StaticKafeType]
public sealed record MissingRequiredLanguageDiagnostic(string RequiredCulture) : IDiagnosticPayload
{
    public static string Moniker => "missing-required-language";

    public static DiagnosticSeverity Severity => DiagnosticSeverity.Error;

    public static LocalizedString Title { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "Missing Required Language"),
        (Const.CzechCulture, "Chybí povinný jazyk"),
        (Const.SlovakCulture, "Chýba povinný jazyk")
    );

    public static LocalizedString MessageFormat { get; } = LocalizedString.Create(
        (
            Const.InvariantCulture,
            "A non-empty translation for the '{RequiredCulture}' culture is required."
        ),
        (
            Const.CzechCulture,
            "Překlad pro jazyk '{RequiredCulture}' je povinný."
        ),
        (
            Const.SlovakCulture,
            "Preklad pre jazyk '{RequiredCulture}' je povinný."
        )
    );
}
