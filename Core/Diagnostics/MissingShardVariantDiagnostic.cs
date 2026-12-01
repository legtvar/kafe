
namespace Kafe.Core.Diagnostics;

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
        (Const.CzechCulture, "Chybí varianta střípku")
    );

    public static LocalizedString MessageFormat { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "Shard '{ShardName}' is missing the '{Variant}' variant. It may be corrupted."),
        (
            Const.CzechCulture,
            "Střípek '{ShardName}' neobsahuje požadovanou variantu '{Variant}'. "
                + "Toto může znamenat, že střípek je poškozen."
        )
    );
}
