#pragma warning disable CS0618

using System.Threading.Tasks;
using Kafe.Data;
using Kafe.Data.Aggregates;
using Kafe.Data.Events;
using Xunit;
using LegacyBlobInfo = Kafe.Media.Deprecated.BlobInfo;

namespace Kafe.Tests;

[Collection(Const.Collections.Api)]
public class LegacyUpcastsTests(ApiFixture fixture, ITestOutputHelper testOutput)
    : ApiTestBase(fixture, testOutput)
{
    [Fact]
    public async Task LegacyUpcasts_LegacyBlobCreatedEvent_AggregatesAsUniversalShard()
    {
        const string shardId = "upcastblob1";
        var ct = TestContext.Current.CancellationToken;
        await using (var session = Store.IdentitySession())
        {
            session.Events.KafeStartStream<ShardInfo>(
                shardId,
                new BlobShardCreated(
                    ShardId: shardId,
                    FileName: "legacy.bin",
                    CreationMethod.Manual,
                    ArtifactId: "legacyart01",
                    Info: new LegacyBlobInfo(".bin", "application/octet-stream", 123)
                )
            );
            await session.SaveChangesAsync(ct);
        }

        await using var query = Store.QuerySession();
        var shard = await query.Events.AggregateStreamAsync<ShardInfo>(shardId, token: ct);

        Assert.NotNull(shard);
        Assert.IsType<BlobShard>(shard.Payload.Value);
        Assert.Equal(CommonMod.Types.Shard.Blob, shard.Payload.Type);
        Assert.Equal("legacy.bin", shard.FileName);
        Assert.Equal(123, shard.FileLength);
    }
}
