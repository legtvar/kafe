using System;
using System.Collections.Immutable;

namespace Kafe.Diagnostics;

[StaticKafeType]
public record EntityNotCreatedDiagnostic(
    Type EntityType,
    ImmutableArray<Hrib> Ids
) : IDiagnosticPayload
{
    public string IdList => string.Join(", ", Ids);

    public static string Moniker => "entity-not-created";

    public static DiagnosticSeverity Severity => DiagnosticSeverity.Error;

    public static LocalizedString Title { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "Entity Not Created Yet"),
        (Const.CzechCulture, "Entita zatím nevytvořena"),
        (Const.SlovakCulture, "Entita zatiaľ nevytvorená")
    );

    public static LocalizedString MessageFormat { get; } = LocalizedString.Create(
        (Const.InvariantCulture,
            "{EntityType:h} could not be found for these IDs because they have not been created yet: {IdList}."),
        (Const.CzechCulture,
            "{EntityType:h} se pro tato ID nepodařilo nalézt, protože zatím neexistují: {IdList}."),
        (Const.SlovakCulture,
            "{EntityType:h} sa pre tieto ID nepodarilo nájsť, pretože zatiaľ neexistujú: {IdList}.")
    );
}
