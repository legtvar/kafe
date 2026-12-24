using System;

namespace Kafe.Media.Diagnostics;

[StaticKafeType]
public record AudioBitrateTooHighDiagnostic(
    string ShardName,
    Hrib ShardId,
    string? Variant,
    int StreamIndex,
    long Bitrate,
    long Max
) : IDiagnosticPayload
{
    public static string Moniker => "audio-bitrate-too-high";
    public static DiagnosticSeverity Severity => DiagnosticSeverity.Error;

    public static LocalizedString Title { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "Audio Bitrate Too High"),
        (Const.CzechCulture, "Audio má příliš vysoký bitrate"),
        (Const.SlovakCulture, "Audio má príliš vysoký bitrate")
    );

    public static LocalizedString MessageFormat { get; } = LocalizedString.Create(
        (
            Const.InvariantCulture,
            "The bitrate of audio stream #{StreamIndex} of '{ShardName}' is too high. "
                + "It is {Bitrate:bps} but the maximum allowed audio bitrate is {Max:bps}."
        ),
        (
            Const.CzechCulture,
            "Bitrate Audio proudu #{StreamIndex} střípku '{ShardName}' je příliš vysoký. "
                + "Je roven {Bitrate:bps}, ale maximální povolený bitrate audia je {Max:bps}."
        ),
        (
            Const.SlovakCulture,
            "Bitrate audio prúdu #{StreamIndex} čriepka '{ShardName}' je príliš vysoký. "
                + "Je roven {Bitrate:bps}, ale maximálny povolený bitrate audia je {Max:bps}."
        )
    );
}
