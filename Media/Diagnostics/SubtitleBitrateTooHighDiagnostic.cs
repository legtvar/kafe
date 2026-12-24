using System;

namespace Kafe.Media.Diagnostics;

[StaticKafeType]
public record SubtitleBitrateTooHighDiagnostic(
    string ShardName,
    Hrib ShardId,
    string? Variant,
    int StreamIndex,
    long Bitrate,
    long Max
) : IDiagnosticPayload
{
    public static string Moniker => "subtitle-bitrate-too-high";
    public static DiagnosticSeverity Severity => DiagnosticSeverity.Error;

    public static LocalizedString Title { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "Subtitles Bitrate Too High"),
        (Const.CzechCulture, "Titulky mají příliš vysoký bitrate"),
        (Const.SlovakCulture, "Titulky majú príliš vysoký bitrate")
    );

    public static LocalizedString MessageFormat { get; } = LocalizedString.Create(
        (
            Const.InvariantCulture,
            "The bitrate of subtitles stream #{StreamIndex} of '{ShardName}' is too high. "
                + "It is {Bitrate:bps} but the maximum allowed subtitles bitrate is {Max:bps}."
        ),
        (
            Const.CzechCulture,
            "Bitrate titulkového proudu #{StreamIndex} střípku '{ShardName}' je příliš vysoký. "
                + "Je roven {Bitrate:bps}, ale maximální povolený bitrate titulků je {Max:bps}."
        ),
        (
            Const.SlovakCulture,
            "Bitrate titulkového prúdu #{StreamIndex} čriepka '{ShardName}' je príliš vysoký. "
                + "Je roven {Bitrate:bps}, ale maximálny povolený bitrate titulkov je {Max:bps}."
        )
    );
}
