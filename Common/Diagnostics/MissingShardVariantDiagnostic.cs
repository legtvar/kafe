
namespace Kafe.Diagnostics;

[StaticKafeType]
public record MissingShardVariantDiagnostic(
    string ShardName,
    Hrib ShardId,
    string Variant
) : IDiagnosticPayload
{
    public static string Moniker => "missing-shard-variant";

    public static DiagnosticSeverity Severity => DiagnosticSeverity.Error;

    public static LocalizedString Title { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "Missing Shard Variant"),
        (Const.CzechCulture, "Chybí varianta střípku"),
        (Const.SlovakCulture, "Chýba varianta čriepka")
    );

    public static LocalizedString MessageFormat { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "Shard '{ShardName}' is missing the '{Variant}' variant. It may be corrupted."),
        (
            Const.CzechCulture,
            "Střípek '{ShardName}' neobsahuje požadovanou variantu '{Variant}'. "
                + "Toto může znamenat, že střípek je poškozen."
        ),
        (
            Const.SlovakCulture,
            "Čriepok '{ShardName}' neobsahuje požadovanú variantu '{Variant}'. "
                + "To môže znamenať, že čriepok je poškodený."
        )
    );
}
