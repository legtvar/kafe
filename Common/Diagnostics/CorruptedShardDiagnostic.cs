
namespace Kafe.Diagnostics;

[StaticKafeType]
public record CorruptedShardDiagnostic(
    string ShardName,
    Hrib ShardId,
    string? Variant = null
) : IDiagnosticPayload
{
    public static string Moniker => "corrupted-shard";

    public static DiagnosticSeverity Severity => DiagnosticSeverity.Error;

    public static LocalizedString Title { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "Corrupted Shard"),
        (Const.CzechCulture, "Poškozený střípek"),
        (Const.SlovakCulture, "Poškodený čriepok")
    );

    public static LocalizedString MessageFormat { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "Shard '{ShardName}' is corrupted."),
        (Const.CzechCulture, "Střípek '{ShardName}' je poškozený."),
        (Const.SlovakCulture, "Čriepok '{ShardName}' je poškodený.")
    );
}
