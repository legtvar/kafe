using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Kafe.Data.Options;
using Kafe.Data.Services;
using Kafe.Media;
using Kafe.Media.Diagnostics;
using Kafe.Media.Services;
using Microsoft.Extensions.Options;
using Xunit;

namespace Kafe.Tests;

public sealed class MediaShardAnalyzerTests
{
    [Fact]
    public async Task MediaShardAnalyzer_ArbitraryBrowserMimeType_DelegatesAnalysisToMediaService()
    {
        using var fixture = new AnalyzerFixture();
        var mediaInfo = CreateOggMediaInfo();
        var mediaService = new FakeMediaService(mediaInfo);
        var analyzer = new MediaShardAnalyzer(mediaService, fixture.StorageService);

        var analysis = await analyzer.Analyze(
            CreateContext("application/ogg"),
            TestContext.Current.CancellationToken);

        Assert.False(analysis.HasError);
        Assert.Same(mediaInfo, analysis.Value.Payload);
        Assert.Equal(".ogg", analysis.Value.FileExtension);
        Assert.Equal(fixture.ExpectedPath, mediaService.RequestedPath);
    }

    [Fact]
    public async Task MediaShardAnalyzer_CorruptedMediaInfo_ReturnsOriginalErrorDiagnostic()
    {
        using var fixture = new AnalyzerFixture();
        const string originalError = "The media stream could not be decoded.";
        var mediaService = new FakeMediaService(MediaInfo.Invalid with { Error = originalError });
        var analyzer = new MediaShardAnalyzer(mediaService, fixture.StorageService);

        var analysis = await analyzer.Analyze(
            CreateContext("application/x-arbitrary-format"),
            TestContext.Current.CancellationToken);

        Assert.True(analysis.HasError);
        var diagnostic = Assert.IsType<MediaAnalysisFailedDiagnostic>(
            Assert.IsType<Diagnostic>(analysis.Diagnostic).Payload
        );
        Assert.Equal(originalError, diagnostic.ErrorMessage);
        Assert.Equal(fixture.ExpectedPath, mediaService.RequestedPath);
    }

    private static ShardAnalyzerContext CreateContext(string mimeType)
    {
        return new ShardAnalyzerContext(
            ShardType: typeof(MediaInfo),
            ShardUri: new Uri("temp:///sample.ogg"),
            MimeType: mimeType,
            FileName: "sample.ogg");
    }

    private static MediaInfo CreateOggMediaInfo()
    {
        return new MediaInfo(
            FileExtension: ".ogg",
            FormatName: "ogg",
            MimeType: "application/ogg",
            FileLength: 123,
            Duration: TimeSpan.FromSeconds(1),
            Bitrate: 128_000,
            VideoStreams: [],
            AudioStreams: [],
            SubtitleStreams: []);
    }

    private sealed class FakeMediaService(MediaInfo result) : IMediaService
    {
        public string? RequestedPath { get; private set; }

        public Task<MediaInfo> GetInfo(string filePath, CancellationToken token = default)
        {
            RequestedPath = filePath;
            return Task.FromResult(result);
        }

        public Task<MediaInfo> GetInfo(Stream stream, CancellationToken token = default)
        {
            throw new NotSupportedException();
        }

        public Task<MediaInfo> CreateVariant(
            string filePath,
            VideoQualityPreset preset,
            string? outputDir = null,
            bool overwrite = false,
            bool isDryRun = false,
            CancellationToken token = default)
        {
            throw new NotSupportedException();
        }
    }

    private sealed class AnalyzerFixture : IDisposable
    {
        private readonly string root = Path.Combine(
            Path.GetTempPath(),
            $"kafe-media-analyzer-tests-{Guid.NewGuid():N}");

        public AnalyzerFixture()
        {
            var options = new StorageOptions
            {
                SecretsDirectory = Path.Combine(root, "secrets"),
                TempDirectory = Path.Combine(root, "temp"),
                ArchiveDirectory = Path.Combine(root, "archive"),
                GeneratedDirectory = Path.Combine(root, "generated")
            };
            StorageService = new StorageService(Options.Create(options), new KafeTypeRegistry());
        }

        public StorageService StorageService { get; }

        public string ExpectedPath => Path.Combine(root, "temp", "sample.ogg");

        public void Dispose()
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }
}
