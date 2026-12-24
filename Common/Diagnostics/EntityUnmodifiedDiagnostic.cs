using System;
using System.Collections.Immutable;

namespace Kafe.Diagnostics;

[StaticKafeType]
public record EntityUnmodifiedDiagnostic(
    Type EntityType,
    ImmutableArray<Hrib> Ids
) : IDiagnosticPayload
{
    public string IdList => string.Join(", ", Ids);

    public static string Moniker => "entity-unmodified";

    public static DiagnosticSeverity Severity => DiagnosticSeverity.Warning;

    public static LocalizedString Title { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "Entity Unmodified"),
        (Const.CzechCulture, "Entita beze změny"),
        (Const.SlovakCulture, "Entita bez zmeny")
    );

    public static LocalizedString MessageFormat { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "{EntityType:h} was not modified for these IDs: {IdList}."),
        (Const.CzechCulture, "{EntityType:h} nebyl/a změněn/a pro tato ID: {IdList}."),
        (Const.SlovakCulture, "{EntityType:h} nebol/a zmenený/á pre tieto ID: {IdList}.")
    );
}
