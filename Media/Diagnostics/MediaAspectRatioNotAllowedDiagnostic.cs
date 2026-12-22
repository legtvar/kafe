namespace Kafe.Media.Diagnostics;

[StaticKafeType]
public record MediaAspectRatioNotAllowedDiagnostic(
    string ShardName,
    Hrib ShardId,
    double AspectRatio,
    string? Min,
    string? Max
) : IDiagnosticPayload
{
    public static string Moniker => "media-aspect-ratio-not-allowed";

    public static DiagnosticSeverity Severity => DiagnosticSeverity.Error;

    public static LocalizedString Title { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "Media Aspect Ratio Not Allowed"),
        (Const.CzechCulture, "Nepovolený poměr stran média"),
        (Const.SlovakCulture, "Nepovolený pomer strán média")
    );

    public static LocalizedString MessageFormat { get; } = LocalizedString.Create(
        (
            Const.InvariantCulture,
            "Shard '{ShardName}' has aspect ratio {AspectRatio}, but it must be between {Min} and {Max}."
        ),
        (
            Const.CzechCulture,
            "Střípek '{ShardName}' má poměr stran {AspectRatio}, ale musí být mezi {Min} a {Max}."
        ),
        (
            Const.SlovakCulture,
            "Čriepok '{ShardName}' má pomer strán {AspectRatio}, ale musí byť medzi {Min} a {Max}."
        )
    );
}
