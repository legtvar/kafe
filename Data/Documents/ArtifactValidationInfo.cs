using System;
using System.Collections.Immutable;
using Kafe.Diagnostics;

namespace Kafe.Data.Documents;

/// <summary>
/// The latest validation result for an artifact. The artifact ID is the document key, so newer runs replace older ones.
/// </summary>
public record ArtifactValidationInfo(
    string Id,
    Hrib BlueprintId,
    long EventId,
    string? Generation,
    DateTimeOffset ValidatedOn,
    ImmutableArray<Diagnostic> Diagnostics
)
{
    public static string CurrentGeneration { get; } =
        typeof(ArtifactValidationInfo).Assembly.GetName().Version?.ToString()
        ?? throw new InvalidOperationException("The Data assembly has no version.");

    public static ArtifactValidationInfo FromReport(ArtifactValidationReport report, long eventId)
    {
        return new ArtifactValidationInfo(
            report.ArtifactId.ToString(),
            report.BlueprintId,
            eventId,
            CurrentGeneration,
            report.ValidatedOn,
            report.Diagnostics
        );
    }

    public ArtifactValidationReport ToReport()
    {
        return new ArtifactValidationReport(
            Hrib.Parse(Id),
            BlueprintId,
            ValidatedOn,
            Diagnostics
        );
    }
}
