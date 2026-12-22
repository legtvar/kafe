using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using JasperFx.Events.Daemon;
using Kafe.Data;
using Kafe.Data.Aggregates;
using Kafe.Data.Documents;
using Kafe.Data.Events;
using Kafe.Data.Projections;
using Kafe.Media;
using Marten;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using VerifyXunit;
using Xunit;

namespace Kafe.Tests;

[Collection(Const.Collections.Api)]
public class EntityPermissionSnapshotTests(ApiFixture fixture, ITestOutputHelper testOutput)
    : ApiTestBase(fixture, testOutput)
{
    [Fact]
    public async Task EntityPermissionEventProjection_AfterSeeding_MatchesSnapshots()
    {
        Assert.NotNull(ProjectionCoordinator);
        await ProjectionCoordinator.PauseAsync();

        try
        {
            await EntityPermissionSnapshotSeedData.PopulateAsync(Store);
            await RebuildPermissionProjection();
            await AssertEntityCounts();
            await Task.WhenAll(
                VerifyProjectionTable<EntityPermissionInfo>("EntityPermissionInfo"),
                VerifyProjectionTable<RoleMembersInfo>("RoleMembersInfo"));
        }
        finally
        {
            await ProjectionCoordinator.ResumeAsync();
        }
    }

    private async Task RebuildPermissionProjection()
    {
        var logger = Host.Server.Services.GetRequiredService<ILogger<EntityPermissionSnapshotTests>>();
        using var daemon = await Store.BuildProjectionDaemonAsync(logger: logger);
        await daemon.RebuildProjectionAsync<EntityPermissionEventProjection>(CancellationToken.None);
    }

    private async Task AssertEntityCounts()
    {
        await using var query = Store.QuerySession();
        Assert.Equal(2, await query.Query<OrganizationInfo>().CountAsync(x => x.Id.StartsWith("snaporg")));
        Assert.Equal(4, await query.Query<ProjectGroupInfo>().CountAsync(x => x.Id.StartsWith("snapgrp")));
        Assert.Equal(16, await query.Query<ProjectInfo>().CountAsync(x => x.Id.StartsWith("snapprj")));
        Assert.Equal(16, await query.Query<ArtifactInfo>().CountAsync(x => x.Id.StartsWith("snapart")));
        Assert.Equal(32, await query.Query<ShardInfo>().CountAsync(x => x.Id.StartsWith("snapshd")));
        Assert.Equal(72, await query.Query<EntityPermissionInfo>().CountAsync(x => x.Id.StartsWith("snap")));
        Assert.Equal(2, await query.Query<RoleMembersInfo>().CountAsync(x => x.Id.StartsWith("snaprol")));
    }

    private async Task VerifyProjectionTable<T>(string fileName)
        where T : class, IEntity
    {
        await using var query = Store.QuerySession();
        var documents = await query.Query<T>().OrderBy(x => x.Id).ToListAsync();
        await Verifier.Verify(documents)
            .UseDirectory("Snapshots")
            .UseFileName(fileName)
            .UseStrictJson()
            .DontScrubDateTimes()
            .OrderEnumerableBy<string>(x => x);
    }

}
