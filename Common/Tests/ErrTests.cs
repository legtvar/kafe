using System.Linq.Expressions;

namespace Kafe.Common.Tests;

public class ErrTests
{
    [Fact]
    public void ErrOfInt_Default_ReturnsDefaultWithoutDiagnostic()
    {
        Err<int> err = default;
        Assert.True(err.HasValue);
        Assert.False(err.HasError);
        Assert.Equal(0, err.Value);
        Assert.Null(err.Diagnostic);
    }

    [Fact]
    public void ErrOfObject_Default_ReturnsUninitializedError()
    {
        Err<object> err = default;
        Assert.False(err.HasValue);
        Assert.True(err.HasError);
        var diagnostic = Assert.IsType<Diagnostic>(err.Diagnostic);
        Assert.True(diagnostic.IsValid);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.IsType<UninitializedErrDiagnostic>(diagnostic.Payload);
        var exception = Assert.Throws<KafeErrorException>(() => err.Unwrap());
        Assert.IsType<UninitializedErrDiagnostic>(exception.Diagnostic.Payload);
    }

    [Fact]
    public void ErrOfInvalidHrib_Default_ReturnsUninitializedError()
    {
        Err<Hrib> err = default;
        Assert.False(err.HasValue);
        Assert.True(err.HasError);
        var diagnostic = Assert.IsType<Diagnostic>(err.Diagnostic);
        Assert.True(diagnostic.IsValid);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.IsType<UninitializedErrDiagnostic>(diagnostic.Payload);
        var exception = Assert.Throws<KafeErrorException>(() => err.Unwrap());
        Assert.IsType<UninitializedErrDiagnostic>(exception.Diagnostic.Payload);
    }

    [Fact]
    public void ErrOfDiagnostic_Default_ReturnsUninitializedError()
    {
        Err<Diagnostic> err = default;

        Assert.False(err.HasValue);
        Assert.True(err.HasError);
        var diagnostic = Assert.IsType<Diagnostic>(err.Diagnostic);
        Assert.IsType<UninitializedErrDiagnostic>(diagnostic.Payload);
    }

    [Fact]
    public void Err_DefaultDiagnostic_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() => new Err<object>(null, default(Diagnostic)));
    }

    [Fact]
    public void Err_PartialSuccess_HasBothValueAndError()
    {
        var names = new List<string?> { "Adam", null, "Jonáš" };
        Err<List<string?>> err = (names, new Diagnostic(new GenericErrorDiagnostic()));
        Assert.True(err.HasError);
        Assert.True(err.HasValue);
        Assert.Equal(err.Value, names);
        Assert.IsType<GenericErrorDiagnostic>(err.Diagnostic.Value.Payload);
    }

    [Fact]
    public void Err_ForParameter_AttachesValidatedPathWithoutWrappingDiagnostic()
    {
        Err<TestEntity> err = Err.Fail<TestEntity>(new GenericErrorDiagnostic());
        var originalDiagnostic = Assert.IsType<Diagnostic>(err.Diagnostic);
        Expression<Func<TestEntity, object?>> path = entity => entity.Id;

        var result = err.ForParameter(path);

        Assert.True(result.HasError);
        Assert.False(result.HasValue);
        var diagnostic = Assert.IsType<Diagnostic>(result.Diagnostic);
        Assert.Equal(originalDiagnostic.Payload, diagnostic.Payload);
        Assert.Equal(originalDiagnostic.StackTrace, diagnostic.StackTrace);
        Assert.NotNull(diagnostic.ParameterPath);
        Assert.Same(path, diagnostic.ParameterPath.Expression);
        Assert.Equal(typeof(TestEntity), diagnostic.ParameterPath.RootType);
    }

    [Fact]
    public void Err_ForParameterWithoutDiagnostic_ThrowsInvalidOperationException()
    {
        Err<TestEntity> err = new(new TestEntity("test"));

        Assert.Throws<InvalidOperationException>(() => err.ForParameter(entity => entity.Id));
    }

    [Fact]
    public void Err_SelectWithSameType_PreservesParameterPathAndDiagnostic()
    {
        Err<TestEntity> err = Err.Wrap(
            new TestEntity("before"),
            new GenericErrorDiagnostic(),
            DiagnosticSeverity.Warning
        ).ForParameter(entity => entity.Id);

        var result = err.Select(entity => entity with { Id = "after" });

        Assert.False(result.HasError);
        Assert.Equal("after", result.Value.Id);
        var diagnostic = Assert.IsType<Diagnostic>(result.Diagnostic);
        Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.NotNull(diagnostic.ParameterPath);
    }

    [Fact]
    public void Err_SelectWithDifferentType_DropsParameterPathFromFailure()
    {
        Err<TestEntity> err = Err.Fail<TestEntity>(new GenericErrorDiagnostic())
            .ForParameter(entity => entity.Id);

        Err<string> result = err.Select(entity => entity.Id);

        Assert.True(result.HasError);
        Assert.Null(result.Diagnostic.Value.ParameterPath);
    }

    [Fact]
    public void Err_SelectWithDifferentType_DropsParameterPathFromWarning()
    {
        Err<TestEntity> err = Err.Wrap(
            new TestEntity("test"),
            new GenericErrorDiagnostic(),
            DiagnosticSeverity.Warning
        ).ForParameter(entity => entity.Id);

        Err<string> result = err.Select(entity => entity.Id);

        Assert.False(result.HasError);
        Assert.Equal("test", result.Value);
        var diagnostic = Assert.IsType<Diagnostic>(result.Diagnostic);
        Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.Null(diagnostic.ParameterPath);
    }

    [Fact]
    public void Err_CombineDefault_ReplacesUninitializedError()
    {
        Err<object> err = default;

        var result = err.Combine(
            new Diagnostic(new GenericErrorDiagnostic()),
            new Diagnostic(new GenericErrorDiagnostic())
        );

        var diagnostic = Assert.IsType<Diagnostic>(result.Diagnostic);
        var aggregate = Assert.IsType<AggregateDiagnostic>(diagnostic.Payload);
        Assert.Equal(2, aggregate.Count);
        Assert.Equal(2, diagnostic.Children.Length);
        Assert.All(diagnostic.Children, d => Assert.IsType<GenericErrorDiagnostic>(d.Payload));
    }

    [Fact]
    public void Err_Combine_PreservesParameterPath()
    {
        Err<TestEntity> err = Err.Fail<TestEntity>(new GenericErrorDiagnostic())
            .ForParameter(entity => entity.Id);

        var result = err
            .Combine(new Diagnostic(new GenericErrorDiagnostic()))
            .Combine(new Diagnostic(new GenericErrorDiagnostic()));

        Assert.NotNull(Assert.IsType<Diagnostic>(result.Diagnostic).ParameterPath);
    }

    private sealed record TestEntity(string Id);
}


