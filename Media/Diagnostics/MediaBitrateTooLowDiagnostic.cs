using System;

namespace Kafe.Media.Diagnostics;

[StaticKafeType]
public record MediaBitrateTooLowDiagnostic(
    string ShardName,
    Hrib ShardId,
    string? Variant,
    int Min
) : IDiagnosticPayload
{
    public static string Moniker => "media-bitrate-too-low";
    public static DiagnosticSeverity Severity => DiagnosticSeverity.Error;

    public static LocalizedString Title { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "Media Bitrate Too Low"),
        (Const.CzechCulture, "Médium má příliš nízký bitrate"),
        (Const.SlovakCulture, "Médium má príliš nízky bitrate")
    );

    public static LocalizedString MessageFormat { get; } = LocalizedString.Create(
        (
            Const.InvariantCulture,
            "The total bitrate of shard '{ShardName}' is too low. Minimum required bitrate is {Min:bps}."
        ),
        (
            Const.CzechCulture,
            "Celkový bitrate střípku '{ShardName}' je příliš nízký. Minimální požadovaný bitrate je {Min:bps}."
        ),
        (
            Const.SlovakCulture,
            "Celkový bitrate čriepka '{ShardName}' je príliš nízky. Minimálny požadovaný bitrate je {Min:bps}."
        )
    );
}
