#pragma warning disable CS0618

using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Net;
using System.Security.Claims;
using System.Threading.Tasks;
using Alba;
using Kafe.Api.Transfer;
using Kafe.Data;
using Kafe.Data.Aggregates;
using Kafe.Data.Events;
using Kafe.Data.Services;
using Kafe.Media;
using Marten;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Kafe.Tests;

[Collection(Const.Collections.Api)]
public sealed class ArtifactDetailEndpointTests(ApiFixture fixture, ITestOutputHelper testOutput)
    : ApiTestBase(fixture, testOutput)
{
    [Fact]
    public async Task ArtifactDetail_ShardReferenceArrays_ReturnsReferencedShards()
    {
        const string projectId = "artdtlprj01";
        const string artifactId = "artdtlart01";
        const string firstShardId = "artdtlshd01";
        const string secondShardId = "artdtlshd02";
        const string subtitlesShardId = "artdtlsub01";
        await using (var scope = Host.Server.Services.CreateAsyncScope())
        {
            var factory = scope.ServiceProvider.GetRequiredService<KafeObjectFactory>();
            await using var session = Store.IdentitySession();
            session.Events.KafeStartStream<ProjectInfo>(projectId, new ProjectCreated(
                projectId,
                OwnerId: null,
                CreationMethod.Api,
                TestSeedData.Group1Hrib,
                ArtifactId: null
            ));
            session.Events.KafeStartStream<ArtifactInfo>(artifactId, new ArtifactCreated(
                artifactId,
                CreationMethod.Api,
                LocalizedString.CreateInvariant("Artifact detail test"),
                default
            ));
            SeedShard(session, factory, firstShardId);
            SeedShard(session, factory, secondShardId);
            SeedSubtitles(session, factory, subtitlesShardId);
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
            session.Events.KafeAppend(firstShardId, new ShardLinkAdded(
                firstShardId,
                subtitlesShardId,
                factory.Wrap(new SubtitlesShardLink())));
            session.Events.KafeAppend(artifactId, new ArtifactPropertiesSet(
                artifactId,
                new Dictionary<string, ArtifactPropertySetter>
                {
                    ["Film"] = new(
                        factory.Wrap(ImmutableArray.Create(
                            new ShardReference(firstShardId),
                            new ShardReference(secondShardId)
                        )),
                        ExistingValueHandling.OverwriteExisting
                    )
                }.ToImmutableDictionary()
            ));
            session.Events.KafeAppend(projectId, new ProjectArtifactSet(projectId, artifactId));
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }
        await WaitForProjections();

        await using (var scope = Host.Server.Services.CreateAsyncScope())
        {
            var artifacts = scope.ServiceProvider.GetRequiredService<ArtifactService>();
            var groups = (await artifacts.GetContainingProjectGroups(
                artifactId,
                TestContext.Current.CancellationToken
            )).Unwrap();
            Assert.Equal(TestSeedData.Group1Hrib, Assert.Single(groups).Id.ToString());
        }

        var response = await Host.Scenario(c =>
        {
            c.WithClaim(new Claim(ClaimTypes.Email, TestSeedData.AdminEmail));
            c.WithClaim(new Claim(ClaimTypes.NameIdentifier, TestSeedData.AdminHrib));
            c.Get.Url($"/api/v1/artifact/{artifactId}");
            c.StatusCodeShouldBe(HttpStatusCode.OK);
        });
        var detail = await response.ReadAsJsonAsync<ArtifactDetailDto>();
        Assert.Equal(
            [firstShardId, secondShardId, subtitlesShardId],
            detail.Shards.Select(s => s.Id.ToString())
        );
        Assert.Equal(projectId, Assert.Single(detail.ContainingProjects).Id.ToString());
    }

    private static void SeedSubtitles(IDocumentSession session, KafeObjectFactory factory, string shardId)
    {
        session.Events.KafeStartStream<ShardInfo>(shardId, new ShardCreated(
            shardId,
            $"{shardId}.srt",
            CreationMethod.Api,
            1,
            "application/x-subrip",
            factory.Wrap(new SubtitlesInfo(".srt", "application/x-subrip", "en", "subrip", null, false))
        ));
    }

    private static void SeedShard(IDocumentSession session, KafeObjectFactory factory, string shardId)
    {
        session.Events.KafeStartStream<ShardInfo>(shardId, new ShardCreated(
            shardId,
            $"{shardId}.png",
            CreationMethod.Api,
            1,
            "image/png",
            factory.Wrap(new ImageInfo(".png", "image/png", "png", 100, 100))
        ));
    }
}
