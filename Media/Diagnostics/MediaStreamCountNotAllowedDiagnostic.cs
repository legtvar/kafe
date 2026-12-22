namespace Kafe.Media.Diagnostics;

[StaticKafeType]
public record MediaStreamCountNotAllowedDiagnostic(
    string ShardName,
    Hrib ShardId,
    MediaStreamKind Kind,
    int Actual,
    int? Min,
    int? Max
) : IDiagnosticPayload
{
    public static string Moniker => "media-stream-count-not-allowed";

    public static DiagnosticSeverity Severity => DiagnosticSeverity.Error;

    public static LocalizedString Title { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "Invalid Media Stream Count"),
        (Const.CzechCulture, "Neplatný počet mediálních proudů"),
        (Const.SlovakCulture, "Neplatný počet mediálnych prúdov")
    );

    public static LocalizedString MessageFormat { get; } = LocalizedString.Create(
        (
            Const.InvariantCulture,
            "Shard '{ShardName}' contains {Actual} {Kind} streams, but it must contain between {Min} and {Max}."
        ),
        (
            Const.CzechCulture,
            "Střípek '{ShardName}' obsahuje {Actual} proudů typu {Kind}, ale musí jich obsahovat mezi {Min} a {Max}."
        ),
        (
            Const.SlovakCulture,
            "Čriepok '{ShardName}' obsahuje {Actual} prúdov typu {Kind}, ale musí ich obsahovať medzi {Min} a {Max}."
        )
    );
}
