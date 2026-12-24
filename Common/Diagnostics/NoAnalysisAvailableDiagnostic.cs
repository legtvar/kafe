using System;

namespace Kafe.Diagnostics;

[StaticKafeType]
public sealed record NoAnalysisAvailableDiagnostic(
    Type ShardType,
    Type? AnalyzerType
) : IDiagnosticPayload
{
    public static string Moniker => "no-analysis-available";

    public static DiagnosticSeverity Severity => DiagnosticSeverity.Error;

    public static LocalizedString Title { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "No Analysis Available"),
        (Const.CzechCulture, "Analýza není k dispozici"),
        (Const.SlovakCulture, "Analýza nie je k dispozícii")
    );

    public static LocalizedString MessageFormat { get; } = LocalizedString.Create(
        (
            Const.InvariantCulture,
            "No analyzer produced a result for {ShardType:H}, and no analysis error is available."
        ),
        (
            Const.CzechCulture,
            "Žádný analyzátor neposkytl výsledek pro {ShardType:H} ani chybové hlášení."
        ),
        (
            Const.SlovakCulture,
            "Žiadny analyzátor neposkytol výsledok pre {ShardType:H} ani chybové hlásenie."
        )
    );
}
