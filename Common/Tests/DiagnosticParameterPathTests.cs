using System.Linq.Expressions;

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

    private sealed record TestChild(string Name);
}
