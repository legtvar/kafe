using System.Collections.Immutable;
using System.Text.Json;
using Kafe.Data;
using Kafe.Data.Aggregates;
using Kafe.Legacy.Corrections;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Kafe.Tests;

public sealed class BlueprintInfoSerializationTests
{
    [Fact]
    public void BlueprintInfo_JsonRoundTrip_PreservesIdentityAndLocalizedName()
    {
        var expected = new BlueprintInfo(
            Id: LegacyBlueprintsCorrection.FfffimuBlueprint27Id.ToString(),
            CreationMethod: CreationMethod.Unknown,
            CreatedAt: default,
            OrganizationId: null,
            Name: LocalizedString.Create(
                (global::Kafe.Const.InvariantCulture, "Film Festival Registration"),
                (global::Kafe.Const.CzechCulture, "Přihláška na filmový festival")),
            Description: null,
            Properties: ImmutableDictionary<string, BlueprintProperty>.Empty,
            AllowAdditionalProperties: false
        );

        var json = JsonSerializer.Serialize(expected);
        var actual = JsonSerializer.Deserialize<BlueprintInfo>(json);

        Assert.NotNull(actual);
        Assert.Equal(expected.Id, actual.Id);
        Assert.Equal(expected.Name, actual.Name);
        Assert.Equal(expected.Properties, actual.Properties);
        Assert.Equal(expected.AllowAdditionalProperties, actual.AllowAdditionalProperties);
    }
}

[Collection(Const.Collections.Api)]
public sealed class LegacyBlueprintSerializationTests(ApiFixture fixture, ITestOutputHelper testOutput)
    : ApiTestBase(fixture, testOutput)
{
    [Fact]
    public void BlueprintInfo_JsonRoundTrip_PreservesPropertyKeyCasing()
    {
        var expected = BlueprintInfo.Create(null, LocalizedString.CreateInvariant("Test blueprint")) with
        {
            Properties = ImmutableDictionary<string, BlueprintProperty>.Empty
                .Add("Film", new BlueprintProperty())
        };
        var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

        var json = JsonSerializer.Serialize(expected, options);
        using var document = JsonDocument.Parse(json);
        Assert.True(document.RootElement.GetProperty("properties").TryGetProperty("Film", out _));
        Assert.False(document.RootElement.GetProperty("properties").TryGetProperty("film", out _));
        var actual = JsonSerializer.Deserialize<BlueprintInfo>(json, options);
        Assert.NotNull(actual);
        Assert.Contains("Film", actual.Properties.Keys);
    }

    [Fact]
    public void BlueprintCreationDto_JsonRoundTrip_PreservesPropertyKeyCasing()
    {
        var expected = new Kafe.Api.Transfer.BlueprintCreationDto(
            OrganizationId: null,
            Name: LocalizedString.CreateInvariant("Test blueprint"),
            Description: null,
            Properties: ImmutableDictionary<string, BlueprintProperty>.Empty
                .Add("Film", new BlueprintProperty()),
            AllowAdditionalProperties: true);
        var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

        var json = JsonSerializer.Serialize(expected, options);
        using var document = JsonDocument.Parse(json);
        Assert.True(document.RootElement.GetProperty("properties").TryGetProperty("Film", out _));
        Assert.False(document.RootElement.GetProperty("properties").TryGetProperty("film", out _));
        var actual = JsonSerializer.Deserialize<Kafe.Api.Transfer.BlueprintCreationDto>(json, options);
        Assert.NotNull(actual);
        Assert.Contains("Film", actual.Properties.Keys);
    }

    [Fact]
    public void ArtifactInfo_JsonRoundTrip_PreservesPropertyKeyCasing()
    {
        var expected = ArtifactInfo.Create() with
        {
            Properties = ImmutableDictionary<string, KafeObject>.Empty
                .Add("Film", KafeObject.Invalid)
        };
        var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

        var json = JsonSerializer.Serialize(expected, options);
        using var document = JsonDocument.Parse(json);
        Assert.True(document.RootElement.GetProperty("properties").TryGetProperty("Film", out _));
        Assert.False(document.RootElement.GetProperty("properties").TryGetProperty("film", out _));
        var actual = JsonSerializer.Deserialize<ArtifactInfo>(json, options);
        Assert.NotNull(actual);
        Assert.Contains("Film", actual.Properties.Keys);
    }

    [Fact]
    public void FestivalBlueprint_MartenJsonRoundTrip_PreservesEachItemRequirements()
    {
        var registry = Host.Server.Services.GetRequiredService<KafeTypeRegistry>();
        var factory = Host.Server.Services.GetRequiredService<KafeObjectFactory>();
        var expected = LegacyBlueprintsCorrection.GetFffimu27Blueprint(factory);
        var options = new JsonSerializerOptions();
        options.Converters.Add(new HribJsonConverter());
        options.Converters.Add(new LocalizedStringJsonConverter());
        options.Converters.Add(new KafeTypeJsonConverter(registry));
        options.Converters.Add(new KafeObjectJsonConverterFactory(registry));
        options.Converters.Add(new FloatToIntJsonConverter());

        var json = JsonSerializer.Serialize(expected, options);
        var actual = JsonSerializer.Deserialize<BlueprintInfo>(json, options);

        Assert.NotNull(actual);
        Assert.Equal(expected.Properties.Keys, actual.Properties.Keys);
        foreach (var (propertyName, expectedProperty) in expected.Properties)
        {
            var actualProperty = actual.Properties[propertyName];
            Assert.Equal(expectedProperty.Requirements.Length, actualProperty.Requirements.Length);
            for (var i = 0; i < expectedProperty.Requirements.Length; i++)
            {
                var expectedRequirement = expectedProperty.Requirements[i];
                var actualRequirement = actualProperty.Requirements[i];
                Assert.Equal(expectedRequirement.Type, actualRequirement.Type);
                Assert.Equal(expectedRequirement.Value.GetType(), actualRequirement.Value.GetType());
            }
        }
    }
}
