using System;

namespace Kafe.Diagnostics;

[StaticKafeType]
public record ShardAnalysisFailedDiagnostic(
    Type ShardType,
    Type? AnalyzerType,
    Diagnostic Inner
) : IDiagnosticPayload
{
    public static string Moniker => "shard-analysis-failed";

    public static DiagnosticSeverity Severity => DiagnosticSeverity.Error;

    public static LocalizedString Title { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "Shard Analysis Failed"),
        (Const.CzechCulture, "Analýza střípku selhala")
    );

    public static LocalizedString MessageFormat { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "The provided data cannot be analyzed as {ShardType:H}. "
            + "Could the file be corrupted?"),
        (Const.CzechCulture, "{ShardType:H} se nepodařilo zanalyzovat. Je možné, že je soubor poškozený?")
    );
}
