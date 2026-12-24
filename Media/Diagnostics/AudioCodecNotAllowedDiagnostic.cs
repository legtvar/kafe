using System.Collections.Immutable;

namespace Kafe.Media.Diagnostics;

[StaticKafeType]
public record AudioCodecNotAllowedDiagnostic(
    Hrib ShardId,
    string ShardName,
    string Codec,
    ImmutableArray<string> AllowedCodecs,
    int StreamIndex
) : IDiagnosticPayload
{
    public static string Moniker => "audio-codec-not-allowed";

    public static DiagnosticSeverity Severity => DiagnosticSeverity.Error;

    public static LocalizedString Title { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "Audio Codec Not Allowed"),
        (Const.CzechCulture, "Nepovolený audio kodek"),
        (Const.SlovakCulture, "Nepovolený audio kodek")
    );

    public static LocalizedString MessageFormat { get; } = LocalizedString.Create(
        (
            Const.InvariantCulture,
            "Audio stream #{StreamIndex} of shard '{ShardName}' has the '{Codec}' audio codec. "
                + "This codec is not allowed. Use one of the following audio codecs instead: {AllowedCodecs}."
        ),
        (
            Const.CzechCulture,
            "Audio proud #{StreamIndex} střípku '{ShardName}' má zakázaný audio kodek '{Codec}'. "
                + "Použijte místo něj jeden z následujících audio kodeků: {AllowedCodecs}."
        ),
        (
            Const.SlovakCulture,
            "Audio prúd #{StreamIndex} čriepka '{ShardName}' má zakázaný audio kodek '{Codec}'. "
                + "Použite namiesto neho jeden z nasledujúcich audio kodekov: {AllowedCodecs}."
        )
    );
}
