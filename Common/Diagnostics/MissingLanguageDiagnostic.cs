using System.Collections.Immutable;

namespace Kafe.Diagnostics;

[StaticKafeType]
public sealed record MissingLanguageDiagnostic(
    ImmutableArray<string> Languages
) : IDiagnosticPayload
{
    public string LanguageList => string.Join(" or ", Languages);

    public static string Moniker => "missing-language";

    public static DiagnosticSeverity Severity => DiagnosticSeverity.Error;

    public static LocalizedString Title { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "Missing Required Language"),
        (Const.CzechCulture, "Chybí povinný jazyk"),
        (Const.SlovakCulture, "Chýba povinný jazyk")
    );

    public static LocalizedString MessageFormat { get; } = LocalizedString.Create(
        (
            Const.InvariantCulture,
            "A non-empty translation in at least one of these languages is required: {LanguageList}."
        ),
        (
            Const.CzechCulture,
            "Je vyžadován neprázdný překlad alespoň v jednom z těchto jazyků: {LanguageList}."
        ),
        (
            Const.SlovakCulture,
            "Je vyžadovaný neprázdny preklad aspoň v jednom z týchto jazykov: {LanguageList}."
        )
    );
}
