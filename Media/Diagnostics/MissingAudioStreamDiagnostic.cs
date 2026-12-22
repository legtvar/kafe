using System;

namespace Kafe.Media.Diagnostics;

[StaticKafeType]
public record MissingAudioStreamDiagnostic(
    string ShardName,
    Hrib ShardId,
    string? Variant,
    int StreamIndex
) : IDiagnosticPayload
{
    public static string Moniker => "missing-audio-stream";
    public static DiagnosticSeverity Severity => DiagnosticSeverity.Error;

    public static LocalizedString Title { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "Missing a Required Audio Stream"),
        (Const.CzechCulture, "Povinný audio proud chybí"),
        (Const.SlovakCulture, "Povinný audio prúd chýba")
    );

    public static LocalizedString MessageFormat { get; } = LocalizedString.Create(
        (
            Const.InvariantCulture,
            "Audio stream #{StreamIndex} of shard '{ShardName}' is required, but it is missing."
        ),
        (
            Const.CzechCulture,
            "Audio proud #{StreamIndex} střípku '{ShardName}' je povinný, ale chybí."
        ),
        (
            Const.SlovakCulture,
            "Audio prúd #{StreamIndex} čriepka '{ShardName}' je povinný, ale chýba."
        )
    );
}
