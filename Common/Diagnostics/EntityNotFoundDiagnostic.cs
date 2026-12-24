using System;
using System.Collections.Immutable;

namespace Kafe.Diagnostics;

[StaticKafeType]
public record EntityNotFoundDiagnostic(
    Type EntityType,
    ImmutableArray<Hrib> Ids
) : IDiagnosticPayload
{
    public string IdList => string.Join(", ", Ids);

    public static string Moniker => "entity-not-found";

    public static DiagnosticSeverity Severity => DiagnosticSeverity.Error;

    public static LocalizedString Title { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "Entity Not Found"),
        (Const.CzechCulture, "Entita nenalezena"),
        (Const.SlovakCulture, "Entita nenájdená")
    );

    public static LocalizedString MessageFormat { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "{EntityType:h} could not be found for these IDs: {IdList}."),
        (Const.CzechCulture, "{EntityType:h} se pro tato ID nepodařilo nalézt: {IdList}."),
        (Const.SlovakCulture, "{EntityType:h} sa pre tieto ID nepodarilo nájsť: {IdList}.")
    );
}
