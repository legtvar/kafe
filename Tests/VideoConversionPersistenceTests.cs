using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Kafe.Data;
using Kafe.Data.Aggregates;
using Kafe.Data.Events;
using Kafe.Data.Services;
using Kafe.Media;
using Kafe.Media.Services;
using Marten;
using Marten.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;
using KafeConst = Kafe.Const;

namespace Kafe.Tests;

[Collection(Const.Collections.Api)]
public sealed class VideoConversionPersistenceTests(ApiFixture fixture, ITestOutputHelper testOutput)
    : ApiTestBase(fixture, testOutput)
{
    [Fact]
    public async Task VideoConversion_SuccessfulPublication_CreatesGeneratedShardBeforeSourceLink()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var scope = Host.Server.Services.CreateAsyncScope();
        var conversionId = Hrib.Create();
        var sourceId = conversionId;
        var listener = new PublicationListener();

        await using (var db = Store.IdentitySession(new SessionOptions().ListenAt(listener)))
        {
            var (conversionService, conversion, seededSourceId) = await SeedConversion(
                db,
                scope.ServiceProvider,
                conversionId,
                listener,
                ct
            );
            sourceId = seededSourceId;

            var result = await conversionService.ConvertVideoPersist(conversion, ct);

            Assert.False(result.HasError);
            Assert.True(result.Value.IsCompleted);
            Assert.Equal(2, listener.PublicationSaveCount);
        }

        await using var verification = Store.QuerySession();
        var persistedConversion = await verification.LoadAsync<VideoConversionInfo>(conversionId.ToString(), ct);
        Assert.NotNull(persistedConversion);
        Assert.True(persistedConversion.IsCompleted);
        Assert.False(persistedConversion.HasFailed);

        var persistedSource = await verification.LoadAsync<ShardInfo>(sourceId.ToString(), ct);
        Assert.NotNull(persistedSource);
        var variantLink = Assert.Single(persistedSource.Links);
        Assert.Equal("test", Assert.IsType<VariantShardLink>(variantLink.Payload.Value).Preset);

        var generated = await verification.LoadAsync<ShardInfo>(variantLink.DestinationId, ct);
        Assert.NotNull(generated);
        Assert.Equal("video/webm", generated.MimeType);
        var generatedFromLink = Assert.Single(generated.Links);
        Assert.Equal(sourceId.ToString(), generatedFromLink.DestinationId);
        var generatedFrom = Assert.IsType<VideoConversionShardLink>(generatedFromLink.Payload.Value);
        Assert.Equal(conversionId, generatedFrom.VideoConversionId);

        var publicationEvents = await verification.Events.QueryAllRawEvents()
            .Where(e => e.StreamKey == sourceId.ToString() || e.StreamKey == generated.Id)
            .ToListAsync(ct);
        var createdSequence = publicationEvents.Single(
            e => e.StreamKey == generated.Id && e.Data is ShardCreated
        ).Sequence;
        var sourceLinkSequence = publicationEvents.Single(
            e => e.Data is ShardLinkAdded { LinkPayload.Value: VariantShardLink }
        ).Sequence;
        Assert.True(
            createdSequence < sourceLinkSequence,
            $"Generated shard creation at sequence {createdSequence} must precede "
            + $"the source link at sequence {sourceLinkSequence}."
        );
    }

    [Fact]
    public async Task VideoConversion_PublicationFailure_DoesNotCompleteConversionOrCreateShard()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var scope = Host.Server.Services.CreateAsyncScope();
        var conversionId = Hrib.Create();
        var listener = new PublicationListener { ShouldFailOnVariantLink = true };

        await using (var db = Store.IdentitySession(new SessionOptions().ListenAt(listener)))
        {
            var (conversionService, conversion, _) = await SeedConversion(
                db,
                scope.ServiceProvider,
                conversionId,
                listener,
                ct
            );

            await Assert.ThrowsAsync<InvalidOperationException>(
                () => conversionService.ConvertVideoPersist(conversion, ct)
            );
        }

        await using var verification = Store.QuerySession();
        var persistedConversion = await verification.LoadAsync<VideoConversionInfo>(conversionId.ToString(), ct);
        Assert.NotNull(persistedConversion);
        Assert.False(persistedConversion.IsCompleted);
        Assert.False(persistedConversion.HasFailed);
        Assert.Equal(1, await verification.Query<ShardInfo>().CountAsync(ct));
    }

    private async Task<(VideoConversionService Service, VideoConversionInfo Conversion, Hrib SourceId)> SeedConversion(
        IDocumentSession db,
        IServiceProvider services,
        Hrib conversionId,
        PublicationListener listener,
        CancellationToken ct
    )
    {
        var storageService = services.GetRequiredService<StorageService>();
        var registry = services.GetRequiredService<KafeTypeRegistry>();
        var factory = services.GetRequiredService<KafeObjectFactory>();
        var shardService = new ShardService(
            db,
            storageService,
            services.GetRequiredService<ShardAnalysisFactory>(),
            services.GetRequiredService<FileExtensionMimeMap>(),
            registry,
            factory
        );
        var conversionOptions = services.GetRequiredService<IOptions<VideoConversionOptions>>().Value with
        {
            IsDry = false
        };
        var conversionService = new VideoConversionService(
            db,
            NullLogger<VideoConversionService>.Instance,
            Options.Create(conversionOptions),
            registry,
            factory,
            shardService,
            new StubMediaService(),
            storageService
        );

        var sourceId = Hrib.Create();
        var sourceMedia = MediaInfo.Invalid with
        {
            FileExtension = ".mp4",
            MimeType = "video/mp4",
            FileLength = 1
        };
        var source = ShardInfo.Create("source.mp4") with
        {
            Id = sourceId.ToString(),
            FileLength = sourceMedia.FileLength,
            MimeType = sourceMedia.MimeType,
            Payload = factory.Wrap(sourceMedia)
        };
        (await shardService.Upsert(source, ct: ct)).Unwrap();
        await using (var content = new MemoryStream([0]))
        {
            (await storageService.StoreShard(
                typeof(MediaInfo),
                sourceId,
                content,
                KafeConst.OriginalShardVariant,
                ".mp4",
                ct
            )).Unwrap();
        }

        // An unsupported preset and corrupted source keep the background daemon from handling this
        // manually driven conversion.
        const string variant = "test";
        db.Events.KafeStartStream<VideoConversionInfo>(
            conversionId,
            new VideoConversionCreated(conversionId.ToString(), sourceId.ToString(), variant)
        );
        await db.SaveChangesAsync(ct);
        var conversion = await conversionService.Load(conversionId, ct);
        Assert.NotNull(conversion);
        listener.IsPublishing = true;
        return (conversionService, conversion, sourceId);
    }

    private sealed class PublicationListener : DocumentSessionListenerBase
    {
        public bool IsPublishing { get; set; }

        public bool ShouldFailOnVariantLink { get; init; }

        public int PublicationSaveCount { get; private set; }

        public override Task BeforeSaveChangesAsync(IDocumentSession session, CancellationToken token)
        {
            var hasVariantLink = session.PendingChanges.Streams()
                .SelectMany(s => s.Events)
                .Any(e => e.Data is ShardLinkAdded { LinkPayload.Value: VariantShardLink });
            if (IsPublishing)
            {
                PublicationSaveCount++;
            }

            if (ShouldFailOnVariantLink && hasVariantLink)
            {
                throw new InvalidOperationException("Simulated failure while publishing the source variant link.");
            }

            return Task.CompletedTask;
        }
    }

    private sealed class StubMediaService : IMediaService
    {
        private static readonly MediaInfo Output = MediaInfo.Invalid with
        {
            FileExtension = ".webm",
            FormatName = "webm",
            MimeType = "video/webm",
            FileLength = 1,
            IsCorrupted = false,
            Error = null
        };

        public Task<MediaInfo> GetInfo(string filePath, CancellationToken token = default)
        {
            return Task.FromResult(Output);
        }

        public Task<MediaInfo> GetInfo(Stream stream, CancellationToken token = default)
        {
            return Task.FromResult(Output);
        }

        public async Task<MediaInfo> CreateVariant(
            string filePath,
            VideoQualityPreset preset,
            string? outputDir = null,
            bool overwrite = false,
            bool isDryRun = false,
            CancellationToken token = default
        )
        {
            ArgumentNullException.ThrowIfNull(outputDir);
            Directory.CreateDirectory(outputDir);
            await File.WriteAllBytesAsync(Path.Combine(outputDir, "test.webm"), [1], token);
            return Output;
        }
    }
}
