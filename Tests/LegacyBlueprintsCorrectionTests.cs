using System.Threading.Tasks;
using Kafe.Data;
using Kafe.Data.Aggregates;
using Kafe.Data.Events;
using Kafe.Legacy.Corrections;
using Kafe.Requirements;
using Kafe.Legacy.Requirements;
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
        await Store.Advanced.Clean.DeleteAllDocumentsAsync(ct);
        await Store.Advanced.Clean.DeleteAllEventDataAsync(ct);
        await using var db = Store.IdentitySession();
        Assert.Empty(await db.Events.QueryAllRawEvents().ToListAsync(ct));
        Assert.Empty(await db.Query<ProjectInfo>().ToListAsync(ct));
        var correction = CreateCorrection();

        await correction.Apply(db, ct);
        Assert.Empty(db.PendingChanges.AllChangedFor<ProjectInfo>());
        Assert.Empty(db.PendingChanges.AllChangedFor<ProjectGroupInfo>());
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

    [Fact]
    public void LegacyBlueprintsCorrection_FestivalMetadataFields_UseSupportedScalarTypes()
    {
        var blueprint = LegacyBlueprintsCorrection.GetFestivalProjectBlueprint(
            Host.Server.Services.GetRequiredService<KafeObjectFactory>());

        var unlimited = Assert.IsType<TypeRequirement>(Assert.Single(
            blueprint.Properties[LegacyBlueprintsCorrection.IsPublishedForUnlimitedTimeProp].Requirements).Value);
        Assert.Contains(KafeType.Parse("common:scalar/boolean"), unlimited.Include);
        Assert.IsType<TypeRequirement>(Assert.Single(
            blueprint.Properties[LegacyBlueprintsCorrection.AiUsageDeclarationProp].Requirements).Value);
        Assert.IsType<TypeRequirement>(Assert.Single(
            blueprint.Properties[LegacyBlueprintsCorrection.HearAboutUsProp].Requirements).Value);
    }

    [Fact]
    public void GetMateProjectBlueprint_MatchMateSettingsAndTemporaryBlueprint_ReturnsExpectedRequirements()
    {
        var blueprint = LegacyBlueprintsCorrection.GetMateProjectBlueprint(
            Host.Server.Services.GetRequiredService<KafeObjectFactory>());

        var nameRequirements = blueprint.Properties[LegacyBlueprintsCorrection.NameProp].Requirements;
        Assert.Contains(nameRequirements, r => r.Value is LocalizedStringCultureRequirement
        {
            RequiredCulture: Kafe.Const.InvariantCultureCode
        });
        Assert.Contains(nameRequirements, r => r.Value is StringLengthRequirement { Min: 1, Max: 42 });
        Assert.Contains(
            blueprint.Properties[LegacyBlueprintsCorrection.DescriptionProp].Requirements,
            r => r.Value is StringLengthRequirement { Min: 0, Max: 10000 });
        Assert.Contains(
            blueprint.Properties[LegacyBlueprintsCorrection.BlendProp].Requirements,
            r => r.Value is ArrayLengthRequirement { Min: 1 });
        Assert.Contains(
            blueprint.Properties[LegacyBlueprintsCorrection.RenderedImagesProp].Requirements,
            r => r.Value is ArrayLengthRequirement { Min: 1 });
        Assert.Contains(
            blueprint.Properties[LegacyBlueprintsCorrection.RenderedAnimationsProp].Requirements,
            r => r.Value is ArrayLengthRequirement { Min: 0 });
        Assert.Contains(
            blueprint.Properties[LegacyBlueprintsCorrection.TexturesProp].Requirements,
            r => r.Value is ArrayLengthRequirement { Min: 0 });
    }

    [Fact]
    public async Task LegacyBlueprintsCorrection_MateGroup_AssignsMateBlueprint()
    {
        var ct = TestContext.Current.CancellationToken;
        await using (var setup = Store.IdentitySession())
        {
            setup.Events.KafeAppend(
                TestSeedData.Group1Hrib,
                new ProjectGroupMovedToOrganization(TestSeedData.Group1Hrib, "mate-fimuni"));
            await setup.SaveChangesAsync(ct);
        }

        await using var db = Store.IdentitySession();
        await CreateCorrection().Apply(db, ct);
        await db.SaveChangesAsync(ct);

        var group = await db.Events.AggregateStreamAsync<ProjectGroupInfo>(
            TestSeedData.Group1Hrib,
            token: ct);
        Assert.Equal(LegacyBlueprintsCorrection.MateBlueprintId.ToString(), group?.BlueprintId);
    }

    private LegacyBlueprintsCorrection CreateCorrection()
    {
        return new LegacyBlueprintsCorrection(
            NullLogger<LegacyBlueprintsCorrection>.Instance,
            Host.Server.Services.GetRequiredService<KafeObjectFactory>()
        );
    }
}
