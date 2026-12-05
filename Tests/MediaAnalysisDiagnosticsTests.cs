using System.Globalization;
using Kafe.Media.Diagnostics;
using Xunit;

namespace Kafe.Tests;

public sealed class MediaAnalysisDiagnosticsTests
{
    [Fact]
    public void MediaAnalysisFailedDiagnostic_NullError_UsesLocalizedFallback()
    {
        var diagnostic = new MediaAnalysisFailedDiagnostic(null);

        Assert.Equal(
            "Media analysis failed",
            new Diagnostic(diagnostic).ToString(CultureInfo.InvariantCulture));
        Assert.Equal(
            "Analýza média selhala",
            new Diagnostic(diagnostic).ToString(global::Kafe.Const.CzechCulture));
    }

    [Fact]
    public void MediaAnalysisFailedDiagnostic_ExternalError_AppendsOriginalMessage()
    {
        const string error = "Decoder rejected the stream.";
        var diagnostic = new MediaAnalysisFailedDiagnostic(error);

        Assert.Equal(
            $"Media analysis failed: {error}",
            new Diagnostic(diagnostic).ToString(CultureInfo.InvariantCulture));
    }

    [Fact]
    public void SubtitlesAnalysisFailedDiagnostic_ZeroStreams_UsesLocalizedStreamCount()
    {
        var diagnostic = new SubtitlesAnalysisFailedDiagnostic(0);

        Assert.Equal(
            "Subtitle analysis requires exactly one subtitle stream, but 0 streams were found.",
            new Diagnostic(diagnostic).ToString(CultureInfo.InvariantCulture));
    }
}
