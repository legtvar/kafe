namespace Kafe.Data.Diagnostics;

[StaticKafeType]
public record PermissionRedirectedEntityDiagnostic(
    Hrib EntityId,
    Hrib TargetId
) : IDiagnosticPayload
{
    public static string Moniker => "permission-redirected-entity";

    public static DiagnosticSeverity Severity => DiagnosticSeverity.Error;

    public static LocalizedString Title { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "Permissions Are Managed Elsewhere"),
        (Const.CzechCulture, "Oprávnění se spravují jinde")
    );

    public static LocalizedString MessageFormat { get; } = LocalizedString.Create(
        (Const.InvariantCulture,
            "Permissions for entity '{EntityId}' cannot be changed directly. Edit permissions for '{TargetId}' instead."),
        (Const.CzechCulture,
            "Oprávnění entity '{EntityId}' nelze měnit přímo. Místo toho upravte oprávnění entity '{TargetId}'.")
    );
}
