using System;
using System.Collections.Immutable;
using Kafe.Api;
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
        var registry = CreateRegistry(new CommonMod(), new MediaMod(), new MateMod(), new ApiMod());

        Assert.Equal("common:shard/blob", CommonMod.Types.Shard.Blob.ToString());
        Assert.Equal("media:shard/media", MediaMod.Types.Shard.Media.ToString());
        Assert.Equal("mate:shard/blend", MateMod.Types.Shard.Blend.ToString());
        Assert.Equal("api:diagnostic/bad-request", ApiMod.Types.Diagnostic.BadRequest.ToString());

        var videoMetadata = Assert.IsType<ShardPayloadTypeMetadata>(
            registry.RequireMetadata(MediaMod.Types.Shard.Media).Extension);
        Assert.Equal([typeof(MediaShardAnalyzer)], videoMetadata.AnalyzerTypes);

        var authorMetadata = Assert.IsType<ScalarTypeMetadata>(
            registry.RequireMetadata(CommonMod.Types.Scalar.AuthorRef).Extension);
        Assert.Equal([typeof(AuthorReferenceNameOrIdRequirement)], authorMetadata.DefaultRequirementTypes);
        Assert.IsType<LocalizedStringJsonConverter>(
            registry.RequireMetadata(CommonMod.Types.Scalar.LocalizedString).Converter);
    }

    [Fact]
    public void StaticTypes_InterfaceMetadataHosts_RegisterExternalScalarTypes()
    {
        var registry = CreateRegistry(new CommonMod());

        Assert.Equal("common:scalar/date-time", CommonMod.Types.Scalar.DateTime.ToString());
        Assert.Equal(typeof(DateTimeOffset), CommonMod.Types.Scalar.DateTime.DotnetType);
        Assert.Equal(CommonMod.Types.Scalar.DateTime, registry.RequireType<DateTimeOffset>());
        Assert.Equal(CommonMod.Types.Scalar.String, registry.RequireType<string>());
        Assert.Equal(CommonMod.Types.Scalar.Number, registry.RequireType<decimal>());
        Assert.Equal(CommonMod.Types.Scalar.Boolean, registry.RequireType<bool>());
        Assert.Equal(
            "Date-time",
            registry.RequireMetadata(CommonMod.Types.Scalar.DateTime).Title?.Invariant);
    }

    [Fact]
    public void InternalErrorDiagnostics_ExceptionFactory_UsesStructuredPayload()
    {
        var registry = CreateRegistry(new CommonMod());
        var diagnostic = Diagnostic.FromException(new InvalidOperationException("test"));

        var payload = Assert.IsType<InternalErrorDiagnostic>(diagnostic.Payload);
        Assert.Equal(typeof(InvalidOperationException), payload.ExceptionType);
        Assert.Equal("test", payload.ExceptionMessage);
        Assert.Equal(
            "common:diagnostic/internal-error",
            diagnostic.ToDiagnosticMessage(registry).Type.ToString()
        );
    }

    [Fact]
    public void DiagnosticRegistration_PresentationOptions_OverrideRegisteredDescriptor()
    {
        var registry = new KafeTypeRegistry();
        var context = new ModContext(
            "test",
            registry,
            new ConfigurationBuilder().AddInMemoryCollection().Build(),
            new TestHostEnvironment(),
            new ServiceCollection());

        context.AddDiagnosticPayload<GenericErrorDiagnostic>(new DiagnosticPayloadRegistrationOptions
        {
            Moniker = "custom-generic",
            Title = LocalizedString.CreateInvariant("Custom title"),
            Description = LocalizedString.CreateInvariant("Custom description"),
            MessageFormat = LocalizedString.CreateInvariant("Custom message")
        });

        var kafeType = registry.RequireType<GenericErrorDiagnostic>();
        var descriptor = registry.RequireDiagnosticDescriptor(kafeType);
        Assert.Equal("test:diagnostic/custom-generic", kafeType.ToString());
        Assert.Equal("custom-generic", descriptor.Moniker);
        Assert.Equal("Custom title", descriptor.Title.Invariant);
        Assert.Equal("Custom description", descriptor.Description?.Invariant);
        Assert.Equal("Custom message", descriptor.MessageFormat.Invariant);
        Assert.Equal(typeof(GenericErrorDiagnostic), descriptor.PayloadType);
        Assert.Equal(GenericErrorDiagnostic.Severity, descriptor.Severity);
    }

    [Fact]
    public void StaticTypes_DuplicateRegistration_Throws()
    {
        var registry = CreateRegistry(new MediaMod());
        var duplicate = new KafeTypeMetadata(
            MediaMod.Types.Shard.Media,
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
        var registry = CreateRegistry(new CommonMod(), new DataMod());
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
