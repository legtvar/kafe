using Kafe.Diagnostics;
using Kafe.Media.Diagnostics;
using Xunit;

namespace Kafe.Tests;

public sealed class DiagnosticFormattingTests
{
    [Fact]
    public void DiagnosticFormatting_Bitrate_FormatsScaledValue()
    {
        var diagnostic = new Diagnostic(new MediaBitrateTooLowDiagnostic(
            "Film.mp4",
            Hrib.Create(),
            Variant: null,
            Min: 20_000_000));

        var message = diagnostic.ToLocalizedString();

        Assert.Equal(
            "The total bitrate of shard 'Film.mp4' is too low. Minimum required bitrate is 20 Mbps.",
            message[Kafe.Const.InvariantCulture]);
    }

    [Fact]
    public void DiagnosticFormatting_FileLength_FormatsScaledValue()
    {
        var diagnostic = new Diagnostic(new ShardTooLargeDiagnostic(
            "Film.mp4",
            Hrib.Create(),
            MaxLength: 10L << 20));

        var message = diagnostic.ToLocalizedString();

        Assert.Equal(
            "Shard 'Film.mp4' is too large. Its maximum allowed file length is 10.00 MiB.",
            message[Kafe.Const.InvariantCulture]);
    }

    [Fact]
    public void DiagnosticFormatting_FramerateList_FormatsEachValue()
    {
        var diagnostic = new Diagnostic(new VideoFramerateNotAllowedDiagnostic(
            Hrib.Create(),
            "Film.mp4",
            30,
            [25, 50],
            0));

        var message = diagnostic.ToLocalizedString();

        Assert.Equal(
            "Video stream #0 of shard 'Film.mp4' has 30.000 FPS, which is not allowed. "
                + "Use one of the following framerates instead: 25.000, 50.000 FPS.",
            message[Kafe.Const.InvariantCulture]);
    }

    [Fact]
    public void DiagnosticFormatting_CodecList_JoinsAllowedValues()
    {
        var diagnostic = new Diagnostic(new SubtitleCodecNotAllowedDiagnostic(
            Hrib.Create(),
            "Film.srt",
            "subviewer",
            ["subrip", "webvtt"],
            0));

        var message = diagnostic.ToLocalizedString();

        Assert.Equal(
            "Subtitles stream #0 of shard 'Film.srt' has the 'subviewer' subtitles codec. "
                + "This codec is not allowed. Use one of the following subtitles codecs instead: subrip, webvtt.",
            message[Kafe.Const.InvariantCulture]);
    }
}
