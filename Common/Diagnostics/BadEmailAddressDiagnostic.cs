namespace Kafe.Diagnostics;

[StaticKafeType]
public record BadEmailAddressDiagnostic(
    string Value
) : IDiagnosticPayload
{
    public static string Moniker => "bad-email-address";

    public static DiagnosticSeverity Severity => DiagnosticSeverity.Error;

    public static LocalizedString Title { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "Bad Email Address"),
        (Const.CzechCulture, "Neplatná emailová adresa"),
        (Const.SlovakCulture, "Neplatná emailová adresa")
    );

    public static LocalizedString MessageFormat { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "String '{Value}' is not a valid email address."),
        (Const.CzechCulture, "Řetězec '{Value}' není platnou emailovou adresou."),
        (Const.SlovakCulture, "Reťazec '{Value}' nie je platnou emailovou adresou.")
    );
}
