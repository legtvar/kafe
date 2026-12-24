using System.Collections.Immutable;
using System.Linq;
using System.Net;
using System.Security.Claims;
using System.Threading.Tasks;
using Alba;
using Kafe.Api.Transfer;
using Kafe.Data;
using Kafe.Data.Aggregates;
using Kafe.Data.Services;
using Marten;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Kafe.Tests;

[Collection(Const.Collections.Api)]
public sealed class BlueprintEndpointTests(ApiFixture fixture, ITestOutputHelper testOutput)
    : ApiTestBase(fixture, testOutput)
{
    [Theory]
    [InlineData(TestSeedData.Org1Hrib, TestSeedData.Org1Hrib, true)]
    [InlineData(null, Hrib.SystemValue, true)]
    [InlineData(TestSeedData.Org1Hrib, Hrib.SystemValue, true)]
    [InlineData(TestSeedData.Org1Hrib, null, false)]
    [InlineData(null, null, false)]
    public async Task BlueprintCreation_ParentWritePermission_ControlsAccess(
        string? organizationId,
        string? permissionTarget,
        bool shouldSucceed
    )
    {
        if (permissionTarget is not null)
        {
            await GrantPermissions([(permissionTarget, Permission.Write)]);
        }

        var response = await Host.Scenario(c =>
        {
            AsUser(c);
            c.Post.Json(CreationDto(organizationId)).ToUrl("/api/v1/blueprint");
            c.StatusCodeShouldBe(shouldSucceed ? HttpStatusCode.OK : HttpStatusCode.Unauthorized);
        });

        if (!shouldSucceed)
        {
            await using var session = Store.QuerySession();
            Assert.Equal(
                0,
                await session.Query<BlueprintInfo>().CountAsync(TestContext.Current.CancellationToken)
            );
            return;
        }

        var id = await response.ReadAsJsonAsync<string>();
        await using var scope = Host.Server.Services.CreateAsyncScope();
        var blueprints = scope.ServiceProvider.GetRequiredService<BlueprintService>();
        var blueprint = (await blueprints.Load(id, TestContext.Current.CancellationToken)).Unwrap();
        Assert.Equal(organizationId, blueprint.OrganizationId);
        Assert.Equal("Test blueprint", blueprint.Name[Kafe.Const.InvariantCultureCode]);
    }

    [Theory]
    [InlineData(TestSeedData.Org1Hrib, TestSeedData.Org1Hrib, true)]
    [InlineData(null, Hrib.SystemValue, true)]
    [InlineData(TestSeedData.Org1Hrib, null, false)]
    public async Task BlueprintEdit_ParentWritePermission_ControlsAccess(
        string? organizationId,
        string? parentPermissionTarget,
        bool shouldSucceed
    )
    {
        var blueprint = await SeedBlueprint(organizationId, "Original blueprint");
        var permissions = new System.Collections.Generic.List<(string, Permission)>
        {
            (blueprint.Id, Permission.Read | Permission.Write)
        };
        if (parentPermissionTarget is not null)
        {
            permissions.Add((parentPermissionTarget, Permission.Write));
        }
        await GrantPermissions(permissions);

        var properties = ImmutableDictionary<string, BlueprintProperty>.Empty.Add("test", new());
        var response = await Host.Scenario(c =>
        {
            AsUser(c);
            c.Patch.Json(new BlueprintEditDto(
                Id: blueprint.Id,
                Name: LocalizedString.CreateInvariant("Edited blueprint"),
                Description: LocalizedString.CreateInvariant("Edited description"),
                Properties: properties,
                AllowAdditionalProperties: true
            )).ToUrl("/api/v1/blueprint");
            c.StatusCodeShouldBe(shouldSucceed ? HttpStatusCode.OK : HttpStatusCode.Unauthorized);
        });

        await using var scope = Host.Server.Services.CreateAsyncScope();
        var blueprints = scope.ServiceProvider.GetRequiredService<BlueprintService>();
        var stored = (await blueprints.Load(blueprint.Id, TestContext.Current.CancellationToken)).Unwrap();
        if (shouldSucceed)
        {
            Assert.Equal(blueprint.Id, await response.ReadAsJsonAsync<string>());
            Assert.Equal("Edited blueprint", stored.Name[Kafe.Const.InvariantCultureCode]);
            Assert.Equal("Edited description", stored.Description?[Kafe.Const.InvariantCultureCode]);
            Assert.Equal(properties, stored.Properties);
            Assert.True(stored.AllowAdditionalProperties);
        }
        else
        {
            Assert.Equal("Original blueprint", stored.Name[Kafe.Const.InvariantCultureCode]);
            Assert.Null(stored.Description);
            Assert.Empty(stored.Properties);
            Assert.False(stored.AllowAdditionalProperties);
        }
    }

    [Fact]
    public async Task BlueprintReadAccess_OnlyOneBlueprintReadable_ReturnsOnlyReadableBlueprint()
    {
        var readable = await SeedBlueprint(TestSeedData.Org1Hrib, "Readable blueprint");
        var unreadable = await SeedBlueprint(TestSeedData.Org2Hrib, "Unreadable blueprint");
        await GrantPermissions(
        [
            (readable.Id, Permission.Read),
            (TestSeedData.Org1Hrib, Permission.Write),
            (TestSeedData.Org2Hrib, Permission.Write)
        ]);

        var detail = await Host.Scenario(c =>
        {
            AsUser(c);
            c.Get.Url($"/api/v1/blueprint/{readable.Id}");
            c.StatusCodeShouldBe(HttpStatusCode.OK);
        });
        var detailDto = await detail.ReadAsJsonAsync<BlueprintDetailDto>();
        Assert.Equal(readable.Id, detailDto.Id);

        await Host.Scenario(c =>
        {
            AsUser(c);
            c.Get.Url($"/api/v1/blueprint/{unreadable.Id}");
            c.StatusCodeShouldBe(HttpStatusCode.Unauthorized);
        });

        var list = await Host.Scenario(c =>
        {
            AsUser(c);
            c.Get.Url("/api/v1/blueprints");
            c.StatusCodeShouldBe(HttpStatusCode.OK);
        });
        var listDto = await list.ReadAsJsonAsync<ImmutableArray<BlueprintListDto>>();
        var item = Assert.Single(listDto);
        Assert.Equal(readable.Id, item.Id);
        Assert.Equal(readable.Name, item.Name);
    }

    [Theory]
    [InlineData(true, HttpStatusCode.OK)]
    [InlineData(false, HttpStatusCode.Unauthorized)]
    public async Task ProjectGroupBlueprintAssignment_NewBlueprintReadPermission_ControlsAccess(
        bool hasReadPermission,
        HttpStatusCode expectedStatus)
    {
        var current = await SeedBlueprint(TestSeedData.Org1Hrib, "Current blueprint");
        var requested = await SeedBlueprint(TestSeedData.Org2Hrib, "Requested blueprint");
        await SetGroupBlueprint(current.Id);
        var permissions = new System.Collections.Generic.List<(string, Permission)>
        {
            (TestSeedData.Group1Hrib, Permission.Write)
        };
        if (hasReadPermission)
        {
            permissions.Add((requested.Id, Permission.Read));
        }
        await GrantPermissions(permissions);

        await Host.Scenario(c =>
        {
            AsUser(c);
            c.Patch.Json(new ProjectGroupEditDto(
                Id: TestSeedData.Group1Hrib,
                OrganizationId: null,
                Name: null,
                Description: null,
                Deadline: null,
                IsOpen: null,
                ValidationSettings: null,
                BlueprintId: requested.Id)).ToUrl("/api/v1/project-group");
            c.StatusCodeShouldBe(expectedStatus);
        });

        await using var scope = Host.Server.Services.CreateAsyncScope();
        var projectGroups = scope.ServiceProvider.GetRequiredService<ProjectGroupService>();
        var group = (await projectGroups.Load(
            TestSeedData.Group1Hrib,
            TestContext.Current.CancellationToken)).Unwrap();
        Assert.Equal(hasReadPermission ? requested.Id : current.Id, group.BlueprintId);
    }

    [Fact]
    public async Task ProjectGroupBlueprintAssignment_UnchangedBlueprint_DoesNotRequireReadPermission()
    {
        var current = await SeedBlueprint(TestSeedData.Org1Hrib, "Current blueprint");
        await SetGroupBlueprint(current.Id);
        await GrantPermissions([(TestSeedData.Group1Hrib, Permission.Write)]);

        await Host.Scenario(c =>
        {
            AsUser(c);
            c.Patch.Json(new ProjectGroupEditDto(
                Id: TestSeedData.Group1Hrib,
                OrganizationId: null,
                Name: null,
                Description: null,
                Deadline: null,
                IsOpen: null,
                ValidationSettings: null,
                BlueprintId: current.Id)).ToUrl("/api/v1/project-group");
            c.StatusCodeShouldBe(HttpStatusCode.OK);
        });
    }

    private async Task SetGroupBlueprint(string blueprintId)
    {
        await using var scope = Host.Server.Services.CreateAsyncScope();
        var projectGroups = scope.ServiceProvider.GetRequiredService<ProjectGroupService>();
        var group = (await projectGroups.Load(
            TestSeedData.Group1Hrib,
            TestContext.Current.CancellationToken)).Unwrap();
        (await projectGroups.Edit(
            group with { BlueprintId = blueprintId },
            TestContext.Current.CancellationToken)).Unwrap();
        await WaitForProjections();
    }

    private static BlueprintCreationDto CreationDto(string? organizationId)
    {
        return new BlueprintCreationDto(
            OrganizationId: organizationId,
            Name: LocalizedString.CreateInvariant("Test blueprint"),
            Description: null,
            Properties: ImmutableDictionary<string, BlueprintProperty>.Empty,
            AllowAdditionalProperties: false
        );
    }

    private async Task<BlueprintInfo> SeedBlueprint(string? organizationId, string name)
    {
        await using var scope = Host.Server.Services.CreateAsyncScope();
        var blueprints = scope.ServiceProvider.GetRequiredService<BlueprintService>();
        var blueprint = (await blueprints.Upsert(
            BlueprintInfo.Create(organizationId, LocalizedString.CreateInvariant(name)),
            TestContext.Current.CancellationToken
        )).Unwrap();
        await WaitForProjections();
        return blueprint;
    }

    private async Task GrantPermissions(System.Collections.Generic.IEnumerable<(string, Permission)> permissions)
    {
        await using var scope = Host.Server.Services.CreateAsyncScope();
        var accounts = scope.ServiceProvider.GetRequiredService<AccountService>();
        (await accounts.AddPermissions(
            TestSeedData.UserHrib,
            permissions.Select(p => ((Hrib)p.Item1, p.Item2)),
            TestContext.Current.CancellationToken
        )).Unwrap();
        await WaitForProjections();
    }

    private static void AsUser(Scenario scenario)
    {
        scenario.WithClaim(new Claim(ClaimTypes.Email, TestSeedData.UserEmail));
        scenario.WithClaim(new Claim(ClaimTypes.NameIdentifier, TestSeedData.UserHrib));
    }
}
