using System;
using System.Threading.Tasks;
using Kafe.Data;
using Kafe.Data.Aggregates;
using Kafe.Data.Services;
using Kafe.Diagnostics;
using Kafe.Media;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Kafe.Tests;

[Collection(Const.Collections.Api)]
public class ShardServiceUpsertTests(ApiFixture fixture, ITestOutputHelper testOutput)
    : ApiTestBase(fixture, testOutput)
{
    [Fact]
    public async Task ShardServiceUpsert_NewShardWithValidLink_CreatesShardAndLink()
    {
        await using var scope = Host.Server.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<ShardService>();
        var factory = scope.ServiceProvider.GetRequiredService<KafeObjectFactory>();
        var ct = TestContext.Current.CancellationToken;
        var destination = CreateShard(factory);
        (await service.Upsert(destination, ct: ct)).Unwrap();
        var source = CreateShard(factory) with
        {
            Links = [CreateLink(destination.Id, factory)]
        };

        var result = await service.Upsert(source, ct: ct);

        var saved = Assert.IsType<ShardInfo>(result.Value);
        var link = Assert.Single(saved.Links);
        Assert.Equal(destination.Id, link.DestinationId);
    }

    [Fact]
    public async Task ShardServiceUpsert_NewShardWithInvalidLink_DoesNotCreateShard()
    {
        await using var scope = Host.Server.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<ShardService>();
        var factory = scope.ServiceProvider.GetRequiredService<KafeObjectFactory>();
        var source = CreateShard(factory) with
        {
            Links = [CreateLink(Hrib.Create(), factory)]
        };

        var result = await service.Upsert(source, ct: TestContext.Current.CancellationToken);

        Assert.True(result.HasError);
        Assert.False(result.HasValue);
        Assert.IsType<EntityNotCreatedDiagnostic>(result.Diagnostic.Value.Payload);
        Assert.IsType<EntityNotFoundDiagnostic>(Assert.Single(result.Diagnostic.Value.Children).Payload);
        var loaded = await service.Load(source.Id, TestContext.Current.CancellationToken);
        Assert.True(loaded.HasError);
        Assert.IsType<EntityNotFoundDiagnostic>(loaded.Diagnostic.Value.Payload);
    }

    [Fact]
    public async Task ShardServiceLoadMany_MultipleMissingIds_ReturnsAllIdsInOneDiagnostic()
    {
        await using var scope = Host.Server.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<ShardService>();
        var factory = scope.ServiceProvider.GetRequiredService<KafeObjectFactory>();
        var ct = TestContext.Current.CancellationToken;
        var existing = CreateShard(factory);
        (await service.Upsert(existing, ct: ct)).Unwrap();
        var missingIds = new[] { Hrib.Create(), Hrib.Create() };

        var result = await service.LoadMany([existing.Id, ..missingIds], ct);

        Assert.True(result.HasError);
        Assert.True(result.HasValue);
        Assert.Single(result.Value!);
        var diagnostic = Assert.IsType<EntityNotFoundDiagnostic>(result.Diagnostic.Value.Payload);
        Assert.Equal(missingIds, diagnostic.Ids);
    }

    [Fact]
    public async Task ShardServiceUpsert_UpdateWithInvalidLink_PreservesOriginalShard()
    {
        await using var scope = Host.Server.Services.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<ShardService>();
        var factory = scope.ServiceProvider.GetRequiredService<KafeObjectFactory>();
        var ct = TestContext.Current.CancellationToken;
        var original = CreateShard(factory);
        (await service.Upsert(original, ct: ct)).Unwrap();
        var modified = original with
        {
            FileName = "changed.png",
            Links = [CreateLink(Hrib.Create(), factory)]
        };

        var result = await service.Upsert(modified, ct: ct);

        Assert.True(result.HasError);
        Assert.False(result.HasValue);
        Assert.IsType<EntityNotCreatedDiagnostic>(result.Diagnostic.Value.Payload);
        Assert.IsType<EntityNotFoundDiagnostic>(Assert.Single(result.Diagnostic.Value.Children).Payload);
        var saved = (await service.Load(original.Id, ct)).Unwrap();
        Assert.Equal(original.FileName, saved.FileName);
        Assert.Empty(saved.Links);
    }

    private static ShardInfo CreateShard(KafeObjectFactory factory)
    {
        return new ShardInfo(
            Hrib.Create().ToString(),
            "original.png",
            CreationMethod.Api,
            DateTimeOffset.UtcNow,
            "image/png",
            1,
            factory.Wrap(new ImageInfo(".png", "image/png", "png", 100, 100)),
            []);
    }

    private static ShardLink CreateLink(Hrib destinationId, KafeObjectFactory factory)
    {
        return new ShardLink(destinationId.ToString(), factory.Wrap(new VariantShardLink { Preset = "sd" }));
    }
}
