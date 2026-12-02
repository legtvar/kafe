using System.Threading.Tasks;
using Kafe.Data;
using Kafe.Data.Aggregates;
using Kafe.Data.Events;
using Kafe.Legacy.Corrections;
using Marten;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Kafe.Tests;

[Collection(Const.Collections.Api)]
public class LegacyBlueprintsCorrectionTests(ApiFixture fixture, ITestOutputHelper testOutput)
    : ApiTestBase(fixture, testOutput)
{
    [Fact]
    public async Task LegacyBlueprintsCorrection_NoProjects_DoesNotInsertBlueprints()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = Store.IdentitySession();
        db.DeleteWhere<ProjectInfo>(_ => true);
        db.DeleteWhere<BlueprintInfo>(_ => true);
        await db.SaveChangesAsync(ct);
        var correction = CreateCorrection();

        await correction.Apply(db, ct);
        await db.SaveChangesAsync(ct);

        Assert.Empty(await db.Query<ProjectInfo>().ToListAsync(ct));
        Assert.Empty(await db.Query<BlueprintInfo>().ToListAsync(ct));
    }

    [Fact]
    public async Task LegacyBlueprintsCorrection_ExistingProjects_UpsertsBlueprintsAndAssignsEligibleGroups()
    {
        var ct = TestContext.Current.CancellationToken;
        const string projectId = "legacyproj1";
        await using (var setup = Store.IdentitySession())
        {
            setup.Events.StartStream<ProjectInfo>(
                projectId,
                new ProjectCreated(
                    ProjectId: projectId,
                    OwnerId: null,
                    CreationMethod.Manual,
                    ProjectGroupId: TestSeedData.Group1Hrib,
                    ArtifactId: null
                )
            );
            await setup.SaveChangesAsync(ct);
        }

        await using var db = Store.IdentitySession();
        var correction = CreateCorrection();
        await correction.Apply(db, ct);
        await db.SaveChangesAsync(ct);

        var blueprints = await db.Query<BlueprintInfo>().ToListAsync(ct);
        Assert.Contains(blueprints, b => b.Id == LegacyBlueprintsCorrection.WmaBlueprintId.ToString());
        var festival = Assert.Single(blueprints, b => b.Id == LegacyBlueprintsCorrection.FestivalRegistrationBlueprintId.ToString());
        var group = await db.Events.AggregateStreamAsync<ProjectGroupInfo>(TestSeedData.Group1Hrib, token: ct);
        Assert.Equal(festival.Id, group?.BlueprintId);
    }

    private LegacyBlueprintsCorrection CreateCorrection()
    {
        return new LegacyBlueprintsCorrection(
            NullLogger<LegacyBlueprintsCorrection>.Instance,
            Host.Server.Services.GetRequiredService<KafeObjectFactory>()
        );
    }
}
