using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;
using Xunit;

namespace Kafe.Common.Tests;

public class KafePrimitiveTests
{
    [Fact]
    public void KafeTypeRegistry_RegisteredType_ParsedAndRuntimeFormsResolveMetadata()
    {
        var registry = CreateRegistry();
        var registeredType = registry.RequireType<TestPayload>();
        var parsedType = KafeType.Parse(registeredType.ToString());

        var expected = registry.RequireMetadata(parsedType);

        Assert.Same(expected, registry.RequireMetadata(registeredType));
        Assert.Same(expected, registry.RequireMetadata(parsedType with { IsArray = true }));
    }

    [Fact]
    public void KafeObjectFactory_InterfaceDeclaredPayload_WrapsConcreteRuntimeType()
    {
        var factory = new KafeObjectFactory(CreateRegistry());
        IShardPayload payload = new TestPayload("payload");

        var result = factory.Wrap(payload);

        Assert.Equal(new KafeType("test", "shard", "payload"), result.Type);
        Assert.Same(payload, result.Value);
    }

    [Fact]
    public void KafeObjectSerialization_ImmutableArrayAndNull_RoundTrip()
    {
        var factory = new KafeObjectFactory(CreateRegistry());
        var expected = ImmutableArray.Create(new TestScalar("one"), new TestScalar("two"));
        var wrapped = factory.Wrap(expected);
        var options = CreateJsonOptions();

        var json = JsonSerializer.Serialize(wrapped, options);
        var deserialized = JsonSerializer.Deserialize<KafeObject>(json, options);
        var nullResult = JsonSerializer.Deserialize<KafeObject?>("null", options);

        Assert.True(wrapped.Type.IsArray);
        Assert.Equal(expected, Assert.IsType<ImmutableArray<TestScalar>>(deserialized.Value));
        Assert.Null(nullResult);
    }

    [Fact]
    public void KafeObjectSerialization_ParsedType_WritesRegisteredDotnetType()
    {
        var value = new KafeObject(
            KafeType.Parse("test:scalar/value"),
            new TestScalar("value"));

        var json = JsonSerializer.Serialize(value, CreateJsonOptions());

        using var document = JsonDocument.Parse(json);
        Assert.Equal(
            typeof(TestScalar).FullName,
            document.RootElement.GetProperty("DotnetType").GetString());
    }

    [Fact]
    public void KafeObjectSerialization_DotnetTypeDisabled_OmitsPersistenceMetadata()
    {
        var value = new KafeObject(
            KafeType.Parse("test:scalar/value"),
            new TestScalar("value"));

        var json = JsonSerializer.Serialize(value, CreateJsonOptions(includeDotnetType: false));

        using var document = JsonDocument.Parse(json);
        Assert.False(document.RootElement.TryGetProperty("DotnetType", out _));
    }

    [Fact]
    public void KafeObjectFactory_TypedArrayMerge_PreservesTypeAndElements()
    {
        var factory = new KafeObjectFactory(CreateRegistry());
        var existing = factory.Wrap(ImmutableArray.Create(new TestScalar("one")));
        var added = factory.Wrap(ImmutableArray.Create(new TestScalar("two")));

        var merged = factory.Set(existing, added, ExistingValueHandling.MergeOrKeep, out var error);

        Assert.Null(error);
        Assert.NotNull(merged);
        Assert.True(merged.Value.Type.IsArray);
        Assert.Equal(
            ImmutableArray.Create(new TestScalar("one"), new TestScalar("two")),
            Assert.IsType<ImmutableArray<TestScalar>>(merged.Value.Value));
    }

    private static KafeTypeRegistry CreateRegistry()
    {
        var registry = new KafeTypeRegistry();
        registry.Register(
            new KafeType("test", "shard", "payload"),
            new ShardPayloadTypeMetadata
            {
                DotnetType = typeof(TestPayload),
                Title = TestPayload.Title
            });
        registry.Register(
            new KafeType("test", "scalar", "value"),
            new ScalarTypeMetadata
            {
                DotnetType = typeof(TestScalar),
                Title = TestScalar.Title
            });
        registry.Freeze();
        return registry;
    }

    private static JsonSerializerOptions CreateJsonOptions(bool includeDotnetType = true)
    {
        var registry = CreateRegistry();
        var options = new JsonSerializerOptions();
        options.Converters.Add(new KafeTypeJsonConverter(registry));
        options.Converters.Add(new KafeObjectJsonConverterFactory(registry, includeDotnetType));
        return options;
    }

    public sealed record TestPayload(string Value) : IShardPayload
    {
        public static string Moniker => "payload";

        public static LocalizedString Title { get; } = LocalizedString.CreateInvariant("Test payload");
    }

    public sealed record TestScalar(string Value) : IScalar
    {
        public static string Moniker => "value";

        public static LocalizedString Title { get; } = LocalizedString.CreateInvariant("Test scalar");
    }
}
