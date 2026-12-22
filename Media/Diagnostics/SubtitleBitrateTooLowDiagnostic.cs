using System;

namespace Kafe.Media.Diagnostics;

[StaticKafeType]
public record SubtitleBitrateTooLowDiagnostic(
    string ShardName,
    Hrib ShardId,
    string? Variant,
    int StreamIndex,
    long Bitrate,
    long Min
) : IDiagnosticPayload
{
    public static string Moniker => "subtitle-bitrate-too-low";
    public static DiagnosticSeverity Severity => DiagnosticSeverity.Error;

    public static LocalizedString Title { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "Subtitles Bitrate Too Low"),
        (Const.CzechCulture, "Titulky mají příliš nízký bitrate"),
        (Const.SlovakCulture, "Titulky majú príliš nízky bitrate")
    );

    public static LocalizedString MessageFormat { get; } = LocalizedString.Create(
        (
            Const.InvariantCulture,
            "The bitrate of subtitles stream #{StreamIndex} of '{ShardName}' is too low. "
                + "It is {Bitrate:bps} but the minimum required subtitles bitrate is {Min:bps}."
        ),
        (
            Const.CzechCulture,
            "Bitrate titulkového proudu #{StreamIndex} střípku '{ShardName}' je příliš nízký. "
                + "Je roven {Bitrate:bps}, ale minimální požadovaný bitrate titulků je {Min:bps}."
        ),
        (
            Const.SlovakCulture,
            "Bitrate titulkového prúdu #{StreamIndex} čriepka '{ShardName}' je príliš nízky. "
                + "Je roven {Bitrate:bps}, ale minimálny požadovaný bitrate titulkov je {Min:bps}."
        )
    );
}
