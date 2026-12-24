using Xunit;

namespace Kafe.Tests;

public class KafeTypeTests
{
    [Theory]
    [InlineData("common:scalar/string", "common", "scalar", "string", false)]
    [InlineData("media:shard/video", "media", "shard", "video", false)]
    [InlineData("common:scalar/number[]", "common", "scalar", "number", true)]
    [InlineData("media:localized-shard/image[]", "media", "localized-shard", "image", true)]
    public void Parse_WithValidType_ShouldSucceed(
        string s,
        string mod,
        string primary,
        string? secondary,
        bool isArray
    )
    {
        Assert.True(KafeType.TryParse(s, out var kafeType));
        Assert.Equal(mod, kafeType.Mod);
        Assert.Equal(primary, kafeType.Category);
        Assert.Equal(secondary, kafeType.Moniker);
        Assert.Equal(isArray, kafeType.IsArray);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("common")]
    [InlineData("common:string")]
    [InlineData("common:number[]")]
    [InlineData("shard/video")]
    [InlineData("common:shard[]/video")]
    [InlineData("common:shard/*")]
    [InlineData("$:shard/video")]
    public void Parse_WithInvalidType_ShouldFail(
        string? s
    )
    {
        Assert.False(KafeType.TryParse(s, out _));
    }
}
