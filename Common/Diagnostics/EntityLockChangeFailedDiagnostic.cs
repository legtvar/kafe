using System;
using System.Collections.Immutable;

namespace Kafe.Diagnostics;

[StaticKafeType]
public record EntityLockChangeFailedDiagnostic(
    Type EntityType,
    ImmutableArray<Hrib> Ids,
    bool ShouldLock
) : IDiagnosticPayload
{
    public string IdList => string.Join(", ", Ids);

    public static string Moniker => "entity-lock-change-failed";

    public static DiagnosticSeverity Severity => DiagnosticSeverity.Error;

    public static LocalizedString Title { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "Entity Lock Change Failed"),
        (Const.CzechCulture, "Změna zámku entity selhala"),
        (Const.SlovakCulture, "Zmena zámku entity zlyhala")
    );

    public static LocalizedString MessageFormat { get; } = LocalizedString.Create(
        (Const.InvariantCulture,
            $"The lock status of {{EntityType:h}} could not be changed for these IDs: {{IdList}}. "
            + $"See '{{nameof(Diagnostic.Children)}}' for details."),
        (Const.CzechCulture,
            $"Stav zámku entity {{EntityType:h}} se pro tato ID nepodařilo změnit: {{IdList}}. "
            + $"Podrobnosti naleznete v '{{nameof(Diagnostic.Children)}}'."),
        (Const.SlovakCulture,
            $"Stav zámku entity {{EntityType:h}} sa pre tieto ID nepodarilo zmeniť: {{IdList}}. "
            + $"Podrobnosti nájdete v '{{nameof(Diagnostic.Children)}}'.")
    );
}
