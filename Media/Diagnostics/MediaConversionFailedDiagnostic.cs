using System;

namespace Kafe.Media.Diagnostics;

[StaticKafeType]
public record MediaConversionFailedDiagnostic(
    Type ShardType,
    Hrib ShardId,
    string Variant
) : IDiagnosticPayload
{
    public static string Moniker => "media-conversion-failed";

    public static DiagnosticSeverity Severity => DiagnosticSeverity.Error;

    public static LocalizedString Title { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "Media Conversion Failed"),
        (Const.CzechCulture, "Konverze média selhala"),
        (Const.SlovakCulture, "Konverzia média zlyhala")
    );

    public static LocalizedString MessageFormat { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "{ShardType:H} '{ShardId}' could not be converted to variant '{Variant}'."),
        (Const.CzechCulture, "{ShardType:H} '{ShardId}' se nepodařilo zkonvertovat s nastavením '{Variant}'."),
        (Const.SlovakCulture, "{ShardType:H} '{ShardId}' sa nepodarilo zkonvertovať s nastavením '{Variant}'.")
    );

    public string? Reason { get; init; }
}

