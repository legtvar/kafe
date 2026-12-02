using System.Collections.Immutable;
using System.Text.Json;
using Kafe.Data.Aggregates;
using Kafe.Legacy.Corrections;
using Xunit;

namespace Kafe.Tests;

public sealed class BlueprintInfoSerializationTests
{
    [Fact]
    public void BlueprintInfo_JsonRoundTrip_PreservesIdentityAndLocalizedName()
    {
        var expected = new BlueprintInfo(
            Id: LegacyBlueprintsCorrection.FestivalRegistrationBlueprintId.ToString(),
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
