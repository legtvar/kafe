using System;
using System.Collections.Immutable;

namespace Kafe.Diagnostics;

[StaticKafeType]
public record EntityAlreadyExistsDiagnostic(
    Type EntityType,
    ImmutableArray<Hrib> Ids
) : IDiagnosticPayload
{
    public string IdList => string.Join(", ", Ids);

    public static string Moniker => "entity-already-exists";
    public static DiagnosticSeverity Severity => DiagnosticSeverity.Error;

    public static LocalizedString Title { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "Entity Already Exists"),
        (Const.CzechCulture, "Entita již existuje"),
        (Const.SlovakCulture, "Entita už existuje")
    );

    public static LocalizedString MessageFormat { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "{EntityType:H} with these IDs already exist: {IdList}."),
        (Const.CzechCulture, "{EntityType:H} s těmito ID již existují: {IdList}."),
        (Const.SlovakCulture, "{EntityType:H} s týmito ID už existujú: {IdList}.")
    );
}
