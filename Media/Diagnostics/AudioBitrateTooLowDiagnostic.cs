using System;

namespace Kafe.Media.Diagnostics;

[StaticKafeType]
public record AudioBitrateTooLowDiagnostic(
    string ShardName,
    Hrib ShardId,
    string? Variant,
    int StreamIndex,
    long Bitrate,
    long Min
) : IDiagnosticPayload
{
    public static string Moniker => "audio-bitrate-too-low";
    public static DiagnosticSeverity Severity => DiagnosticSeverity.Error;

    public static LocalizedString Title { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "Audio Bitrate Too Low"),
        (Const.CzechCulture, "Audio má příliš nízký bitrate"),
        (Const.SlovakCulture, "Audio má príliš nízky bitrate")
    );

    public static LocalizedString MessageFormat { get; } = LocalizedString.Create(
        (
            Const.InvariantCulture,
            "The bitrate of audio stream #{StreamIndex} of '{ShardName}' is too low. "
                + "It is {Bitrate:bps} but the minimum required audio bitrate is {Min:bps}."
        ),
        (
            Const.CzechCulture,
            "Bitrate audio proudu #{StreamIndex} střípku '{ShardName}' je příliš nízký. "
                + "Je roven {Bitrate:bps}, ale minimální požadovaný bitrate audia je {Min:bps}."
        ),
        (
            Const.SlovakCulture,
            "Bitrate audio prúdu #{StreamIndex} čriepka '{ShardName}' je príliš nízky. "
                + "Je roven {Bitrate:bps}, ale minimálny požadovaný bitrate audia je {Min:bps}."
        )
    );
}
