using System;
using System.Collections.Immutable;

namespace Kafe.Data.Diagnostics;

[StaticKafeType]
public record EntityBusyDiagnostic(
    Type EntityType,
    ImmutableArray<Hrib> Ids
) : IDiagnosticPayload
{
    public string IdList => string.Join(", ", Ids);

    public static string Moniker => "entity-busy";

    public static DiagnosticSeverity Severity => DiagnosticSeverity.Error;

    public static LocalizedString Title { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "Entity Busy"),
        (Const.CzechCulture, "Entita zaneprázdněn"),
        (Const.SlovakCulture, "Entita zaneprázdnená")
    );

    public static LocalizedString MessageFormat { get; } = LocalizedString.Create(
        (Const.InvariantCulture,
            "Operations on {EntityType:h} could not be completed for these IDs because the entities are busy: {IdList}. Please try again."),
        (Const.CzechCulture,
            "Operace na {EntityType:h} nemohly být dokončeny pro tato ID, protože jsou entity aktuálně používány: {IdList}. Zkuste to prosím znovu."),
        (Const.SlovakCulture,
            "Operácie na {EntityType:h} nie bolo možné dokončiť pre tieto ID, pretože entity sú aktuálne používané: {IdList}. Skúste to prosím znova.")
    );
}
