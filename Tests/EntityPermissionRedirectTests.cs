using System;
using System.Linq;
using System.Net;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using JasperFx.Events.Daemon;
using Kafe.Api.Transfer;
using Kafe.Data;
using Kafe.Data.Aggregates;
using Kafe.Data.Diagnostics;
using Kafe.Data.Documents;
using Kafe.Data.Events;
using Kafe.Data.Projections;
using Kafe.Data.Services;
using Kafe.Media;
using Marten;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Kafe.Tests;

[Collection(Const.Collections.Api)]
public sealed class EntityPermissionRedirectTests(ApiFixture fixture, ITestOutputHelper testOutput)
    : ApiTestBase(fixture, testOutput)
{
    [Fact]
    public async Task EntityPermissionRedirect_GeneratedShardLink_MaintainsRedirectAndPermissionInfo()
    {
        var (sourceId, generatedId, link) = await SeedGeneratedShard();
        await AssertRedirectAndPermissionInfo(sourceId, generatedId);

        await RebuildPermissionProjection();
        await AssertRedirectAndPermissionInfo(sourceId, generatedId);

        await using (var session = Store.IdentitySession())
        {
            session.Events.Append(
                generatedId.ToString(),
                new ShardLinkRemoved(generatedId.ToString(), sourceId.ToString(), link)
            );
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await WaitForProjections();
        await using var query = Store.QuerySession();
        var ct = TestContext.Current.CancellationToken;
        Assert.Null(await query.LoadAsync<EntityPermissionRedirectInfo>(generatedId.ToString(), ct));
        Assert.NotNull(await query.LoadAsync<EntityPermissionInfo>(generatedId.ToString(), ct));
        Assert.NotNull(await query.LoadAsync<EntityPermissionInfo>(sourceId.ToString(), ct));
    }

    [Fact]
    public async Task EntityPermissionRedirect_LinkRemoval_RestoresGeneratedPermissionInfo()
    {
        var (sourceId, generatedId, link) = await SeedGeneratedShard();
        var ct = TestContext.Current.CancellationToken;
        await using (var session = Store.IdentitySession())
        {
            session.Events.Append(
                TestSeedData.UserHrib,
                new AccountPermissionSet(TestSeedData.UserHrib, generatedId.ToString(), Permission.Read)
            );
            await session.SaveChangesAsync(ct);
        }

        await WaitForProjections();
        await using var scope = Host.Server.Services.CreateAsyncScope();
        var entityService = scope.ServiceProvider.GetRequiredService<EntityService>();
        Assert.Equal(
            Permission.None,
            await entityService.GetPermission(generatedId, TestSeedData.UserHrib, ct)
        );

        await using (var session = Store.IdentitySession())
        {
            session.Events.Append(
                generatedId.ToString(),
                new ShardLinkRemoved(generatedId.ToString(), sourceId.ToString(), link)
            );
            await session.SaveChangesAsync(ct);
        }

        await WaitForProjections();
        await using var verificationScope = Host.Server.Services.CreateAsyncScope();
        var verificationEntityService = verificationScope.ServiceProvider.GetRequiredService<EntityService>();
        Assert.Equal(
            Permission.Read,
            await verificationEntityService.GetPermission(generatedId, TestSeedData.UserHrib, ct)
        );
        await using var query = Store.QuerySession();
        Assert.Null(await query.LoadAsync<EntityPermissionRedirectInfo>(generatedId.ToString(), ct));
        var generatedPermissionInfo = await query.LoadAsync<EntityPermissionInfo>(generatedId.ToString(), ct);
        Assert.NotNull(generatedPermissionInfo);
        Assert.Equal(Permission.Read, generatedPermissionInfo.GetAccountPermission(TestSeedData.UserHrib));
    }

    [Fact]
    public async Task EntityPermissionRedirect_PermissionReadsAndQueries_UseSourcePermissions()
    {
        var (sourceId, generatedId, _) = await SeedGeneratedShard();
        const Permission permission = Permission.Read | Permission.Write;
        await using (var session = Store.IdentitySession())
        {
            session.Events.Append(
                TestSeedData.UserHrib,
                new AccountPermissionSet(TestSeedData.UserHrib, sourceId.ToString(), permission)
            );
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await WaitForProjections();
        await using var scope = Host.Server.Services.CreateAsyncScope();
        var entityService = scope.ServiceProvider.GetRequiredService<EntityService>();
        var ct = TestContext.Current.CancellationToken;
        var sourcePermission = await entityService.GetPermission(sourceId, TestSeedData.UserHrib, ct);
        var generatedPermission = await entityService.GetPermission(generatedId, TestSeedData.UserHrib, ct);
        Assert.Equal(permission, sourcePermission);
        Assert.Equal(sourcePermission, generatedPermission);

        var permissions = await entityService.GetPermissions(
            [sourceId, generatedId],
            TestSeedData.UserHrib,
            ct
        );
        Assert.Equal([sourcePermission, sourcePermission], permissions);
        var generatedPermissionInfo = (await entityService.LoadPermissionInfo(generatedId, ct)).Unwrap();
        Assert.Equal(sourceId.ToString(), generatedPermissionInfo.Id);

        await using var query = Store.QuerySession();
        var entities = await KafeQueryable.GetEntitiesWithPermission<ShardInfo>(
            query,
            Permission.Write,
            TestSeedData.UserHrib,
            ct
        );
        Assert.Contains(entities, e => e.Item1.Id == sourceId.ToString());
        Assert.Contains(entities, e => e.Item1.Id == generatedId.ToString());

        var filtered = await query.Query<ShardInfo>()
            .WhereAccountHasPermission(query.DocumentStore.Options.Schema, Permission.Write, TestSeedData.UserHrib)
            .ToListAsync(ct);
        Assert.Contains(filtered, s => s.Id == sourceId.ToString());
        Assert.Contains(filtered, s => s.Id == generatedId.ToString());
        await AssertRedirectAndPermissionInfo(sourceId, generatedId);

        await Host.Scenario(c =>
        {
            c.WithClaim(new Claim(ClaimTypes.Email, TestSeedData.UserEmail));
            c.WithClaim(new Claim(ClaimTypes.NameIdentifier, TestSeedData.UserHrib));
            c.Get.Url($"/api/v1/shard/{generatedId}");
            c.StatusCodeShouldBe(HttpStatusCode.OK);
        });
    }

    [Fact]
    public async Task EntityPermissionRedirect_GeneratedOfGenerated_UsesUltimateSource()
    {
        var (sourceId, generatedId, _) = await SeedGeneratedShard();
        var secondGeneratedId = Hrib.Create();
        await using (var scope = Host.Server.Services.CreateAsyncScope())
        {
            var factory = scope.ServiceProvider.GetRequiredService<KafeObjectFactory>();
            await using var session = Store.IdentitySession();
            session.Events.StartStream<ShardInfo>(
                secondGeneratedId.ToString(),
                CreateShard(secondGeneratedId),
                new ShardLinkAdded(
                    secondGeneratedId.ToString(),
                    generatedId.ToString(),
                    factory.Wrap(new VideoConversionShardLink(null))
                )
            );
            await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        await WaitForProjections();
        await using var query = Store.QuerySession();
        var ct = TestContext.Current.CancellationToken;
        var redirect = await query.LoadAsync<EntityPermissionRedirectInfo>(secondGeneratedId.ToString(), ct);
        Assert.NotNull(redirect);
        Assert.Equal(sourceId.ToString(), redirect.TargetId);
        Assert.NotNull(await query.LoadAsync<EntityPermissionInfo>(secondGeneratedId.ToString(), ct));
    }

    [Fact]
    public async Task EntityPermissionRedirect_PermissionWrite_ReturnsClientErrorDiagnostic()
    {
        var (_, generatedId, _) = await SeedGeneratedShard();
        await using var scope = Host.Server.Services.CreateAsyncScope();
        var entityService = scope.ServiceProvider.GetRequiredService<EntityService>();
        var ct = TestContext.Current.CancellationToken;

        var check = await entityService.CheckPermissionWriteAllowed(generatedId, ct);
        Assert.True(check.HasError);
        var diagnostic = Assert.IsType<PermissionRedirectedEntityDiagnostic>(check.Diagnostic.Value.Payload);
        Assert.Equal(generatedId, diagnostic.EntityId);

        var result = await entityService.SetPermissions(
            generatedId,
            Permission.Read,
            TestSeedData.UserHrib,
            ct
        );
        Assert.True(result.HasError);
        Assert.IsType<PermissionRedirectedEntityDiagnostic>(result.Diagnostic.Value.Payload);

        await using var query = Store.QuerySession();
        var accountEvents = await query.Events.QueryAllRawEvents()
            .Where(e => e.StreamKey == TestSeedData.UserHrib)
            .ToListAsync(ct);
        Assert.DoesNotContain(
            accountEvents,
            e => e.Data is AccountPermissionSet { EntityId: var id } && id == generatedId.ToString()
        );
    }

    [Fact]
    public async Task EntityPermissionRedirect_PermissionEditEndpoint_ReturnsClientErrorWithoutCreatingInvite()
    {
        var (_, generatedId, _) = await SeedGeneratedShard();
        const string email = "redirected-permissions@example.com";
        await Host.Scenario(c =>
        {
            c.WithClaim(new Claim(ClaimTypes.Email, TestSeedData.AdminEmail));
            c.WithClaim(new Claim(ClaimTypes.NameIdentifier, TestSeedData.AdminHrib));
            c.Patch.Json(new EntityPermissionsEditDto(
                generatedId,
                GlobalPermissions: null,
                AccountPermissions:
                [
                    new EntityPermissionsAccountEditDto(null, email, [Permission.Read])
                ]
            )).ToUrl("/api/v1/entity/perms");
            c.StatusCodeShouldBe(HttpStatusCode.BadRequest);
        });

        await using var query = Store.QuerySession();
        var inviteCount = await query.Query<InviteInfo>()
            .Where(i => i.EmailAddress == email)
            .CountAsync(TestContext.Current.CancellationToken);
        Assert.Equal(0, inviteCount);
    }

    private async Task<(Hrib SourceId, Hrib GeneratedId, KafeObject Link)> SeedGeneratedShard()
    {
        var sourceId = Hrib.Create();
        var generatedId = Hrib.Create();
        await using var scope = Host.Server.Services.CreateAsyncScope();
        var factory = scope.ServiceProvider.GetRequiredService<KafeObjectFactory>();
        var link = factory.Wrap(new VideoConversionShardLink(null));
        await using var session = Store.IdentitySession();
        session.Events.StartStream<ShardInfo>(sourceId.ToString(), CreateShard(sourceId));
        session.Events.StartStream<ShardInfo>(
            generatedId.ToString(),
            CreateShard(generatedId),
            new ShardLinkAdded(generatedId.ToString(), sourceId.ToString(), link)
        );
        await session.SaveChangesAsync(TestContext.Current.CancellationToken);
        await WaitForProjections();
        return (sourceId, generatedId, link);
    }

    private static ShardCreated CreateShard(Hrib id)
    {
        return new ShardCreated(
            id.ToString(),
            $"{id}.png",
            CreationMethod.Api,
            1,
            "image/png",
            new KafeObject(
                MediaMod.Types.Shard.Image,
                new ImageInfo(".png", "image/png", "png", 100, 100)
            )
        );
    }

    private async Task AssertRedirectAndPermissionInfo(Hrib sourceId, Hrib generatedId)
    {
        await using var query = Store.QuerySession();
        var ct = TestContext.Current.CancellationToken;
        var redirect = await query.LoadAsync<EntityPermissionRedirectInfo>(generatedId.ToString(), ct);
        Assert.NotNull(redirect);
        Assert.Equal(sourceId.ToString(), redirect.TargetId);
        Assert.NotNull(await query.LoadAsync<EntityPermissionInfo>(generatedId.ToString(), ct));
        Assert.NotNull(await query.LoadAsync<EntityPermissionInfo>(sourceId.ToString(), ct));
    }

    private async Task RebuildPermissionProjection()
    {
        Assert.NotNull(ProjectionCoordinator);
        await ProjectionCoordinator.PauseAsync();
        try
        {
            var logger = Host.Server.Services.GetRequiredService<ILogger<EntityPermissionRedirectTests>>();
            using var daemon = await Store.BuildProjectionDaemonAsync(logger: logger);
            await daemon.RebuildProjectionAsync<EntityPermissionEventProjection>(
                TestContext.Current.CancellationToken
            );
        }
        finally
        {
            await ProjectionCoordinator.ResumeAsync();
        }
    }
}
