#pragma warning disable CS0618

using System.Net;
using System.Security.Claims;
using System.Threading.Tasks;
using Alba;
using Kafe.Api.Transfer;
using Kafe.Data;
using Kafe.Data.Aggregates;
using Kafe.Data.Events;
using Kafe.Legacy.Corrections;
using Kafe.Media;
using Marten;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Kafe.Tests;

[Collection(Const.Collections.Api)]
public sealed class EntityPermissionsDetailEndpointTests(ApiFixture fixture, ITestOutputHelper testOutput)
    : ApiTestBase(fixture, testOutput)
{
    [Theory]
    [InlineData("video_shard_info")]
    [InlineData("image_shard_info")]
    [InlineData("subtitles_shard_info")]
    [InlineData("blend_shard_info")]
    [InlineData("blob_shard_info")]
    public async Task EntityPermissionsDetail_LegacyShardStream_ReturnsShardPermissions(string streamType)
    {
        const string shardId = "permshrd001";
        const string projectId = "permprj0001";
        await using (var scope = Host.Server.Services.CreateAsyncScope())
        {
            var factory = scope.ServiceProvider.GetRequiredService<KafeObjectFactory>();
            await using var session = Store.IdentitySession();
            session.Events.KafeStartStream<ProjectInfo>(projectId, new LegacyProjectCreated(
                projectId,
                OwnerId: null,
                CreationMethod.Migrator,
                TestSeedData.Group1Hrib,
                ArtifactId: null
            ));
            session.Events.KafeStartStream<ShardInfo>(shardId, new ShardCreated(
                shardId,
                $"{shardId}.png",
                CreationMethod.Api,
                1,
                "image/png",
                factory.Wrap(new ImageInfo(".png", "image/png", "png", 100, 100))
            ));
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
            session.QueueSqlCommand(
                $"UPDATE {Store.Options.Events.DatabaseSchemaName}.mt_streams SET type = ? WHERE id = ?",
                streamType,
                shardId
            );
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
            await new ProjectArtifactCorrection(
                factory,
                NullLogger<ProjectArtifactCorrection>.Instance
            ).Apply(session, TestContext.Current.CancellationToken);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
            var streamState = await session.Events.FetchStreamStateAsync(
                shardId,
                TestContext.Current.CancellationToken
            );
            Assert.Equal(typeof(ShardInfo), streamState?.AggregateType);
        }
        await WaitForProjections();

        var response = await Host.Scenario(c =>
        {
            c.WithClaim(new Claim(ClaimTypes.Email, TestSeedData.AdminEmail));
            c.WithClaim(new Claim(ClaimTypes.NameIdentifier, TestSeedData.AdminHrib));
            c.Get.Url($"/api/v1/entity/perms/{shardId}");
            c.StatusCodeShouldBe(HttpStatusCode.OK);
        });
        var detail = await response.ReadAsJsonAsync<EntityPermissionsDetailDto>();
        Assert.Equal(shardId, detail.Id.ToString());
        Assert.Equal(nameof(ShardInfo), detail.EntityType);
    }
}
