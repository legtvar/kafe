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
using Kafe.Legacy.Corrections;
using Kafe.Media;
using Marten;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Kafe.Tests;

[Collection(Const.Collections.Api)]
public sealed class PlaylistDetailEndpointTests(ApiFixture fixture, ITestOutputHelper testOutput)
    : ApiTestBase(fixture, testOutput)
{
    [Fact]
    public async Task PlaylistDetail_EntryLifecycle_UsesLogicalNameAndReportsUnavailableEntries()
    {
        const string artifactId = "playlvid000";
        const string missingArtifactId = "playlmis000";
        const string firstShardId = "playlshr000";
        const string replacementShardId = "playlshr001";
        const string playlistId = "playlistpl0";
        await SeedVideoArtifact(artifactId, firstShardId, "Logical video name");
        await SeedShard(replacementShardId);
        await using (var session = Store.IdentitySession())
        {
            session.Store(PlaylistInfo.Create(
                TestSeedData.Org1Hrib,
                LocalizedString.CreateInvariant("Playlist")
            ) with
            {
                Id = playlistId,
                EntryIds =
                [
                    new(artifactId, PlaylistEntry.DefaultPropertyName),
                    new(missingArtifactId, PlaylistEntry.DefaultPropertyName)
                ]
            });
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }
        await WaitForProjections();

        var initial = await GetPlaylist(playlistId);
        Assert.Equal(2, initial.Entries.Length);
        var available = initial.Entries[0];
        Assert.True(available.IsAvailable);
        Assert.Equal(artifactId, available.Id.ToString());
        Assert.Equal("Logical video name", available.Name.Invariant);
        Assert.Equal(PlaylistEntry.DefaultPropertyName, available.PropertyName);
        var unavailable = initial.Entries[1];
        Assert.False(unavailable.IsAvailable);
        Assert.Equal(missingArtifactId, unavailable.Id.ToString());
        Assert.False(string.IsNullOrWhiteSpace(unavailable.Error));

        await using (var scope = Host.Server.Services.CreateAsyncScope())
        {
            var artifacts = scope.ServiceProvider.GetRequiredService<ArtifactService>();
            var ct = TestContext.Current.CancellationToken;
            var artifact = (await artifacts.Load(artifactId, ct)).Unwrap();
            var factory = scope.ServiceProvider.GetRequiredService<KafeObjectFactory>();
            (await artifacts.Upsert(artifact with
            {
                Properties = artifact.Properties.SetItem(
                    LegacyBlueprintsCorrection.FilmProp,
                    factory.Wrap(new ShardReference(replacementShardId))
                )
            }, ct)).Unwrap();
            var playlists = scope.ServiceProvider.GetRequiredService<PlaylistService>();
            var resolved = (await playlists.ResolveEntry(
                new PlaylistEntry(artifactId, PlaylistEntry.DefaultPropertyName),
                ct
            )).Unwrap();
            Assert.Equal(replacementShardId, resolved.Shard.Id.ToString());
        }

        var afterReplacement = await GetPlaylist(playlistId);
        Assert.True(afterReplacement.Entries[0].IsAvailable);
        Assert.Equal("Logical video name", afterReplacement.Entries[0].Name.Invariant);
        Assert.False(afterReplacement.Entries[1].IsAvailable);
    }

    [Fact]
    public async Task PlaylistEntriesSet_LegacyStringIds_UpcastsToPlaylistEntries()
    {
        const string playlistId = "playlistup0";
        await using (var session = Store.IdentitySession())
        {
            session.Events.KafeStartStream<PlaylistInfo>(
                playlistId,
                new LegacyPlaylistEntriesSet(playlistId, ["playlvid000"])
            );
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await using var query = Store.QuerySession();
        var raw = await query.Events.QueryAllRawEvents()
            .SingleAsync(
                e => e.StreamKey == playlistId && e.EventTypeName == "playlist_entries_set",
                TestContext.Current.CancellationToken);
        var entries = Assert.IsType<PlaylistEntriesSet>(raw.Data).EntryIds;
        var entry = Assert.Single(entries);
        Assert.Equal("playlvid000", entry.ArtifactId.ToString());
        Assert.Equal(PlaylistEntry.DefaultPropertyName, entry.PropertyName);
    }

    [Fact]
    public async Task PlaylistEntriesSet_NewEvent_UsesV2Alias()
    {
        const string playlistId = "playlistv20";
        await using (var session = Store.IdentitySession())
        {
            session.Events.KafeStartStream<PlaylistInfo>(
                playlistId,
                new PlaylistEntriesSet(
                    playlistId,
                    [new PlaylistEntry("playlvid000", PlaylistEntry.DefaultPropertyName)]
                )
            );
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await using var query = Store.QuerySession();
        var raw = await query.Events.QueryAllRawEvents()
            .SingleAsync(
                e => e.StreamKey == playlistId && e.EventTypeName == "playlist_entries_set_v2",
                TestContext.Current.CancellationToken);
        var entry = Assert.Single(Assert.IsType<PlaylistEntriesSet>(raw.Data).EntryIds);
        Assert.Equal("playlvid000", entry.ArtifactId.ToString());
        Assert.Equal(PlaylistEntry.DefaultPropertyName, entry.PropertyName);
    }

    private async Task<PlaylistDetailDto> GetPlaylist(string playlistId)
    {
        var response = await Host.Scenario(c =>
        {
            c.WithClaim(new Claim(ClaimTypes.Email, TestSeedData.AdminEmail));
            c.WithClaim(new Claim(ClaimTypes.NameIdentifier, TestSeedData.AdminHrib));
            c.Get.Url($"/api/v1/playlist/{playlistId}");
            c.StatusCodeShouldBe(HttpStatusCode.OK);
        });
        return await response.ReadAsJsonAsync<PlaylistDetailDto>();
    }

    private async Task SeedVideoArtifact(string artifactId, string shardId, string name)
    {
        await using var scope = Host.Server.Services.CreateAsyncScope();
        var factory = scope.ServiceProvider.GetRequiredService<KafeObjectFactory>();
        await using var session = Store.IdentitySession();
        session.Events.KafeStartStream<ArtifactInfo>(artifactId, new ArtifactCreated(
            artifactId,
            CreationMethod.Api,
            LocalizedString.CreateInvariant(name),
            default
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
        session.Events.KafeAppend(artifactId, new ArtifactPropertiesSet(
            artifactId,
            new Dictionary<string, ArtifactPropertySetter>
            {
                [LegacyBlueprintsCorrection.FilmProp] = new(
                    factory.Wrap(new ShardReference(shardId)),
                    ExistingValueHandling.OverwriteExisting
                )
            }.ToImmutableDictionary()
        ));
        await session.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private async Task SeedShard(string shardId)
    {
        await using var scope = Host.Server.Services.CreateAsyncScope();
        var factory = scope.ServiceProvider.GetRequiredService<KafeObjectFactory>();
        await using var session = Store.IdentitySession();
        session.Events.KafeStartStream<ShardInfo>(shardId, new ShardCreated(
            shardId,
            $"{shardId}.png",
            CreationMethod.Api,
            1,
            "image/png",
            factory.Wrap(new ImageInfo(".png", "image/png", "png", 100, 100))
        ));
        await session.SaveChangesAsync(TestContext.Current.CancellationToken);
    }
}
