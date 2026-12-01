using System;
using System.Collections.Immutable;
using Kafe.Api;
using Kafe.Core;
using Kafe.Data;
using Kafe.Data.Aggregates;
using Kafe.Media;
using Kafe.Mate;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Xunit;

namespace Kafe.Tests;

public class StaticTypeRegistrationTests
{
    [Fact]
    public void StaticTypes_ModInitialization_RegisterGeneratedIdentities()
    {
        var registry = CreateRegistry(new CoreMod(), new MediaMod(), new MateMod(), new ApiMod());

        Assert.Equal("core:shard/blob", CoreMod.Types.Shard.Blob.ToString());
        Assert.Equal("media:shard/video", MediaMod.Types.Shard.Video.ToString());
        Assert.Equal("mate:shard/blend", MateMod.Types.Shard.Blend.ToString());
        Assert.Equal("api:diagnostic/bad-request", ApiMod.Types.Diagnostic.BadRequest.ToString());

        var videoMetadata = Assert.IsType<ShardPayloadTypeMetadata>(
            registry.RequireMetadata(MediaMod.Types.Shard.Video).Extension);
        Assert.Equal([typeof(MediaShardAnalyzer)], videoMetadata.AnalyzerTypes);

        var authorMetadata = Assert.IsType<ScalarTypeMetadata>(
            registry.RequireMetadata(CoreMod.Types.Scalar.AuthorRef).Extension);
        Assert.Equal([typeof(AuthorReferenceNameOrIdRequirement)], authorMetadata.DefaultRequirementTypes);
    }

    [Fact]
    public void StaticTypes_DuplicateRegistration_Throws()
    {
        var registry = CreateRegistry(new MediaMod());
        var duplicate = new KafeTypeMetadata(
            MediaMod.Types.Shard.Video,
            typeof(MediaInfo),
            ImmutableHashSet<Type>.Empty,
            MediaInfo.Title,
            null,
            null);

        var error = Assert.Throws<ArgumentException>(() => registry.Register(duplicate));
        Assert.Contains("already registered", error.Message);
    }

    [Fact]
    public void StaticTypes_ExplicitInterfaceMonikers_ArePreserved()
    {
        var registry = CreateRegistry(new CoreMod(), new DataMod());
        var projectType = DataMod.Types.Entity.Project;

        Assert.Equal("data:entity/project", projectType.ToString());
        Assert.Same(
            registry.RequireMetadata(projectType),
            registry.RequireMetadata(KafeType.Parse("data:entity/project")));
    }

    private static KafeTypeRegistry CreateRegistry(params IMod[] mods)
    {
        var registry = new KafeTypeRegistry();
        var modRegistry = new ModRegistry(
            registry,
            new ConfigurationBuilder().AddInMemoryCollection().Build(),
            new TestHostEnvironment());
        foreach (var mod in mods)
        {
            modRegistry.Register(mod, new ServiceCollection());
        }
        return registry;
    }

    private sealed class TestHostEnvironment : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = Environments.Development;

        public string ApplicationName { get; set; } = "Kafe.Tests";

        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
