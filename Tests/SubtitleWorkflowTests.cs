#pragma warning disable CS0618

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Net;
using System.Security.Claims;
using System.Text;
using System.Threading.Tasks;
using Alba;
using Kafe.Api.Transfer;
using Kafe.Data;
using Kafe.Data.Aggregates;
using Kafe.Data.Documents;
using Kafe.Data.Events;
using Kafe.Data.Services;
using Kafe.Legacy.Corrections;
using Kafe.Media;
using Marten;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Kafe.Tests;

[Collection(Const.Collections.Api)]
public sealed class SubtitleWorkflowTests(ApiFixture fixture, ITestOutputHelper testOutput)
    : ApiTestBase(fixture, testOutput)
{
    private static readonly byte[] TestSubtitles = Encoding.UTF8.GetBytes(
        "1\n00:00:01,000 --> 00:00:02,000\nHello\n"
    );

    [Fact]
    public async Task ShardLinkUpload_Subtitles_CreatesLinkWithoutArtifactProperty()
    {
        var videoId = await SeedVideo();

        var response = await Host.Scenario(c =>
        {
            Authenticate(c, TestSeedData.AdminHrib, TestSeedData.AdminEmail);
            c.Post.MultipartFormData(builder =>
            {
                builder.File("file", TestSubtitles, "hello.srt", "application/x-subrip");
                builder.Field("kind", "subtitles");
                builder.Field("sourceShardId", videoId.ToString());
                builder.Field("linkType", MediaMod.Types.ShardLink.Subtitles.ToString());
            }).ToUrl("/api/v1/shard");
            c.StatusCodeShouldBe(HttpStatusCode.OK);
        });
        var subtitlesId = (await response.ReadAsTextAsync()).Trim().Trim('"');

        await using var query = Store.QuerySession();
        var ct = TestContext.Current.CancellationToken;
        var video = await query.Events.AggregateStreamAsync<ShardInfo>(videoId.ToString(), token: ct);
        Assert.NotNull(video);
        var link = Assert.Single(video.Links);
        Assert.IsType<SubtitlesShardLink>(link.Payload.Value);
        Assert.Equal(subtitlesId, link.DestinationId.ToString());
        var artifact = await query.LoadAsync<ArtifactInfo>(TestSeedData.Project1ArtifactHrib, ct);
        Assert.NotNull(artifact);
    }

    [Fact]
    public async Task SubtitlesShardLink_PermissionChanges_InheritVideoPermissions()
    {
        var videoId = Hrib.Create();
        var subtitlesId = Hrib.Create();
        await using (var scope = Host.Server.Services.CreateAsyncScope())
        {
            var factory = scope.ServiceProvider.GetRequiredService<KafeObjectFactory>();
            await using var session = Store.IdentitySession();
            session.Events.KafeStartStream<ShardInfo>(videoId, CreateVideo(videoId, factory));
            session.Events.KafeStartStream<ShardInfo>(subtitlesId, CreateSubtitles(subtitlesId, factory));
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
            session.Events.KafeAppend(
                videoId,
                new ShardLinkAdded(videoId.ToString(), subtitlesId.ToString(), factory.Wrap(new SubtitlesShardLink()))
            );
            session.Events.Append(
                TestSeedData.UserHrib,
                new AccountPermissionSet(TestSeedData.UserHrib, videoId.ToString(), Permission.Inspect | Permission.Write)
            );
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }
        await WaitForProjections();

        await using (var scope = Host.Server.Services.CreateAsyncScope())
        {
            var entities = scope.ServiceProvider.GetRequiredService<EntityService>();
            var ct = TestContext.Current.CancellationToken;
            Assert.Equal(
                Permission.Read | Permission.Inspect | Permission.Append | Permission.Write,
                await entities.GetPermission(subtitlesId, TestSeedData.UserHrib, ct)
            );

            var shards = scope.ServiceProvider.GetRequiredService<ShardService>();
            var removed = await shards.RemoveShardLink(videoId, subtitlesId, new SubtitlesShardLink(), ct);
            Assert.False(removed.HasError);
        }
        await WaitForProjections();

        await using var verificationScope = Host.Server.Services.CreateAsyncScope();
        var entityService = verificationScope.ServiceProvider.GetRequiredService<EntityService>();
        Assert.Equal(
            Permission.None,
            await entityService.GetPermission(
                subtitlesId,
                TestSeedData.UserHrib,
                TestContext.Current.CancellationToken
            )
        );
        await using var query = Store.QuerySession();
        Assert.Null(await query.LoadAsync<EntityPermissionRedirectInfo>(
            subtitlesId.ToString(),
            TestContext.Current.CancellationToken
        ));
    }

    [Fact]
    public async Task ProjectEdit_RemovingFilm_DetachesSubtitles()
    {
        var videoId = Hrib.Create();
        var subtitlesId = Hrib.Create();
        await using (var scope = Host.Server.Services.CreateAsyncScope())
        {
            var factory = scope.ServiceProvider.GetRequiredService<KafeObjectFactory>();
            await using var session = Store.IdentitySession();
            session.Events.KafeStartStream<ShardInfo>(videoId, CreateVideo(videoId, factory));
            session.Events.KafeStartStream<ShardInfo>(subtitlesId, CreateSubtitles(subtitlesId, factory));
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
            session.Events.KafeAppend(
                videoId,
                new ShardLinkAdded(videoId.ToString(), subtitlesId.ToString(), factory.Wrap(new SubtitlesShardLink()))
            );
            session.Events.KafeAppend(TestSeedData.Project1ArtifactHrib, new ArtifactPropertiesSet(
                TestSeedData.Project1ArtifactHrib,
                new Dictionary<string, ArtifactPropertySetter>
                {
                    [LegacyBlueprintsCorrection.FilmProp] = new(
                        factory.Wrap(new ShardReference(videoId)),
                        ExistingValueHandling.OverwriteExisting
                    )
                }.ToImmutableDictionary()
            ));
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }
        await WaitForProjections();

        await Host.Scenario(c =>
        {
            Authenticate(c, TestSeedData.AdminHrib, TestSeedData.AdminEmail);
            c.Patch.Json(new
            {
                id = TestSeedData.Project1Hrib,
                name = (object?)null,
                description = (object?)null,
                genre = (object?)null,
                aiUsageDeclaration = (object?)null,
                hearAboutUs = (object?)null,
                isPublishedForUnlimitedTime = (bool?)null,
                crew = (object?)null,
                cast = (object?)null,
                shards = Array.Empty<object>(),
                isLocked = (bool?)null
            }).ToUrl("/api/v1/project");
            c.StatusCodeShouldBe(HttpStatusCode.OK);
        });

        await using var query = Store.QuerySession();
        var video = await query.Events.AggregateStreamAsync<ShardInfo>(
            videoId.ToString(),
            token: TestContext.Current.CancellationToken
        );
        Assert.NotNull(video);
        var videoEvents = await query.Events.QueryAllRawEvents()
            .Where(e => e.StreamKey == videoId.ToString())
            .ToListAsync(TestContext.Current.CancellationToken);
        Assert.Contains(videoEvents, e => e.Data is ShardLinkRemoved);
        Assert.Empty(video.Links);
        Assert.NotNull(await query.LoadAsync<ShardInfo>(
            subtitlesId.ToString(),
            TestContext.Current.CancellationToken
        ));
    }

    private async Task<Hrib> SeedVideo()
    {
        var videoId = Hrib.Create();
        await using var scope = Host.Server.Services.CreateAsyncScope();
        var factory = scope.ServiceProvider.GetRequiredService<KafeObjectFactory>();
        await using var session = Store.IdentitySession();
        session.Events.KafeStartStream<ShardInfo>(videoId, CreateVideo(videoId, factory));
        await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        session.Events.KafeAppend(TestSeedData.Project1ArtifactHrib, new ArtifactPropertiesSet(
            TestSeedData.Project1ArtifactHrib,
            new Dictionary<string, ArtifactPropertySetter>
            {
                [LegacyBlueprintsCorrection.FilmProp] = new(
                    factory.Wrap(new ShardReference(videoId)),
                    ExistingValueHandling.OverwriteExisting
                )
            }.ToImmutableDictionary()
        ));
        await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        await WaitForProjections();
        return videoId;
    }

    private static ShardCreated CreateVideo(Hrib id, KafeObjectFactory factory)
    {
        return new ShardCreated(
            id.ToString(),
            "video.mp4",
            CreationMethod.Api,
            1000,
            "video/mp4",
            factory.Wrap(new MediaInfo(
                ".mp4",
                "mov,mp4,m4a,3gp,3g2,mj2",
                "video/mp4",
                1000,
                TimeSpan.FromSeconds(2),
                20_000_000,
                [new VideoStreamInfo("h264", 20_000_000, 1920, 1080, 25)],
                [new AudioStreamInfo("aac", 192_000, 2, 48_000)],
                []
            ))
        );
    }

    private static ShardCreated CreateSubtitles(Hrib id, KafeObjectFactory factory)
    {
        return new ShardCreated(
            id.ToString(),
            "subtitles.srt",
            CreationMethod.Api,
            TestSubtitles.Length,
            "application/x-subrip",
            factory.Wrap(new SubtitlesInfo(
                ".srt",
                "application/x-subrip",
                "en",
                "subrip",
                null,
                false
            ))
        );
    }

    private static void Authenticate(Scenario scenario, string accountId, string email)
    {
        scenario.WithClaim(new Claim(ClaimTypes.Email, email));
        scenario.WithClaim(new Claim(ClaimTypes.NameIdentifier, accountId));
    }
}
