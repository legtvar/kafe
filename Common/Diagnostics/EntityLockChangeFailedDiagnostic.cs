using System;

namespace Kafe.Diagnostics;

[StaticKafeType]
public record EntityLockChangeFailedDiagnostic(
    Type EntityType,
    Hrib EntityId,
    bool ShouldLock
) : IDiagnosticPayload
{
    public static string Moniker => "entity-lock-change-failed";

    public static DiagnosticSeverity Severity => DiagnosticSeverity.Error;

    public static LocalizedString Title { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "Entity Lock Change Failed"),
        (Const.CzechCulture, "Změna zámku entity selhala")
    );

    public static LocalizedString MessageFormat { get; } = LocalizedString.Create(
        (Const.InvariantCulture,
            $"The lock status of {{EntityType:h}} '{{EntityId}}' could not be changed. "
            + $"See '{{nameof(Diagnostic.Children)}}' for details."),
        (Const.CzechCulture,
            $"Stav zámku entity {{EntityType:h}} '{{EntityId}}' se nepodařilo změnit. "
            + $"Podrobnosti naleznete v '{{nameof(Diagnostic.Children)}}'.")
    );
}
