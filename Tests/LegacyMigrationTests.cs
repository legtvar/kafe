#pragma warning disable CS0618

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading.Tasks;
using JasperFx.Events.Projections;
using Kafe.Data;
using Kafe.Data.Aggregates;
using Kafe.Data.Events;
using Kafe.Diagnostics;
using Kafe.Legacy;
using Kafe.Legacy.Corrections;
using Kafe.Media;
using Marten;
using Marten.Events.Daemon;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;
using LegacyMediaInfo = Kafe.Media.Deprecated.MediaInfo;
using LegacyVideoStreamInfo = Kafe.Media.Deprecated.VideoStreamInfo;
using LegacyAudioStreamInfo = Kafe.Media.Deprecated.AudioStreamInfo;

namespace Kafe.Tests;

[Collection(Const.Collections.Api)]
public sealed class LegacyMigrationTests(ApiFixture fixture, ITestOutputHelper testOutput)
    : ApiTestBase(fixture, testOutput)
{
    [Fact]
    public async Task ProjectArtifactMigration_LegacyMetadataAndFilmReferences_ArePreserved()
    {
        const string projectId = "migprj00001";
        const string artifactId = "oldart00001";
        const string shardId = "migvid00001";
        const string projectName = "Legacy film";
        const string artifactName = "Director's cut";
        await SeedProject(
            projectId,
            blueprintFactory: LegacyBlueprintsCorrection.GetFffimu27Blueprint);
        await using (var session = Store.IdentitySession())
        {
            session.Events.KafeAppend(
                projectId,
                new ProjectInfoChanged(
                    projectId,
                    Name: LocalizedString.CreateInvariant(projectName),
                    IsPublishedForUnlimitedTime: true
                ),
                new ProjectArtifactAdded(projectId, artifactId, LegacyBlueprintsCorrection.FilmBlueprintSlot)
            );
            session.Events.StartStream<ArtifactInfo>(
                artifactId,
                new ArtifactCreated(
                    artifactId,
                    CreationMethod.Manual,
                    LocalizedString.CreateInvariant(artifactName),
                    default
                )
            );
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }
        await SeedVideoShard(shardId, artifactId, includeVariant: false);

        await ApplyProjectArtifactCorrection();

        var ct = TestContext.Current.CancellationToken;
        var project = await Store.QuerySession().Events.AggregateStreamAsync<ProjectInfo>(projectId, token: ct);
        Assert.NotNull(project);
        Assert.NotNull(project.ArtifactId);
        Assert.Equal(artifactId, project.ArtifactId);
        var artifact = await Store.QuerySession().LoadAsync<ArtifactInfo>(project.ArtifactId, ct);
        Assert.NotNull(artifact);
        Assert.True(artifact.GetProperty<bool>(
            LegacyBlueprintsCorrection.IsPublishedForUnlimitedTimeProp));
        Assert.Equal(projectName, artifact.Name.Invariant);
        var reference = Assert.IsType<ShardReference>(artifact.Properties["Film"].Value);
        Assert.False(artifact.Properties["Film"].Type.IsArray);
        Assert.Equal(shardId, reference.ShardId.ToString());

        var shard = await Store.QuerySession().Events.AggregateStreamAsync<ShardInfo>(
            shardId,
            token: TestContext.Current.CancellationToken);
        Assert.NotNull(shard);
        Assert.Equal("Legacy_film.avi", shard.FileName);
        Assert.NotEqual(default, shard.CreatedAt);
        Assert.True(shard.Payload.IsValid);
    }

    [Fact]
    public async Task ProjectArtifactMigration_LegacySubtitles_UsesOnlyShardLink()
    {
        const string projectId = "migprjsub00";
        const string artifactId = "oldartsub00";
        const string videoShardId = "vidshard000";
        const string subtitlesShardId = "subshard000";
        await SeedProject(
            projectId,
            blueprintFactory: LegacyBlueprintsCorrection.GetFffimu23Blueprint);
        await SeedArtifact(projectId, artifactId, LegacyBlueprintsCorrection.FilmBlueprintSlot);
        await SeedVideoShard(videoShardId, artifactId, includeVariant: false);
        await SeedSubtitlesShard(subtitlesShardId, artifactId);

        await ApplyProjectArtifactCorrection();

        var ct = TestContext.Current.CancellationToken;
        var artifact = await Store.QuerySession().LoadAsync<ArtifactInfo>(artifactId, ct);
        Assert.NotNull(artifact);
        var video = await Store.QuerySession().Events.AggregateStreamAsync<ShardInfo>(videoShardId, token: ct);
        Assert.NotNull(video);
        var link = Assert.Single(video.Links);
        Assert.IsType<SubtitlesShardLink>(link.Payload.Value);
        Assert.Equal(subtitlesShardId, link.DestinationId.ToString());
        var subtitles = await Store.QuerySession().Events.AggregateStreamAsync<ShardInfo>(
            subtitlesShardId,
            token: ct
        );
        Assert.NotNull(subtitles);
        Assert.Equal("Original_artifact_1.avi", video.FileName);
        Assert.Equal("Original_artifact_2.srt", subtitles.FileName);
    }

    [Fact]
    public async Task ProjectArtifactMigration_SingleVideoAnnotationReference_UsesScalarShardReference()
    {
        const string projectId = "migprjanot0";
        const string artifactId = "oldartanot0";
        const string shardId = "migvidanot0";
        await SeedProject(
            projectId,
            blueprintFactory: LegacyBlueprintsCorrection.GetFffimu23Blueprint);
        await SeedArtifact(
            projectId,
            artifactId,
            LegacyBlueprintsCorrection.VideoAnnotationBlueprintSlot);
        await SeedVideoShard(shardId, artifactId, includeVariant: false);

        await ApplyProjectArtifactCorrection();

        var artifact = await Store.QuerySession().LoadAsync<ArtifactInfo>(
            artifactId,
            TestContext.Current.CancellationToken);
        Assert.NotNull(artifact);
        var property = artifact.Properties[LegacyBlueprintsCorrection.VideoAnnotationProp];
        Assert.False(property.Type.IsArray);
        var reference = Assert.IsType<ShardReference>(property.Value);
        Assert.Equal(shardId, reference.ShardId.ToString());
    }

    [Fact]
    public async Task ProjectArtifactMigration_LegacyNames_AreNormalizedAndShardFileNamesAreSanitized()
    {
        const string projectId = "migprjnam00";
        const string filmArtifactId = "oldartnam00";
        const string annotationArtifactId = "oldartnam01";
        const string coverArtifactId = "oldartnam02";
        const string filmShardId = "migvidnam00";
        const string annotationShardId = "migvidnam01";
        const string firstCoverShardId = "migimgnam00";
        const string secondCoverShardId = "migimgnam01";
        var projectName = LocalizedString.Create(
            (Kafe.Const.InvariantCulture, "Příliš   žluťoučký kůň (2024)"),
            (Kafe.Const.CzechCulture, "Film"),
            (Kafe.Const.SlovakCulture, "Film")
        );
        await SeedProject(
            projectId,
            projectName,
            blueprintFactory: LegacyBlueprintsCorrection.GetFffimu23Blueprint);
        await SeedArtifact(projectId, filmArtifactId, LegacyBlueprintsCorrection.FilmBlueprintSlot);
        await SeedArtifact(
            projectId,
            annotationArtifactId,
            LegacyBlueprintsCorrection.VideoAnnotationBlueprintSlot);
        await SeedArtifact(
            projectId,
            coverArtifactId,
            LegacyBlueprintsCorrection.CoverPhotoBlueprintSlot,
            artifactName: "Cover photo");
        await SeedVideoShard(filmShardId, filmArtifactId, includeVariant: false);
        await SeedVideoShard(annotationShardId, annotationArtifactId, includeVariant: false);
        await SeedImageShard(firstCoverShardId, coverArtifactId);
        await SeedImageShard(secondCoverShardId, coverArtifactId);

        await ApplyProjectArtifactCorrection();

        var ct = TestContext.Current.CancellationToken;
        await using var db = Store.QuerySession();
        var film = await db.LoadAsync<ArtifactInfo>(filmArtifactId, ct);
        Assert.NotNull(film);
        Assert.Equal(projectName, film.Name);
        var annotation = await db.LoadAsync<ArtifactInfo>(annotationArtifactId, ct);
        Assert.NotNull(annotation);
        Assert.Equal(LocalizedString.CreateInvariant("Original artifact"), annotation.Name);
        var cover = await db.LoadAsync<ArtifactInfo>(coverArtifactId, ct);
        Assert.NotNull(cover);
        Assert.Equal("Příliš   žluťoučký kůň (2024) (Cover photos)", cover.Name.Invariant);
        Assert.Equal("Film (Titulní fotografie)", cover.Name[Kafe.Const.CzechCulture]);

        var filmShard = await db.Events.AggregateStreamAsync<ShardInfo>(filmShardId, token: ct);
        Assert.Equal("Prilis_zlutoucky_kun_2024.avi", filmShard?.FileName);
        var annotationShard = await db.Events.AggregateStreamAsync<ShardInfo>(annotationShardId, token: ct);
        Assert.Equal("Original_artifact.avi", annotationShard?.FileName);
        var firstCoverShard = await db.Events.AggregateStreamAsync<ShardInfo>(firstCoverShardId, token: ct);
        Assert.Equal("Prilis_zlutoucky_kun_2024_Cover_photos_1.jpg", firstCoverShard?.FileName);
        var secondCoverShard = await db.Events.AggregateStreamAsync<ShardInfo>(secondCoverShardId, token: ct);
        Assert.Equal("Prilis_zlutoucky_kun_2024_Cover_photos_2.jpg", secondCoverShard?.FileName);
    }

    [Fact]
    public async Task ProjectArtifactMigration_MultipleFilmShards_PreservesArrayForValidation()
    {
        const string projectId = "migprjmult0";
        const string artifactId = "oldartmult0";
        const string firstShardId = "migvidmult0";
        const string secondShardId = "migvidmult1";
        await SeedProject(
            projectId,
            blueprintFactory: LegacyBlueprintsCorrection.GetFffimu27Blueprint);
        await SeedArtifact(projectId, artifactId, LegacyBlueprintsCorrection.FilmBlueprintSlot);
        await SeedVideoShard(firstShardId, artifactId, includeVariant: false);
        await SeedVideoShard(secondShardId, artifactId, includeVariant: false);

        await ApplyProjectArtifactCorrection();

        var artifact = await Store.QuerySession().LoadAsync<ArtifactInfo>(
            artifactId,
            TestContext.Current.CancellationToken);
        Assert.NotNull(artifact);
        var property = artifact.Properties[LegacyBlueprintsCorrection.FilmProp];
        Assert.True(property.Type.IsArray);
        var references = Assert.IsType<ImmutableArray<ShardReference>>(property.Value);
        Assert.Equal(
            [firstShardId, secondShardId],
            references.Select(r => r.ShardId.ToString()));
    }

    [Fact]
    public async Task ProjectArtifactMigration_WmaMainVideo_UsesFilmPropertyAndMainArtifactVideosArray()
    {
        const string projectId = "migprjwma00";
        const string artifactId = "oldartwma00";
        const string shardId = "migvidwma00";
        await SeedProject(projectId, blueprintFactory: LegacyBlueprintsCorrection.GetWmaBlueprint);
        await SeedArtifact(projectId, artifactId, LegacyBlueprintsCorrection.FilmBlueprintSlot);
        await SeedVideoShard(shardId, artifactId, includeVariant: false);

        await ApplyProjectArtifactCorrection();

        var ct = TestContext.Current.CancellationToken;
        var artifact = await Store.QuerySession().LoadAsync<ArtifactInfo>(artifactId, ct);
        Assert.NotNull(artifact);
        var film = Assert.IsType<ShardReference>(artifact.Properties[LegacyBlueprintsCorrection.FilmProp].Value);
        Assert.Equal(shardId, film.ShardId.ToString());

        // NB: the Videos array lives on the project's main artifact, not on the film itself.
        var project = await Store.QuerySession().Events.AggregateStreamAsync<ProjectInfo>(projectId, token: ct);
        Assert.NotNull(project?.ArtifactId);
        var mainArtifact = await Store.QuerySession().LoadAsync<ArtifactInfo>(project.ArtifactId, ct);
        Assert.NotNull(mainArtifact);
        var videos = Assert.IsType<ImmutableArray<ArtifactReference>>(
            mainArtifact.Properties[LegacyBlueprintsCorrection.VideosProp].Value);
        var reference = Assert.Single(videos);
        Assert.Equal(artifactId, reference.ArtifactId.ToString());
    }

    [Fact]
    public async Task ProjectArtifactMigration_WmaMultipleVideos_CreatesArtifactReferences()
    {
        const string projectId = "migprjwma01";
        const string mainArtifactId = "oldartwma10";
        const string secondArtifactId = "oldartwma11";
        const string mainShardId = "migvidwma10";
        const string secondShardId = "migvidwma11";
        await SeedProject(
            projectId,
            legacyName: LocalizedString.CreateInvariant("WMA project"),
            blueprintFactory: LegacyBlueprintsCorrection.GetWmaBlueprint);
        await using (var session = Store.IdentitySession())
        {
            var filmBlueprintFactory = Host.Server.Services.GetRequiredService<KafeObjectFactory>();
            var blueprint = LegacyBlueprintsCorrection.GetLegacyWmaFilmBlueprint(filmBlueprintFactory);
            session.Events.KafeStartStream<BlueprintInfo>(
                Hrib.Parse(blueprint.Id),
                new BlueprintCreated(
                    blueprint.Id,
                    blueprint.CreationMethod,
                    blueprint.OrganizationId,
                    blueprint.Name),
                new BlueprintPropertiesSet(blueprint.Id, blueprint.Properties));
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }
        await SeedArtifact(projectId, mainArtifactId, LegacyBlueprintsCorrection.FilmBlueprintSlot);
        await SeedArtifact(projectId, secondArtifactId, blueprintSlot: null);
        await SeedVideoShard(mainShardId, mainArtifactId, includeVariant: false);
        await SeedVideoShard(secondShardId, secondArtifactId, includeVariant: false);

        await ApplyProjectArtifactCorrection();

        var ct = TestContext.Current.CancellationToken;
        // NB: the Videos array with artifact references lives on the project's main artifact.
        var project = await Store.QuerySession().Events.AggregateStreamAsync<ProjectInfo>(projectId, token: ct);
        Assert.NotNull(project?.ArtifactId);
        var mainArtifact = await Store.QuerySession().LoadAsync<ArtifactInfo>(project.ArtifactId, ct);
        Assert.NotNull(mainArtifact);
        var videos = Assert.IsType<ImmutableArray<ArtifactReference>>(
            mainArtifact.Properties[LegacyBlueprintsCorrection.VideosProp].Value);
        Assert.Equal(
            ImmutableHashSet.Create(mainArtifactId, secondArtifactId),
            videos.Select(v => v.ArtifactId.ToString()).ToImmutableHashSet()
        );

        var main = await Store.QuerySession().LoadAsync<ArtifactInfo>(mainArtifactId, ct);
        Assert.NotNull(main);
        var mainFilm = Assert.IsType<ShardReference>(main.Properties[LegacyBlueprintsCorrection.FilmProp].Value);
        Assert.Equal(mainShardId, mainFilm.ShardId.ToString());

        var second = await Store.QuerySession().LoadAsync<ArtifactInfo>(secondArtifactId, ct);
        Assert.NotNull(second);
        Assert.False(second.IsArchived);
        Assert.Equal(LocalizedString.CreateInvariant("Original artifact"), second.Name);
        var film = Assert.IsType<ShardReference>(second.Properties[LegacyBlueprintsCorrection.FilmProp].Value);
        Assert.Equal(secondShardId, film.ShardId.ToString());

        await using var scope = Host.Server.Services.CreateAsyncScope();
        var factory = scope.ServiceProvider.GetRequiredService<KafeObjectFactory>();
        var validator = scope.ServiceProvider.GetRequiredService<RequirementValidator>();
        var report = await validator.ValidateArtifact(
            mainArtifact,
            LegacyBlueprintsCorrection.GetWmaBlueprint(factory),
            ct,
            propertyNames: ImmutableHashSet.Create(LegacyBlueprintsCorrection.VideosProp)
        );
        Assert.Empty(report.Diagnostics);
    }

    [Fact]
    public async Task ProjectArtifactMigration_RequiredAuthorAndShardArraysWithoutValues_AreMaterializedEmpty()
    {
        const string projectId = "migprjempty";
        await SeedProject(
            projectId,
            blueprintFactory: LegacyBlueprintsCorrection.GetFffimu26Blueprint);

        await ApplyProjectArtifactCorrection();

        var ct = TestContext.Current.CancellationToken;
        var project = await Store.QuerySession().Events.AggregateStreamAsync<ProjectInfo>(projectId, token: ct);
        Assert.NotNull(project?.ArtifactId);
        var artifact = await Store.QuerySession().LoadAsync<ArtifactInfo>(project.ArtifactId, ct);
        Assert.NotNull(artifact);

        var crew = artifact.Properties[LegacyBlueprintsCorrection.CrewProp];
        Assert.True(crew.Type.IsArray);
        Assert.Empty(Assert.IsType<ImmutableArray<AuthorReference>>(crew.Value));
        var coverPhotos = artifact.Properties[LegacyBlueprintsCorrection.CoverPhotosProp];
        Assert.True(coverPhotos.Type.IsArray);
        Assert.Empty(Assert.IsType<ImmutableArray<ShardReference>>(coverPhotos.Value));
    }

    [Fact]
    public async Task ProjectArtifactMigration_RequiredMateArraysWithoutValues_AreMaterializedEmpty()
    {
        const string projectId = "migprjematm";
        await SeedProject(projectId, blueprintFactory: LegacyBlueprintsCorrection.GetMateBlueprint);

        await ApplyProjectArtifactCorrection();

        var ct = TestContext.Current.CancellationToken;
        var project = await Store.QuerySession().Events.AggregateStreamAsync<ProjectInfo>(projectId, token: ct);
        Assert.NotNull(project?.ArtifactId);
        var artifact = await Store.QuerySession().LoadAsync<ArtifactInfo>(project.ArtifactId, ct);
        Assert.NotNull(artifact);

        foreach (var propertyName in new[]
        {
            LegacyBlueprintsCorrection.BlendProp,
            LegacyBlueprintsCorrection.RenderedImagesProp
        })
        {
            var property = artifact.Properties[propertyName];
            Assert.True(property.Type.IsArray);
            Assert.Empty(Assert.IsType<ImmutableArray<ShardReference>>(property.Value));
        }
        Assert.DoesNotContain(LegacyBlueprintsCorrection.RenderedAnimationsProp, artifact.Properties.Keys);
        Assert.DoesNotContain(LegacyBlueprintsCorrection.TexturesProp, artifact.Properties.Keys);
    }

    [Fact]
    public async Task ProjectArtifactMigration_LegacyCreationName_OverwritesMainArtifactName()
    {
        const string projectId = "migprjname0";
        const string artifactId = "oldartname0";
        const string projectName = "Original project name";
        await SeedProject(projectId, LocalizedString.CreateInvariant(projectName));
        await SeedArtifact(
            projectId,
            artifactId,
            LegacyBlueprintsCorrection.FilmBlueprintSlot,
            artifactName: "Film"
        );

        await ApplyProjectArtifactCorrection();

        var ct = TestContext.Current.CancellationToken;
        var artifact = await Store.QuerySession().LoadAsync<ArtifactInfo>(artifactId, ct);
        Assert.NotNull(artifact);
        Assert.Equal(projectName, artifact.Name.Invariant);
    }

    [Fact]
    public async Task ProjectCreatedMapping_NewProjectCreated_IsNotUpcast()
    {
        const string projectId = "newprj00001";
        await using (var session = Store.IdentitySession())
        {
            session.Events.KafeStartStream<ProjectInfo>(projectId, new ProjectCreated(
                projectId,
                OwnerId: null,
                CreationMethod.Api,
                TestSeedData.Group1Hrib,
                ArtifactId: null
            ));
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await using var db = Store.QuerySession();
        var created = await db.Events.QueryAllRawEvents()
            .SingleAsync(
                e => e.StreamKey == projectId && e.EventTypeName == "project_created_v2",
                TestContext.Current.CancellationToken
            );
        Assert.IsType<ProjectCreated>(created.Data);
    }

    [Fact]
    public async Task ProjectArtifactMigration_RemovedArtifact_DeletesWithProjectRootAsSuccessor()
    {
        const string projectId = "migprjdel00";
        const string mainArtifactId = "oldartmain0";
        const string removedArtifactId = "oldartdel00";
        await SeedProject(
            projectId,
            LocalizedString.CreateInvariant("Removed slot project"),
            blueprintFactory: LegacyBlueprintsCorrection.GetFffimu23Blueprint);
        await SeedArtifact(projectId, mainArtifactId, LegacyBlueprintsCorrection.FilmBlueprintSlot);
        await SeedRemovedArtifact(projectId, removedArtifactId);

        await ApplyProjectArtifactCorrection();

        var ct = TestContext.Current.CancellationToken;
        var removed = await Store.QuerySession().LoadAsync<ArtifactInfo>(removedArtifactId, ct);
        Assert.NotNull(removed);
        Assert.True(removed.IsArchived);
        Assert.Equal(mainArtifactId, removed.SuccessorArtifactId);
        Assert.Equal(LocalizedString.CreateInvariant("Original artifact"), removed.Name);
    }

    [Fact]
    public async Task ProjectArtifactMigration_OnlyRemovedArtifacts_CreatesRootAndDeletesRemovedArtifacts()
    {
        const string projectId = "migprjdel01";
        const string removedArtifactId = "oldartdel01";
        await SeedProject(projectId);
        await SeedRemovedArtifact(projectId, removedArtifactId);

        await ApplyProjectArtifactCorrection();

        var ct = TestContext.Current.CancellationToken;
        var project = await Store.QuerySession().Events.AggregateStreamAsync<ProjectInfo>(projectId, token: ct);
        Assert.NotNull(project?.ArtifactId);
        Assert.NotEqual(removedArtifactId, project.ArtifactId);
        var removed = await Store.QuerySession().LoadAsync<ArtifactInfo>(removedArtifactId, ct);
        Assert.NotNull(removed);
        Assert.True(removed.IsArchived);
        Assert.Equal(project.ArtifactId, removed.SuccessorArtifactId);
    }

    [Fact]
    public async Task ProjectArtifactMigration_UnattachedArtifact_IsPreserved()
    {
        const string projectId = "migprjdel02";
        const string artifactId = "oldartdel02";
        await SeedProject(projectId);
        await using (var session = Store.IdentitySession())
        {
            session.Events.StartStream<ArtifactInfo>(
                artifactId,
                new ArtifactCreated(
                    artifactId,
                    CreationMethod.Manual,
                    LocalizedString.CreateInvariant("Unattached artifact"),
                    default
                )
            );
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await ApplyProjectArtifactCorrection();

        var ct = TestContext.Current.CancellationToken;
        var artifact = await Store.QuerySession().LoadAsync<ArtifactInfo>(artifactId, ct);
        Assert.NotNull(artifact);
        // NB: unattached (orphaned) artifacts are intentionally preserved, not deleted.
        Assert.False(artifact.IsArchived);
    }

    [Fact]
    public async Task ProjectArtifactMigration_PlaylistLinkedArtifacts_AreNotDeleted()
    {
        const string projectId = "migprjpls00";
        const string mainArtifactId = "oldartpls00";
        const string removedArtifactId = "oldartpls01";
        const string standaloneArtifactId = "oldartpls02";
        const string playlistId = "playlist001";
        await SeedProject(projectId);
        await SeedArtifact(projectId, mainArtifactId, LegacyBlueprintsCorrection.FilmBlueprintSlot);
        await SeedRemovedArtifact(projectId, removedArtifactId);
        await using (var session = Store.IdentitySession())
        {
            session.Events.StartStream<ArtifactInfo>(
                standaloneArtifactId,
                new ArtifactCreated(
                    standaloneArtifactId,
                    CreationMethod.Manual,
                    LocalizedString.CreateInvariant("Playlist-only artifact"),
                    default
                )
            );
            session.Events.KafeStartStream<PlaylistInfo>(
                playlistId,
                new PlaylistCreated(
                    playlistId,
                    CreationMethod.Manual,
                    TestSeedData.Org1Hrib,
                    LocalizedString.CreateInvariant("Linked artifacts")
                ),
                new PlaylistEntriesSet(
                    playlistId,
                    [
                        new PlaylistEntry(removedArtifactId, PlaylistEntry.DefaultPropertyName),
                        new PlaylistEntry(standaloneArtifactId, PlaylistEntry.DefaultPropertyName)
                    ]
                )
            );
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await ApplyProjectArtifactCorrection();

        var ct = TestContext.Current.CancellationToken;
        await using var db = Store.QuerySession();
        var artifacts = await db.LoadManyAsync<ArtifactInfo>([removedArtifactId, standaloneArtifactId], ct);
        Assert.All(artifacts, artifact => Assert.False(artifact.IsArchived));
    }

    [Fact]
    public async Task ProjectArtifactMigration_PlaylistOnlyVideo_AssignsFilmProperty()
    {
        const string projectId = "migprjplv00";
        const string artifactId = "oldartplv00";
        const string shardId = "migvidplv00";
        const string playlistId = "playlistplv";
        await SeedProject(projectId);
        await using (var session = Store.IdentitySession())
        {
            session.Events.StartStream<ArtifactInfo>(
                artifactId,
                new ArtifactCreated(
                    artifactId,
                    CreationMethod.Manual,
                    LocalizedString.CreateInvariant("Playlist-only video"),
                    default
                )
            );
            session.Events.KafeStartStream<PlaylistInfo>(
                playlistId,
                new PlaylistCreated(
                    playlistId,
                    CreationMethod.Manual,
                    TestSeedData.Org1Hrib,
                    LocalizedString.CreateInvariant("Playlist")
                ),
                new PlaylistEntriesSet(
                    playlistId,
                    [new PlaylistEntry(artifactId, PlaylistEntry.DefaultPropertyName)]
                )
            );
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }
        await SeedVideoShard(shardId, artifactId, includeVariant: false);
        var playlist = await Store.QuerySession().LoadAsync<PlaylistInfo>(
            playlistId,
            TestContext.Current.CancellationToken);
        Assert.NotNull(playlist);
        Assert.Equal(artifactId, playlist.EntryIds.Single().ArtifactId.ToString());

        await ApplyProjectArtifactCorrection();

        var artifact = await Store.QuerySession().LoadAsync<ArtifactInfo>(
            artifactId,
            TestContext.Current.CancellationToken);
        Assert.NotNull(artifact);
        Assert.False(artifact.IsArchived);
        var film = Assert.IsType<ShardReference>(artifact.Properties[LegacyBlueprintsCorrection.FilmProp].Value);
        Assert.Equal(shardId, film.ShardId.ToString());
        var shard = await Store.QuerySession().Events.AggregateStreamAsync<ShardInfo>(
            shardId,
            token: TestContext.Current.CancellationToken);
        Assert.Equal("Playlist-only_video.avi", shard?.FileName);
    }

    [Fact]
    public async Task ProjectArtifactMigration_NullFilmSlot_ReusesOriginalArtifactId()
    {
        const string projectId = "migprjnull0";
        const string artifactId = "oldartnull0";
        const string shardId = "migvidnull0";
        await SeedProject(projectId);
        await SeedArtifact(projectId, artifactId, blueprintSlot: null);
        await SeedVideoShard(shardId, artifactId, includeVariant: false);
        await using (var read = Store.QuerySession())
        {
            var shard = await read.LoadAsync<ShardInfo>(shardId, TestContext.Current.CancellationToken);
            Assert.NotNull(shard);
            Assert.True(shard.Payload.IsValid);
        }

        await ApplyProjectArtifactCorrection();

        var project = await Store.QuerySession().Events.AggregateStreamAsync<ProjectInfo>(
            projectId,
            token: TestContext.Current.CancellationToken);
        Assert.Equal(artifactId, project?.ArtifactId);
    }

    [Fact]
    public async Task ProjectArtifactMigration_MultipleModelArtifacts_CreateNewMainArtifactWithAllReferences()
    {
        const string projectId = "migprjmate0";
        const string artifactId = "oldartmate0";
        const string shardId = "migblnd0000";
        const string secondModelArtifactId = "oldartmate1";
        const string secondModelShardId = "migblnd0001";
        await SeedProject(projectId);
        await SeedArtifact(projectId, artifactId, LegacyBlueprintsCorrection.BlendBlueprintSlot);
        await SeedArtifact(projectId, secondModelArtifactId, LegacyBlueprintsCorrection.BlendBlueprintSlot);
        await using (var session = Store.IdentitySession())
        {
            var blendInfo = new Kafe.Media.Deprecated.BlendInfo(".blend", Kafe.Const.BlendMimeType, [], null);
            session.Events.KafeStartStream<ShardInfo>(
                shardId,
                new BlendShardCreated(shardId, CreationMethod.Manual, artifactId, blendInfo)
            );
            session.Events.KafeStartStream<ShardInfo>(
                secondModelShardId,
                new BlendShardCreated(
                    secondModelShardId,
                    CreationMethod.Manual,
                    secondModelArtifactId,
                    blendInfo
                )
            );
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await RebuildAllProjections();
        await using (var read = Store.QuerySession())
        {
            var firstModel = await read.LoadAsync<ShardInfo>(shardId, TestContext.Current.CancellationToken);
            var secondModel = await read.LoadAsync<ShardInfo>(
                secondModelShardId,
                TestContext.Current.CancellationToken);
            Assert.NotNull(firstModel);
            Assert.NotNull(secondModel);
            Assert.True(firstModel.Payload.IsValid);
            Assert.True(secondModel.Payload.IsValid);
        }
        await ApplyProjectArtifactCorrection();

        var ct = TestContext.Current.CancellationToken;
        var project = await Store.QuerySession().Events.AggregateStreamAsync<ProjectInfo>(projectId, token: ct);
        Assert.NotNull(project?.ArtifactId);
        Assert.NotEqual(artifactId, project.ArtifactId);
        Assert.NotEqual(secondModelArtifactId, project.ArtifactId);
        var artifact = await Store.QuerySession().LoadAsync<ArtifactInfo>(project.ArtifactId, ct);
        Assert.NotNull(artifact);
        var modelReferences = Assert.IsType<ImmutableArray<ShardReference>>(
            artifact.Properties[LegacyBlueprintsCorrection.BlendProp].Value);
        Assert.Equal(
            [shardId, secondModelShardId],
            modelReferences.Select(r => r.ShardId.ToString())
        );
    }

    [Fact]
    public async Task ProjectArtifactMigration_ProjectWithoutNameOrArtifacts_CreatesRootArtifactWithEmptyName()
    {
        const string projectId = "migprj00002";
        await SeedProject(projectId);
        await ApplyProjectArtifactCorrection();

        var ct = TestContext.Current.CancellationToken;
        var project = await Store.QuerySession().Events.AggregateStreamAsync<ProjectInfo>(projectId, token: ct);
        Assert.NotNull(project);
        Assert.NotNull(project.ArtifactId);
        Assert.Equal("D7EFDF16E42", project.ArtifactId);
        var artifact = await Store.QuerySession().LoadAsync<ArtifactInfo>(project.ArtifactId, ct);
        Assert.NotNull(artifact);
        Assert.Equal(LocalizedString.Empty, artifact.Name);

        await using var db = Store.QuerySession();
        var creation = await db.Events.QueryAllRawEvents()
            .SingleAsync(
                e => e.EventTypeName == "artifact_created" && e.StreamKey == project.ArtifactId,
                TestContext.Current.CancellationToken);
        var assignment = await db.Events.QueryAllRawEvents()
            .SingleAsync(
                e => e.EventTypeName == "project_artifact_set" && e.StreamKey == projectId,
                TestContext.Current.CancellationToken);
        Assert.True(creation.Sequence < assignment.Sequence);
    }

    [Fact]
    public async Task VariantShardMigration_LegacyGeneratedVariant_CreatesLinkedShard()
    {
        const string shardId = "migvid00002";
        const string artifactId = "oldart00002";
        const string conversionId = "migcnv00001";
        await SeedVideoShard(shardId, artifactId, includeVariant: true);
        await using (var session = Store.IdentitySession())
        {
            session.Events.KafeStartStream<VideoConversionInfo>(
                conversionId,
                new VideoConversionCreated(conversionId, shardId, "sd"),
                new VideoConversionCompleted(conversionId)
            );
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await ApplyProjectArtifactCorrection();

        var correction = new VariantShardCorrection(NullLogger<VariantShardCorrection>.Instance);
        await using var db = Store.IdentitySession();
        await correction.Apply(db, TestContext.Current.CancellationToken);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var source = await Store.QuerySession().Events.AggregateStreamAsync<ShardInfo>(
            shardId,
            token: TestContext.Current.CancellationToken);
        Assert.NotNull(source);
        var variantLink = Assert.Single(source.Links);
        var linkPayload = Assert.IsType<VariantShardLink>(variantLink.Payload.Value);
        Assert.Equal("sd", linkPayload.Preset);

        var generated = await Store.QuerySession().Events.AggregateStreamAsync<ShardInfo>(
            variantLink.DestinationId,
            token: TestContext.Current.CancellationToken);
        Assert.NotNull(generated);
        Assert.Equal("oldart00002_sd.webm", generated.FileName);
        Assert.True(generated.Payload.IsValid);
        var generatedLink = Assert.Single(generated.Links);
        var generatedFrom = Assert.IsType<VideoConversionShardLink>(generatedLink.Payload.Value);
        Assert.Equal(conversionId, generatedFrom.VideoConversionId?.ToString());
        Assert.Equal(shardId, generatedLink.DestinationId);

        await using var read = Store.QuerySession();
        var generatedCreation = await read.Events.QueryAllRawEvents()
            .SingleAsync(
                e => e.StreamKey == variantLink.DestinationId && e.EventTypeName == "shard_created",
                TestContext.Current.CancellationToken
            );
        var sourceLinkAdded = await read.Events.QueryAllRawEvents()
            .SingleAsync(
                e => e.StreamKey == shardId && e.EventTypeName == "shard_link_added",
                TestContext.Current.CancellationToken
            );
        Assert.True(generatedCreation.Sequence < sourceLinkAdded.Sequence);
    }

    private async Task ApplyProjectArtifactCorrection()
    {
        var factory = Host.Server.Services.GetRequiredService<KafeObjectFactory>();
        await using var db = Store.IdentitySession();
        await new ProjectArtifactCorrection(
            factory,
            NullLogger<ProjectArtifactCorrection>.Instance
        ).Apply(db, TestContext.Current.CancellationToken);
        await new ShardRenameCorrection().Apply(db, TestContext.Current.CancellationToken);
        Assert.Empty(db.PendingChanges.InsertsFor<ProjectInfo>());
        Assert.Empty(db.PendingChanges.UpdatesFor<ProjectInfo>());
        Assert.Empty(db.PendingChanges.InsertsFor<ShardInfo>());
        Assert.Empty(db.PendingChanges.UpdatesFor<ShardInfo>());
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private async Task SeedArtifact(
        string projectId,
        string artifactId,
        string? blueprintSlot,
        string artifactName = "Original artifact"
    )
    {
        await using var session = Store.IdentitySession();
        session.Events.KafeAppend(
            projectId,
            new ProjectArtifactAdded(projectId, artifactId, blueprintSlot)
        );
        session.Events.StartStream<ArtifactInfo>(
            artifactId,
            new ArtifactCreated(
                artifactId,
                CreationMethod.Manual,
                LocalizedString.CreateInvariant(artifactName),
                default
            )
        );
        await session.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private async Task SeedRemovedArtifact(string projectId, string artifactId)
    {
        await SeedArtifact(projectId, artifactId, LegacyBlueprintsCorrection.CoverPhotoBlueprintSlot);
        await using var session = Store.IdentitySession();
        session.Events.KafeAppend(projectId, new ProjectArtifactRemoved(projectId, artifactId));
        await session.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private async Task SeedProject(
        string id,
        LocalizedString? legacyName = null,
        Func<KafeObjectFactory, BlueprintInfo>? blueprintFactory = null
    )
    {
        var ct = TestContext.Current.CancellationToken;
        BlueprintInfo? blueprint = null;
        if (blueprintFactory is not null)
        {
            blueprint = blueprintFactory(
                Host.Server.Services.GetRequiredService<KafeObjectFactory>());
            if (blueprint.OrganizationId is string organizationId)
            {
                // The permission projection resolves a blueprint's parent organization when it
                // processes BlueprintCreated, so the org must be committed before the blueprint.
                await TestOrganizationSeeding.EnsureAsync(Store, organizationId, ct);
            }
        }

        await using (var session = Store.IdentitySession())
        {
            session.Events.KafeStartStream<ProjectInfo>(id, new LegacyProjectCreated(
                id,
                OwnerId: null,
                CreationMethod.Manual,
                TestSeedData.Group1Hrib,
                ArtifactId: null,
                Name: legacyName
            ));
            if (blueprint is not null)
            {
                session.Events.KafeStartStream<BlueprintInfo>(
                    Hrib.Parse(blueprint.Id),
                    new BlueprintCreated(
                        blueprint.Id,
                        blueprint.CreationMethod,
                        blueprint.OrganizationId,
                        blueprint.Name),
                    new BlueprintPropertiesSet(blueprint.Id, blueprint.Properties));
                session.Events.KafeAppend(
                    TestSeedData.Group1Hrib,
                    new ProjectGroupInfoChanged(TestSeedData.Group1Hrib, BlueprintId: blueprint.Id));
            }
            await session.SaveChangesAsync(ct);
        }
    }

    private async Task SeedSubtitlesShard(string id, string artifactId)
    {
        await using (var session = Store.IdentitySession())
        {
            session.Events.KafeStartStream<ShardInfo>(id, new SubtitlesShardCreated(
                id,
                CreationMethod.Manual,
                artifactId,
                new Kafe.Media.Deprecated.SubtitlesInfo(
                    ".srt",
                    "application/x-subrip",
                    "en",
                    "subrip",
                    null,
                    false
                )
            ));
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }
        await RebuildAllProjections();
    }

    private async Task SeedImageShard(string id, string artifactId)
    {
        await using (var session = Store.IdentitySession())
        {
            session.Events.KafeStartStream<ShardInfo>(id, new ImageShardCreated(
                id,
                CreationMethod.Manual,
                artifactId,
                new Kafe.Media.Deprecated.ImageInfo(
                    ".jpg",
                    "image/jpeg",
                    "jpeg",
                    800,
                    600,
                    false
                )
            ));
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }
        await RebuildAllProjections();
    }

    private async Task SeedVideoShard(string id, string artifactId, bool includeVariant)
    {
        var original = CreateOriginalMediaInfo();
        await using (var session = Store.IdentitySession())
        {
            session.Events.KafeStartStream<ShardInfo>(id, new VideoShardCreated(
                id,
                CreationMethod.Manual,
                artifactId,
                original
            ));
            if (includeVariant)
            {
                session.Events.KafeAppend(id, new VideoShardVariantAdded(id, "sd", original with
                {
                    FileExtension = ".webm",
                    MimeType = "video/x-matroska"
                }));
            }

            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        // NB: Marten does not use upcasters when STORING new events, which means that in the case above, the ShardInfo
        //     projection is not not triggered and fails later on when a valid ShardInfoChanged is appended. To avoid
        //     that we just rebuild everything. It's a bit wasteful but it's fine since in these tests there's barely
        //     anything in the DB.
        await RebuildAllProjections();
    }

    private async Task RebuildAllProjections()
    {
        var coordinator = ProjectionCoordinator
            ?? throw new InvalidOperationException("The projection coordinator is not available.");
        await coordinator.PauseAsync();
        try
        {
            var logger = Host.Server.Services.GetRequiredService<ILogger<LegacyMigrationTests>>();
            using var daemon = await Store.BuildProjectionDaemonAsync(logger: logger);
            var projections = ((DocumentStore)Store).Options.Projections.All
                .Where(p => p.Lifecycle != ProjectionLifecycle.Live)
                .Select(p => p.Name)
                .Distinct()
                .Order()
                .ToArray();
            foreach (var projection in projections)
            {
                await daemon.RebuildProjectionAsync(
                    projection,
                    TimeSpan.FromMinutes(30),
                    TestContext.Current.CancellationToken
                );
            }
        }
        finally
        {
            await coordinator.ResumeAsync();
        }
    }

    private static LegacyMediaInfo CreateOriginalMediaInfo()
    {
        return new LegacyMediaInfo(
            ".avi",
            "avi",
            "video/x-msvideo",
            1234,
            TimeSpan.FromSeconds(30),
            1000,
            [new LegacyVideoStreamInfo("mpeg4", 800, 720, 576, 25)],
            [new LegacyAudioStreamInfo("pcm_s16le", 128000, 2, 48000)],
            []
        );
    }
}
