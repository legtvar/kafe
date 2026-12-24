namespace Kafe.Diagnostics;

[StaticKafeType]
public record StringTooShortDiagnostic(
    LocalizedString Value,
    int MinLength,
    string? Language
) : IDiagnosticPayload
{
    public static string Moniker => "string-too-short";
    public static DiagnosticSeverity Severity => DiagnosticSeverity.Error;

    public static LocalizedString Title { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "String Too Short"),
        (Const.CzechCulture, "Příliš krátký řetězec"),
        (Const.SlovakCulture, "Príliš krátky reťazec")
    );

    public static LocalizedString MessageFormat { get; } = LocalizedString.Create(
        (
            Const.InvariantCulture,
            "String '{Value}'{Language: in language '{}'|} is too short. "
                + "Minimum required length is {MinLength} characters (inclusive)."
        ),
        (
            Const.CzechCulture,
            "Řetězec '{Value}'{Language: v jazyce '{}'|} je příliš krátký. "
                + "Jeho minimální povolená délka je {MinLength} znaků (včetně)."
        ),
        (
            Const.SlovakCulture,
            "Reťazec '{Value}'{Language: v jazyku '{}'|} je príliš krátky. "
                + "Jeho minimálna povolená dĺžka je {MinLength} znakov (vrátane)."
        )
    );
}
