#pragma warning disable 0618

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading.Tasks;
using Kafe.Data;
using Kafe.Data.Aggregates;
using Kafe.Data.Events;
using Kafe.Legacy;
using Kafe.Legacy.Corrections;
using Kafe.Media;
using Marten;
using Microsoft.Extensions.DependencyInjection;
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
        await SeedProject(projectId);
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

        var project = await Store.QuerySession().Events.AggregateStreamAsync<ProjectInfo>(projectId);
        Assert.Equal(artifactId, project?.ArtifactId);
        var artifact = await Store.QuerySession().LoadAsync<ArtifactInfo>(project.ArtifactId);
        Assert.NotNull(artifact);
        Assert.True(artifact.GetProperty<bool>(
            LegacyBlueprintsCorrection.IsPublishedForUnlimitedTimeProp));
        Assert.Equal(projectName, artifact.Name.Invariant);
        var filmRefs = Assert.IsType<ImmutableArray<ShardReference>>(artifact.Properties["Film"].Value);
        var reference = Assert.Single(filmRefs);
        Assert.Equal(shardId, reference.ShardId.ToString());

        var shard = await Store.QuerySession().Events.AggregateStreamAsync<ShardInfo>(shardId);
        Assert.NotNull(shard);
        Assert.Equal($"{artifactName}.avi", shard.FileName);
        Assert.NotEqual(default, shard.CreatedAt);
        Assert.True(shard.Payload.IsValid);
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

        await ApplyProjectArtifactCorrection();

        var project = await Store.QuerySession().Events.AggregateStreamAsync<ProjectInfo>(projectId);
        Assert.Equal(artifactId, project?.ArtifactId);
    }

    [Fact]
    public async Task ProjectArtifactMigration_MateProject_ReusesModelArtifactId()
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
            var blendInfo = new Kafe.Media.Deprecated.BlendInfo(".blend", Kafe.Const.BlendMimeType);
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

        await ApplyProjectArtifactCorrection();

        var project = await Store.QuerySession().Events.AggregateStreamAsync<ProjectInfo>(projectId);
        Assert.Equal(artifactId, project?.ArtifactId);
        var artifact = await Store.QuerySession().LoadAsync<ArtifactInfo>(artifactId);
        Assert.NotNull(artifact);
        var modelReferences = Assert.IsType<ImmutableArray<ShardReference>>(
            artifact.Properties[LegacyBlueprintsCorrection.BlendProp].Value);
        Assert.Equal(
            [shardId, secondModelShardId],
            modelReferences.Select(r => r.ShardId.ToString())
        );
    }

    [Fact]
    public async Task ProjectArtifactMigration_ProjectWithoutNameOrArtifacts_CreatesUnnamedRootArtifact()
    {
        const string projectId = "migprj00002";
        await SeedProject(projectId);
        await ApplyProjectArtifactCorrection();

        var project = await Store.QuerySession().Events.AggregateStreamAsync<ProjectInfo>(projectId);
        Assert.Equal(
            "D7EFDF16E42",
            project?.ArtifactId
        );
        var artifact = await Store.QuerySession().LoadAsync<ArtifactInfo>(project.ArtifactId);
        Assert.NotNull(artifact);
        Assert.Equal(Kafe.Const.UnnamedProjectName, artifact.Name);

        await using var db = Store.QuerySession();
        var creation = await db.Events.QueryAllRawEvents()
            .SingleAsync(e => e.EventTypeName == "artifact_created" && e.StreamKey == project.ArtifactId);
        var assignment = await db.Events.QueryAllRawEvents()
            .SingleAsync(e => e.EventTypeName == "project_artifact_set" && e.StreamKey == projectId);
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

        var source = await Store.QuerySession().Events.AggregateStreamAsync<ShardInfo>(shardId);
        Assert.NotNull(source);
        var variantLink = Assert.Single(source.Links);
        var linkPayload = Assert.IsType<VariantShardLink>(variantLink.Payload.Value);
        Assert.Equal("sd", linkPayload.Preset);

        var generated = await Store.QuerySession().Events.AggregateStreamAsync<ShardInfo>(
            variantLink.DestinationId);
        Assert.NotNull(generated);
        Assert.True(generated.Payload.IsValid);
        var generatedLink = Assert.Single(generated.Links);
        var generatedFrom = Assert.IsType<GeneratedFromShardLink>(generatedLink.Payload.Value);
        Assert.Equal(conversionId, generatedFrom.ConversionId?.ToString());
        Assert.Equal(shardId, generatedLink.DestinationId);
    }

    private async Task ApplyProjectArtifactCorrection()
    {
        var factory = Host.Server.Services.GetRequiredService<KafeObjectFactory>();
        await using var db = Store.IdentitySession();
        await new ProjectArtifactCorrection(
            factory,
            NullLogger<ProjectArtifactCorrection>.Instance
        ).Apply(db, TestContext.Current.CancellationToken);
        Assert.Empty(db.PendingChanges.InsertsFor<ProjectInfo>());
        Assert.Empty(db.PendingChanges.UpdatesFor<ProjectInfo>());
        Assert.Empty(db.PendingChanges.InsertsFor<ShardInfo>());
        Assert.Empty(db.PendingChanges.UpdatesFor<ShardInfo>());
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private async Task SeedArtifact(string projectId, string artifactId, string? blueprintSlot)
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
                LocalizedString.CreateInvariant("Original artifact"),
                default
            )
        );
        await session.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    private async Task SeedProject(string id)
    {
        await using var session = Store.IdentitySession();
        session.Events.KafeStartStream<ProjectInfo>(id, new ProjectCreated(
            id,
            OwnerId: null,
            CreationMethod.Manual,
            TestSeedData.Group1Hrib,
            ArtifactId: null
        ));
        await session.SaveChangesAsync(TestContext.Current.CancellationToken);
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
