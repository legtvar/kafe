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
using Kafe.Legacy.Corrections;
using Kafe.Media;
using Marten;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Kafe.Tests;

[Collection(Const.Collections.Api)]
public sealed class ProjectDetailEndpointTests(ApiFixture fixture, ITestOutputHelper testOutput)
    : ApiTestBase(fixture, testOutput)
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task ProjectDetail_MissingCast_ReturnsProjectDetail(bool includeCrew, bool includeShards)
    {
        const string projectId = "prjdtlprj01";
        const string artifactId = "prjdtlart01";
        const string authorId = "prjdtlaut01";
        const string shardId = "prjdtlshd01";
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
                LocalizedString.CreateInvariant("Project detail test"),
                default
            ));
            session.Events.KafeStartStream<AuthorInfo>(authorId, new AuthorCreated(
                authorId,
                CreationMethod.Api,
                "Test Author"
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

            var properties = new Dictionary<string, ArtifactPropertySetter>();
            if (includeCrew)
            {
                properties[LegacyBlueprintsCorrection.CrewProp] = new(
                    factory.Wrap(ImmutableArray.Create(new AuthorReference(authorId, null, ["Director"]))),
                    ExistingValueHandling.OverwriteExisting
                );
            }
            if (includeShards)
            {
                properties[LegacyBlueprintsCorrection.FilmProp] = new(
                    factory.Wrap(ImmutableArray.Create(new ShardReference(shardId))),
                    ExistingValueHandling.OverwriteExisting
                );
            }
            if (properties.Count > 0)
            {
                session.Events.KafeAppend(artifactId, new ArtifactPropertiesSet(
                    artifactId,
                    properties.ToImmutableDictionary()
                ));
            }
            session.Events.KafeAppend(projectId, new ProjectArtifactSet(projectId, artifactId));
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }
        await WaitForProjections();

        var response = await Host.Scenario(c =>
        {
            c.WithClaim(new Claim(ClaimTypes.Email, TestSeedData.AdminEmail));
            c.WithClaim(new Claim(ClaimTypes.NameIdentifier, TestSeedData.AdminHrib));
            c.Get.Url($"/api/v1/project/{projectId}");
            c.StatusCodeShouldBe(HttpStatusCode.OK);
        });
        var detail = await response.ReadAsJsonAsync<ProjectDetailDto>();
        Assert.Empty(detail.Cast);
        Assert.Equal(includeCrew ? 1 : 0, detail.Crew.Length);
        Assert.Equal(includeShards ? 1 : 0, detail.Artifacts.Length);
        if (includeCrew)
        {
            Assert.Equal(authorId, detail.Crew.Single().Id.ToString());
        }
    }
}
