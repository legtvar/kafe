using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Kafe.Data.Aggregates;
using Kafe.Data.Diagnostics;
using Kafe.Data.Options;
using Kafe.Data.Services;
using Kafe.Media;
using Microsoft.Extensions.Options;
using Xunit;
using KafeConst = Kafe.Const;

namespace Kafe.Tests;

public class StorageServiceTests
{
    [Fact]
    public async Task StorageService_NewTemporaryShard_MovesToArchiveAndOpens()
    {
        using var fixture = new StorageFixture();
        var service = fixture.CreateService();
        var shardId = Hrib.Parse("primitive01");
        var content = Encoding.UTF8.GetBytes("test shard contents");

        await using (var stream = new MemoryStream(content))
        {
            var temporaryUri = (await service.StoreTemporaryShard(shardId, stream, ".mp4", TestContext.Current.CancellationToken)).Unwrap();
            Assert.Equal(KafeConst.TempFileScheme, temporaryUri.Scheme);

            var archiveUri = service.MoveTemporaryToArchive(shardId, typeof(MediaInfo), ".mp4").Unwrap();
            Assert.Equal(KafeConst.ArchiveFileScheme, archiveUri.Scheme);
            Assert.True(System.IO.File.Exists(service.GetAbsolutePath(archiveUri)));
        }

        Assert.True(service.TryOpenShardStream(
            shardId,
            typeof(MediaInfo),
            KafeConst.OriginalShardVariant,
            out var readStream,
            out var fileExtension));
        await using (readStream)
        {
            using var reader = new StreamReader(readStream);
            Assert.Equal("test shard contents", await reader.ReadToEndAsync(TestContext.Current.CancellationToken));
        }
        Assert.Equal(".mp4", fileExtension);
    }

    [Fact]
    public async Task StorageService_DuplicateTemporaryShard_ReturnsAlreadyExists()
    {
        using var fixture = new StorageFixture();
        var service = fixture.CreateService();
        var shardId = Hrib.Parse("primitive02");

        await using var firstStream = new MemoryStream([1]);
        (await service.StoreTemporaryShard(shardId, firstStream, ".mp4", TestContext.Current.CancellationToken)).Unwrap();
        await using var secondStream = new MemoryStream([2]);
        var duplicate = await service.StoreTemporaryShard(shardId, secondStream, ".mp4", TestContext.Current.CancellationToken);

        Assert.True(duplicate.HasError);
        Assert.IsType<ShardFileAlreadyExists>(Assert.IsType<Diagnostic>(duplicate.Diagnostic).Payload);
    }

    private sealed class StorageFixture : IDisposable
    {
        private readonly string root = Path.Combine(Path.GetTempPath(), $"kafe-storage-tests-{Guid.NewGuid():N}");
        private readonly StorageOptions options;

        public StorageFixture()
        {
            options = new StorageOptions
            {
                SecretsDirectory = Path.Combine(root, "secrets"),
                TempDirectory = Path.Combine(root, "temp"),
                ArchiveDirectory = Path.Combine(root, "archive"),
                GeneratedDirectory = Path.Combine(root, "generated"),
                ShardDirectories =
                {
                    [MediaMod.Types.Shard.Media] = "videos"
                }
            };
        }

        public StorageService CreateService()
        {
            var registry = new KafeTypeRegistry();
            registry.Register(
                MediaMod.Types.Shard.Media,
                new ShardPayloadTypeMetadata
                {
                    DotnetType = typeof(MediaInfo),
                    Title = MediaInfo.Title
                });
            registry.Freeze();
            return new StorageService(Options.Create(options), registry);
        }

        public void Dispose()
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }
}
