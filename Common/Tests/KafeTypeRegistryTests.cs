using System;
using System.Collections.Immutable;
using Xunit;

namespace Kafe.Common.Tests;

public class KafeTypeRegistryTests
{
    [Fact]
    public void KafeTypeRegistry_ArrayTypeRegistration_ThrowsWithoutRegisteringType()
    {
        var registry = new KafeTypeRegistry();
        var arrayType = new KafeType("test", "scalar", "value", IsArray: true);

        Assert.Throws<ArgumentException>(() => registry.Register(
            arrayType,
            new ScalarTypeMetadata { DotnetType = typeof(string) }));

        Assert.False(registry.TryGetMetadata(arrayType, out _));
        Assert.False(registry.TryGetType(typeof(string), out _));
    }

    [Fact]
    public void KafeTypeRegistry_DuplicateDotnetTypeRegistration_DoesNotRegisterKafeType()
    {
        var registry = new KafeTypeRegistry();
        var existingType = new KafeType("test", "scalar", "existing");
        var duplicateType = new KafeType("test", "scalar", "duplicate");
        registry.Register(existingType, new ScalarTypeMetadata { DotnetType = typeof(string) });

        Assert.Throws<ArgumentException>(() => registry.Register(
            duplicateType,
            new ScalarTypeMetadata { DotnetType = typeof(string) }));

        Assert.False(registry.TryGetMetadata(duplicateType, out _));
        Assert.Equal(existingType, registry.RequireType<string>());
    }

    [Fact]
    public void KafeTypeRegistry_ConflictingAliasRegistration_DoesNotRegisterKafeTypeOrAliases()
    {
        var registry = new KafeTypeRegistry();
        var existingType = new KafeType("test", "scalar", "existing");
        var conflictingType = new KafeType("test", "scalar", "conflicting");
        registry.Register(
            existingType,
            new ScalarTypeMetadata
            {
                DotnetType = typeof(string),
                DotnetTypeAliases = ImmutableHashSet.Create(typeof(int))
            });

        Assert.Throws<ArgumentException>(() => registry.Register(
            conflictingType,
            new ScalarTypeMetadata
            {
                DotnetType = typeof(double),
                DotnetTypeAliases = ImmutableHashSet.Create(typeof(Guid), typeof(int))
            }));

        Assert.False(registry.TryGetMetadata(conflictingType, out _));
        Assert.False(registry.TryGetType(typeof(double), out _));
        Assert.False(registry.TryGetType(typeof(Guid), out _));
        Assert.Equal(existingType, registry.RequireType<int>());
    }

    [Fact]
    public void KafeTypeRegistry_ReadOnlyWrappers_ReflectLaterRegistrations()
    {
        var registry = new KafeTypeRegistry();
        var types = registry.Types;
        var dotnetTypeMap = registry.DotnetTypeMap;
        var kafeType = new KafeType("test", "scalar", "value");
        var metadata = new ScalarTypeMetadata { DotnetType = typeof(string) };

        registry.Register(kafeType, metadata);

        Assert.Same(metadata, types[kafeType]);
        Assert.Equal(kafeType, dotnetTypeMap[typeof(string)]);
    }

    [Fact]
    public void KafeTypeRegistry_WrongMetadataTypeRequest_ThrowsArgumentException()
    {
        var registry = new KafeTypeRegistry();
        var kafeType = new KafeType("test", "scalar", "value");
        registry.Register(kafeType, new ScalarTypeMetadata { DotnetType = typeof(string) });

        Assert.Throws<ArgumentException>(
            () => registry.RequireMetadata<ShardPayloadTypeMetadata>(kafeType));
    }

    [Fact]
    public void KafeTypeRegistry_RegisteredTitle_FormatsHumanReadableType()
    {
        var registry = new KafeTypeRegistry();
        var kafeType = new KafeType("test", "scalar", "value");
        registry.Register(
            kafeType,
            new ScalarTypeMetadata
            {
                DotnetType = typeof(string),
                Title = LocalizedString.CreateInvariant("Test value")
            });

        Assert.Equal("Test value", registry.GetTypeTitle(kafeType));
        Assert.Equal(
            "Test value",
            registry.GetTypeTitle(kafeType with { IsArray = true }));
    }
}
