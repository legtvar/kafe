using System;

namespace Kafe.Media.Diagnostics;

[StaticKafeType]
public record MediaTooShortDiagnostic(
    string ShardName,
    Hrib ShardId,
    string Variant,
    TimeSpan MinDuration
) : IDiagnosticPayload
{
    public static string Moniker => "media-too-short";
    public static DiagnosticSeverity Severity => DiagnosticSeverity.Error;

    public static LocalizedString Title { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "Media Too Short"),
        (Const.CzechCulture, "Příliš krátké médium"),
        (Const.SlovakCulture, "Príliš krátke médium")
    );

    public static LocalizedString MessageFormat { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "Shard '{ShardName}' is too short. Minimum required duration is '{MinDuration:c}'."),
        (Const.CzechCulture, "Střípek '{ShardName}' je příliš krátký. Minimální požadovaná délka je '{MinDuration:c}'."),
        (Const.SlovakCulture, "Čriepok '{ShardName}' je príliš krátky. Minimálna požadovaná dĺžka je '{MinDuration:c}'.")
    );
}
