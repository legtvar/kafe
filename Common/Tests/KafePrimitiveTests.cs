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
        registry.Register(new KafeTypeMetadata(
            new KafeType("test", "shard", "payload"),
            typeof(TestPayload),
            [],
            KafeTypeAccessibility.Public,
            TestPayload.Title,
            null,
            new ShardPayloadTypeMetadata([])));
        registry.Register(new KafeTypeMetadata(
            new KafeType("test", "scalar", "value"),
            typeof(TestScalar),
            [],
            KafeTypeAccessibility.Public,
            TestScalar.Title,
            null,
            new ScalarTypeMetadata([])));
        registry.Freeze();
        return registry;
    }

    private static JsonSerializerOptions CreateJsonOptions()
    {
        var registry = CreateRegistry();
        var options = new JsonSerializerOptions();
        options.Converters.Add(new KafeTypeJsonConverter(registry));
        options.Converters.Add(new KafeObjectJsonConverterFactory(registry));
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
