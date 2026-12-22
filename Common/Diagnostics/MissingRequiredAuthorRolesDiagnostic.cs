using System.Collections.Immutable;

namespace Kafe.Diagnostics;

[StaticKafeType]
public sealed record MissingRequiredAuthorRolesDiagnostic(
    ImmutableArray<string> RequiredRoles,
    ImmutableArray<string> MissingRoles
) : IDiagnosticPayload
{
    public string MissingRoleList => string.Join(", ", MissingRoles);

    public static string Moniker => "missing-required-author-roles";

    public static DiagnosticSeverity Severity => DiagnosticSeverity.Error;

    public static LocalizedString Title { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "Missing Required Author Roles"),
        (Const.CzechCulture, "Chybí povinné role autorů"),
        (Const.SlovakCulture, "Chýbajú povinné role autorov")
    );

    public static LocalizedString MessageFormat { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "The authors are missing these required roles: {MissingRoleList}."),
        (Const.CzechCulture, "Autorům chybí tyto povinné role: {MissingRoleList}."),
        (Const.SlovakCulture, "Autorom chýbajú tieto povinné role: {MissingRoleList}.")
    );
}
