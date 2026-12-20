using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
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
public class WorkflowPermissionTests(ApiFixture fixture, ITestOutputHelper testOutput)
    : ApiTestBase(fixture, testOutput)
{
    private const string ProjectId = "workflowpr1";
    private const string OtherProjectId = "workflowpr2";
    private const string ArtifactId = "workflowar1";
    private const string OtherArtifactId = "workflowar2";
    private const string ShardId = "workflowshr";
    private const string PropertyName = "Media";

    [Fact]
    public async Task ProjectWorkflow_ProjectArtifactShardLifecycle_UpdatesInheritedPermissions()
    {
        await CreateProjectWithArtifact(ProjectId, ArtifactId, TestSeedData.UserHrib);
        await AssertPermission(ArtifactId, TestSeedData.UserHrib, ExpectedUserPermission);
        await AssertPermission(ShardId, TestSeedData.UserHrib, Permission.None);

        await AddShardToArtifact(ArtifactId);
        await AssertPermission(ShardId, TestSeedData.UserHrib, ExpectedUserPermission);
        var shardPerms = await LoadPermissionInfo(ShardId);
        Assert.Contains(ArtifactId, shardPerms.GetParents());
        Assert.Contains(ProjectId, shardPerms.GetGrantors());

        await RemoveShardFromArtifact(ArtifactId);
        await AssertPermission(ShardId, TestSeedData.UserHrib, Permission.None);

        await AddShardToArtifact(ArtifactId);
        await AssertPermission(ShardId, TestSeedData.UserHrib, ExpectedUserPermission);

        await using (var scope = Host.Server.Services.CreateAsyncScope())
        {
            var artifactService = scope.ServiceProvider.GetRequiredService<ArtifactService>();
            var projectService = scope.ServiceProvider.GetRequiredService<ProjectService>();
            var ct = TestContext.Current.CancellationToken;
            (await artifactService.Upsert(ArtifactInfo.Create() with { Id = OtherArtifactId }, ct)).Unwrap();
            var project = (await projectService.Load(ProjectId, ct)).Unwrap();
            (await projectService.Upsert(
                project with { ArtifactId = OtherArtifactId },
                existingEntityHandling: ExistingEntityHandling.Update,
                token: ct)).Unwrap();
        }
        await WaitForProjections();

        await AssertPermission(ArtifactId, TestSeedData.UserHrib, Permission.None);
        await AssertPermission(OtherArtifactId, TestSeedData.UserHrib, ExpectedUserPermission);
        await AssertPermission(ShardId, TestSeedData.UserHrib, Permission.None);

        await AddShardToArtifact(OtherArtifactId);
        await CreateProjectWithArtifact(OtherProjectId, OtherArtifactId, TestSeedData.UserHrib);
        var sharedArtifactPerms = await LoadPermissionInfo(OtherArtifactId);
        Assert.Equal(
            new[] { OtherProjectId, ProjectId }.Order(StringComparer.Ordinal),
            sharedArtifactPerms.GetParents().Order(StringComparer.Ordinal));
        await AssertPermission(ShardId, TestSeedData.UserHrib, ExpectedUserPermission);
    }

    [Fact]
    public async Task ProjectWorkflow_ArtifactReference_InheritsProjectPermissions()
    {
        await CreateProjectWithArtifact(ProjectId, ArtifactId, TestSeedData.UserHrib);
        await using var scope = Host.Server.Services.CreateAsyncScope();
        var factory = scope.ServiceProvider.GetRequiredService<KafeObjectFactory>();
        var artifacts = scope.ServiceProvider.GetRequiredService<ArtifactService>();
        var ct = TestContext.Current.CancellationToken;
        (await artifacts.Upsert(ArtifactInfo.Create() with { Id = OtherArtifactId }, ct)).Unwrap();
        var artifact = (await artifacts.Load(ArtifactId, ct)).Unwrap();
        (await artifacts.Upsert(artifact with
        {
            Properties = artifact.Properties.SetItem(
                LegacyBlueprintsCorrection.VideosProp,
                factory.Wrap(ImmutableArray.Create(new ArtifactReference(OtherArtifactId)))
            )
        }, ct)).Unwrap();
        await WaitForProjections();

        await AssertPermission(OtherArtifactId, TestSeedData.UserHrib, ExpectedUserPermission);
        var referencedPerms = await LoadPermissionInfo(OtherArtifactId);
        Assert.Contains(ArtifactId, referencedPerms.GetParents());
        Assert.Contains(ProjectId, referencedPerms.GetGrantors());

        artifact = (await artifacts.Load(ArtifactId, ct)).Unwrap();
        (await artifacts.Upsert(artifact with
        {
            Properties = artifact.Properties.Remove(LegacyBlueprintsCorrection.VideosProp)
        }, ct)).Unwrap();
        await WaitForProjections();
        await AssertPermission(OtherArtifactId, TestSeedData.UserHrib, Permission.None);
    }

    private const Permission ExpectedUserPermission =
        Permission.Read | Permission.Append | Permission.Inspect | Permission.Write;

    private async Task CreateProjectWithArtifact(string projectId, string artifactId, string ownerId)
    {
        await using var scope = Host.Server.Services.CreateAsyncScope();
        var artifactService = scope.ServiceProvider.GetRequiredService<ArtifactService>();
        var projectService = scope.ServiceProvider.GetRequiredService<ProjectService>();
        var ct = TestContext.Current.CancellationToken;

        var existingArtifact = await artifactService.Load(artifactId, ct);
        if (existingArtifact.HasError)
        {
            (await artifactService.Upsert(ArtifactInfo.Create() with { Id = artifactId }, ct)).Unwrap();
        }

        (await projectService.Upsert(
            ProjectInfo.Create(TestSeedData.Group1Hrib) with
            {
                Id = projectId,
                ArtifactId = artifactId
            },
            ownerId: Hrib.Parse(ownerId),
            existingEntityHandling: ExistingEntityHandling.Insert,
            token: ct)).Unwrap();
        await WaitForProjections();
    }

    private async Task AddShardToArtifact(string artifactId)
    {
        await using var scope = Host.Server.Services.CreateAsyncScope();
        var factory = scope.ServiceProvider.GetRequiredService<KafeObjectFactory>();
        var artifactService = scope.ServiceProvider.GetRequiredService<ArtifactService>();
        var ct = TestContext.Current.CancellationToken;

        await using var query = Store.QuerySession();
        if (!(await query.Query<ShardInfo>().AnyAsync(s => s.Id == ShardId, ct)))
        {
            await using var session = Store.LightweightSession();
            session.Events.StartStream<ShardInfo>(
                ShardId,
                new ShardCreated(
                    ShardId,
                    "workflow.png",
                    CreationMethod.Manual,
                    1,
                    "image/png",
                    factory.Wrap(new ImageInfo(".png", "image/png", "png", 100, 100))));
            await session.SaveChangesAsync(ct);
        }

        var artifact = (await artifactService.Load(artifactId, ct)).Unwrap();
        var properties = artifact.Properties.SetItem(
            PropertyName,
            factory.Wrap(new ShardReference(Hrib.Parse(ShardId))));
        (await artifactService.Upsert(artifact with { Properties = properties }, ct)).Unwrap();
        await WaitForProjections();
    }

    private async Task RemoveShardFromArtifact(string artifactId)
    {
        await using var scope = Host.Server.Services.CreateAsyncScope();
        var artifactService = scope.ServiceProvider.GetRequiredService<ArtifactService>();
        var ct = TestContext.Current.CancellationToken;
        var artifact = (await artifactService.Load(artifactId, ct)).Unwrap();

        (await artifactService.Upsert(artifact with
        {
            Properties = artifact.Properties.Remove(PropertyName)
        }, ct)).Unwrap();
        await WaitForProjections();
    }

    private async Task<EntityPermissionInfo> LoadPermissionInfo(string entityId)
    {
        await using var query = Store.QuerySession();
        return (await query.KafeLoadAsync<EntityPermissionInfo>(Hrib.Parse(entityId), TestContext.Current.CancellationToken))
            .Unwrap();
    }

    private async Task AssertPermission(string entityId, string accountId, Permission expected)
    {
        await using var scope = Host.Server.Services.CreateAsyncScope();
        var entityService = scope.ServiceProvider.GetRequiredService<EntityService>();
        var actual = await entityService.GetPermission(
            Hrib.Parse(entityId),
            Hrib.Parse(accountId),
            TestContext.Current.CancellationToken);

        Assert.Equal(expected, actual);
    }
}
