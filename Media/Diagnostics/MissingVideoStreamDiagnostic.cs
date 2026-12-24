using System;

namespace Kafe.Media.Diagnostics;

[StaticKafeType]
public record MissingVideoStreamDiagnostic(
    string ShardName,
    Hrib ShardId,
    string? Variant,
    int StreamIndex
) : IDiagnosticPayload
{
    public static string Moniker => "missing-video-stream";
    public static DiagnosticSeverity Severity => DiagnosticSeverity.Error;

    public static LocalizedString Title { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "Missing a Required Video Stream"),
        (Const.CzechCulture, "Povinný video proud chybí"),
        (Const.SlovakCulture, "Povinný video prúd chýba")
    );

    public static LocalizedString MessageFormat { get; } = LocalizedString.Create(
        (
            Const.InvariantCulture,
            "Video stream #{StreamIndex} of shard '{ShardName}' is required, but it is missing."
        ),
        (
            Const.CzechCulture,
            "Video proud #{StreamIndex} střípku '{ShardName}' je povinný, ale chybí."
        ),
        (
            Const.SlovakCulture,
            "Video prúd #{StreamIndex} čriepka '{ShardName}' je povinný, ale chýba."
        )
    );
}
