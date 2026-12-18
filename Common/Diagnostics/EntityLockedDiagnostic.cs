using System;
using System.Collections.Immutable;

namespace Kafe.Diagnostics;

[StaticKafeType]
public record EntityLockedDiagnostic(
    Type EntityType,
    ImmutableArray<Hrib> Ids
) : IDiagnosticPayload
{
    public string IdList => string.Join(", ", Ids);

    public static string Moniker => "entity-locked";

    public static DiagnosticSeverity Severity => DiagnosticSeverity.Error;

    public static LocalizedString Title { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "Entity Locked"),
        (Const.CzechCulture, "Entita zamčena")
    );

    public static LocalizedString MessageFormat { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "{EntityType:h} cannot be modified for these IDs because they are locked: {IdList}."),
        (Const.CzechCulture, "{EntityType:h} nelze pro tato ID modifikovat, jelikož jsou zamčené: {IdList}.")
    );
}
