using System;
using System.Text.Json;
using Xunit;

namespace Kafe.Tests;

public sealed class AuthorReferenceTests
{
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void AuthorReference_IdNameOrBoth_CreatesValidReference(bool hasId, bool hasName)
    {
        var authorId = hasId ? Hrib.Create() : null;
        var name = hasName ? "Author name" : null;

        var reference = new AuthorReference(authorId, name, []);

        Assert.Equal(authorId, reference.AuthorId);
        Assert.Equal(name, reference.Name);
    }

    [Fact]
    public void AuthorReference_MissingIdAndName_ThrowsArgumentException()
    {
        var exception = Assert.Throws<ArgumentException>(() => new AuthorReference(null, null, []));

        Assert.Contains("author ID or a name", exception.Message);
    }

    [Fact]
    public void AuthorReference_JsonWithMissingIdAndName_FailsDeserialization()
    {
        const string json = """{"authorId":null,"name":null,"roles":[]}""";

        Assert.Throws<ArgumentException>(() => JsonSerializer.Deserialize<AuthorReference>(json));
    }
}
