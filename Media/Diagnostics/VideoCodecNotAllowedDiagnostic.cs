using System.Collections.Immutable;

namespace Kafe.Media.Diagnostics;

[StaticKafeType]
public record VideoCodecNotAllowedDiagnostic(
    Hrib ShardId,
    string ShardName,
    string Codec,
    ImmutableArray<string> AllowedCodecs,
    int StreamIndex
) : IDiagnosticPayload
{
    public static string Moniker => "video-codec-not-allowed";

    public static DiagnosticSeverity Severity => DiagnosticSeverity.Error;

    public static LocalizedString Title { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "Video Codec Not Allowed"),
        (Const.CzechCulture, "Nepovolený video kodek"),
        (Const.SlovakCulture, "Nepovolený video kodek")
    );

    public static LocalizedString MessageFormat { get; } = LocalizedString.Create(
        (
            Const.InvariantCulture,
            "Video stream #{StreamIndex} of shard '{ShardName}' has the '{Codec}' video codec. "
                + "This codec is not allowed. Use one of the following video codecs instead: {AllowedCodecs}."
        ),
        (
            Const.CzechCulture,
            "Video proud #{StreamIndex} střípku '{ShardName}' má zakázaný video kodek '{Codec}'. "
                + "Použijte místo něj jeden z následujících video kodeků: {AllowedCodecs}."
        ),
        (
            Const.SlovakCulture,
            "Video prúd #{StreamIndex} čriepka '{ShardName}' má zakázaný video kodek '{Codec}'. "
                + "Použite namiesto neho jeden z nasledujúcich video kodekov: {AllowedCodecs}."
        )
    );
}
