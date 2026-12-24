using System;
using Kafe.Data.Documents;
using Kafe.Diagnostics;
using Xunit;

namespace Kafe.Tests;

public sealed class ArtifactValidationInfoTests
{
    [Fact]
    public void ArtifactValidationInfo_ReportMapping_RoundTripsFields()
    {
        var report = new ArtifactValidationReport(
            Hrib.Create(),
            Hrib.Create(),
            DateTimeOffset.UtcNow,
            []);

        var info = ArtifactValidationInfo.FromReport(report, 42);
        var restored = info.ToReport();

        Assert.Equal(42, info.EventId);
        Assert.Equal(ArtifactValidationInfo.CurrentGeneration, info.Generation);
        Assert.Equal(report.ArtifactId, restored.ArtifactId);
        Assert.Equal(report.BlueprintId, restored.BlueprintId);
        Assert.Equal(report.ValidatedOn, restored.ValidatedOn);
        Assert.Equal(report.Diagnostics, restored.Diagnostics);
    }
}
