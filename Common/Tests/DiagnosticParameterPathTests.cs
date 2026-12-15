using System.Linq.Expressions;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Kafe.Common.Tests;

public class DiagnosticParameterPathTests
{
    [Fact]
    public void DiagnosticParameterPath_MemberAccess_PreservesExpressionAndRootType()
    {
        Expression<Func<TestRoot, object?>> expression = root => root.Child.Name;

        var path = new DiagnosticParameterPath(expression);

        Assert.Same(expression, path.Expression);
        Assert.Equal(typeof(TestRoot), path.RootType);
    }

    [Fact]
    public void DiagnosticParameterPath_ConstantArrayIndex_AcceptsPath()
    {
        Expression<Func<TestRoot, object?>> expression = root => root.Items[0].Name;

        var path = new DiagnosticParameterPath(expression);

        Assert.Same(expression, path.Expression);
    }

    [Fact]
    public void DiagnosticParameterPath_ConstantStringIndex_AcceptsPath()
    {
        Expression<Func<TestRoot, object?>> expression = root => root.NamedItems["first"].Name;

        var path = new DiagnosticParameterPath(expression);

        Assert.Same(expression, path.Expression);
    }

    [Fact]
    public void DiagnosticParameterPath_MemberAccessWithoutNamingPolicy_UsesDeclaredNames()
    {
        Expression<Func<TestRoot, object?>> expression = root => root.Child.Name;
        var path = new DiagnosticParameterPath(expression);

        Assert.Equal("/Child/Name", path.ToJsonPointer());
    }

    [Fact]
    public void DiagnosticParameterPath_MemberAccessWithCamelCase_UsesJsonNames()
    {
        Expression<Func<TestRoot, object?>> expression = root => root.Child.Name;
        var path = new DiagnosticParameterPath(expression);
        var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

        Assert.Equal("/child/name", path.ToJsonPointer(options));
    }

    [Fact]
    public void DiagnosticParameterPath_ArrayIndex_AppendsIndexSegment()
    {
        Expression<Func<TestRoot, object?>> expression = root => root.Items[0].Name;
        var path = new DiagnosticParameterPath(expression);
        var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

        Assert.Equal("/items/0/name", path.ToJsonPointer(options));
    }

    [Fact]
    public void DiagnosticParameterPath_StringIndex_AppendsEscapedKeySegment()
    {
        Expression<Func<TestRoot, object?>> expression = root => root.NamedItems["first~/item"].Name;
        var path = new DiagnosticParameterPath(expression);
        var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

        Assert.Equal("/namedItems/first~0~1item/name", path.ToJsonPointer(options));
    }

    [Fact]
    public void DiagnosticParameterPath_JsonPropertyName_OverridesMemberName()
    {
        Expression<Func<TestAttributedRoot, object?>> expression = root => root.Child.Name;
        var path = new DiagnosticParameterPath(expression);

        Assert.Equal("/renamed~0~1child/Name", path.ToJsonPointer());
    }

    [Fact]
    public void DiagnosticParameterPath_RootParameter_ReturnsEmptyPointer()
    {
        Expression<Func<TestRoot, object?>> expression = root => root;
        var path = new DiagnosticParameterPath(expression);

        Assert.Equal(string.Empty, path.ToJsonPointer());
    }

    [Fact]
    public void DiagnosticParameterPath_MultipleParameters_ThrowsArgumentException()
    {
        Expression<Func<TestRoot, int, object?>> expression = (root, _) => root.Child.Name;

        Assert.Throws<ArgumentException>(() => new DiagnosticParameterPath(expression));
    }

    [Fact]
    public void DiagnosticParameterPath_MethodCall_ThrowsArgumentException()
    {
        Expression<Func<TestRoot, object?>> expression = root => root.ToString();

        Assert.Throws<ArgumentException>(() => new DiagnosticParameterPath(expression));
    }

    [Fact]
    public void DiagnosticParameterPath_CapturedIndex_ThrowsArgumentException()
    {
        var index = 0;
        Expression<Func<TestRoot, object?>> expression = root => root.Items[index].Name;

        Assert.Throws<ArgumentException>(() => new DiagnosticParameterPath(expression));
    }

    private sealed record TestRoot(
        TestChild Child,
        TestChild[] Items,
        IReadOnlyDictionary<string, TestChild> NamedItems
    );

    private sealed record TestAttributedRoot(
        [property: JsonPropertyName("renamed~/child")] TestChild Child
    );

    private sealed record TestChild(string Name);
}
