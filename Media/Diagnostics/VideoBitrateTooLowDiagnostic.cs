using System;

namespace Kafe.Media.Diagnostics;

[StaticKafeType]
public record VideoBitrateTooLowDiagnostic(
    string ShardName,
    Hrib ShardId,
    string? Variant,
    int StreamIndex,
    long Bitrate,
    long Min
) : IDiagnosticPayload
{
    public static string Moniker => "video-bitrate-too-low";
    public static DiagnosticSeverity Severity => DiagnosticSeverity.Error;

    public static LocalizedString Title { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "Video Bitrate Too Low"),
        (Const.CzechCulture, "Video má příliš nízký bitrate"),
        (Const.SlovakCulture, "Video má príliš nízky bitrate")
    );

    public static LocalizedString MessageFormat { get; } = LocalizedString.Create(
        (
            Const.InvariantCulture,
            "The bitrate of video stream #{StreamIndex} of '{ShardName}' is too low. "
                + "It is {Bitrate:bps} but the minimum required video bitrate is {Min:bps}."
        ),
        (
            Const.CzechCulture,
            "Bitrate video proudu #{StreamIndex} střípku '{ShardName}' je příliš nízký. "
                + "Je roven {Bitrate:bps}, ale minimální požadovaný video bitrate je {Min:bps}."
        ),
        (
            Const.SlovakCulture,
            "Bitrate video prúdu #{StreamIndex} čriepka '{ShardName}' je príliš nízky. "
                + "Je roven {Bitrate:bps}, ale minimálny požadovaný video bitrate je {Min:bps}."
        )
    );
}
