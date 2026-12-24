namespace Kafe.Diagnostics;

[StaticKafeType]
public record ShardTooLargeDiagnostic(
    string ShardName,
    Hrib ShardId,
    long MaxLength,
    string? Variant = null
) : IDiagnosticPayload
{
    public static string Moniker => "shard-too-large";
    public static DiagnosticSeverity Severity => DiagnosticSeverity.Error;

    public static LocalizedString Title { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "Shard Too Large"),
        (Const.CzechCulture, "Příliš velký střípek"),
        (Const.SlovakCulture, "Príliš veľký čriepok")
    );

    public static LocalizedString MessageFormat { get; } = LocalizedString.Create(
        (
            Const.InvariantCulture,
            "Shard '{ShardName}' is too large. Its maximum allowed file length is {MaxLength:FS F2}."
        ),
        (
            Const.CzechCulture,
            "Střípek '{ShardName}' je příliš velký. Jeho maximální povolená velikost na disku je {MaxLength:FS F2}."
        ),
        (
            Const.SlovakCulture,
            "Čriepok '{ShardName}' je príliš veľký. Jeho maximálna povolená veľkosť na disku je {MaxLength:FS F2}."
        )
    );
}
