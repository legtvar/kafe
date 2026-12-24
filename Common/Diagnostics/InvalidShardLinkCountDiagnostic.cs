namespace Kafe.Diagnostics;

[StaticKafeType]
public sealed record InvalidShardLinkCountDiagnostic(
    KafeType LinkType,
    int Actual,
    int? Min,
    int? Max
) : IDiagnosticPayload
{
    public static string Moniker => "invalid-shard-link-count";

    public static DiagnosticSeverity Severity => DiagnosticSeverity.Error;

    public static LocalizedString Title { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "Invalid Shard Link Count"),
        (Const.CzechCulture, "Neplatný počet odkazů mezi střípky"),
        (Const.SlovakCulture, "Neplatný počet odkazov medzi čriepkami")
    );

    public static LocalizedString MessageFormat { get; } = LocalizedString.Create(
        (
            Const.InvariantCulture,
            "The shard contains {Actual} links of type '{LinkType}', but it must contain between {Min} and {Max}."
        ),
        (
            Const.CzechCulture,
            "Střípek obsahuje {Actual} odkazů typu '{LinkType}', ale musí jich obsahovat mezi {Min} a {Max}."
        ),
        (
            Const.SlovakCulture,
            "Čriepok obsahuje {Actual} odkazov typu '{LinkType}', ale musí ich obsahovať medzi {Min} a {Max}."
        )
    );
}
