namespace Kafe.Diagnostics;

[StaticKafeType]
public sealed record AuthorHasNoRolesDiagnostic(
    AuthorReference Author
) : IDiagnosticPayload
{
    public string AuthorDisplayName => Author.Name ?? Author.AuthorId?.ToString() ?? string.Empty;

    public static string Moniker => "author-has-no-roles";

    public static DiagnosticSeverity Severity => DiagnosticSeverity.Error;

    public static LocalizedString Title { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "Author Has No Roles"),
        (Const.CzechCulture, "Autor nemá žádné role"),
        (Const.SlovakCulture, "Autor nemá žiadne role")
    );

    public static LocalizedString MessageFormat { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "Author '{AuthorDisplayName}' has no assigned roles."),
        (Const.CzechCulture, "Autor '{AuthorDisplayName}' nemá přiřazené žádné role."),
        (Const.SlovakCulture, "Autor '{AuthorDisplayName}' nemá priradené žiadne role.")
    );
}
