using System;

namespace Kafe.Diagnostics;

[StaticKafeType]
public record ShardAnalysisFailedDiagnostic(
    Type ShardType,
    Type? AnalyzerType
) : IDiagnosticPayload
{
    public static string Moniker => "shard-analysis-failed";

    public static DiagnosticSeverity Severity => DiagnosticSeverity.Error;

    public static LocalizedString Title { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "Shard Analysis Failed"),
        (Const.CzechCulture, "Analýza střípku selhala"),
        (Const.SlovakCulture, "Analýza čriepka zlyhala")
    );

    public static LocalizedString MessageFormat { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "The provided data cannot be analyzed as {ShardType:H}. "
            + "Could the file be corrupted?"),
        (Const.CzechCulture, "{ShardType:H} se nepodařilo zanalyzovat. Je možné, že je soubor poškozený?"),
        (Const.SlovakCulture, "{ShardType:H} sa nepodarilo zanalyzovať. Je možné, že je súbor poškodený?")
    );
}
