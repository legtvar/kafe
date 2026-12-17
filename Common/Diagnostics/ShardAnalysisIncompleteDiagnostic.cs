using System;

namespace Kafe.Diagnostics;

[StaticKafeType]
public record ShardAnalysisIncompleteDiagnostic(
    Type ShardType
) : IDiagnosticPayload
{
    public static string Moniker => "shard-analysis-incomplete";

    public static DiagnosticSeverity Severity => DiagnosticSeverity.Error;

    public static LocalizedString Title { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "Shard Analysis Incomplete"),
        (Const.CzechCulture, "Neúplná analýza střípku")
    );

    public static LocalizedString MessageFormat { get; } = LocalizedString.Create(
        (Const.InvariantCulture, "Some analyzers could not analyze the provided data as {ShardType:H}."),
        (Const.CzechCulture, "Některé analyzátory nedokázaly zanalyzovat poskytnutá data jako {ShardType:H}.")
    );
}
