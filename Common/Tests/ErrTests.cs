using System.Linq.Expressions;

namespace Kafe.Common.Tests;

public class ErrTests
{
    [Fact]
    public void ErrOfInt_Default_ReturnDefault()
    {
        Err<int> err = default;
        Assert.True(err.HasValue);
        Assert.False(err.HasError);
        Assert.Equal(0, err.Value);
    }

    [Fact]
    public void ErrOfObject_Default_ReturnGenericError()
    {
        Err<object> err = default;
        Assert.False(err.HasValue);
        Assert.True(err.HasError);
        Assert.True(err.Diagnostic.IsValid);
        Assert.Equal(DiagnosticSeverity.Error, err.Diagnostic.Severity);
        Assert.IsType<GenericErrorDiagnostic>(err.Diagnostic.Payload);
    }

    [Fact]
    public void ErrOfInvalidHrib_Default_ReturnGenericError()
    {
        Err<Hrib> err = default;
        Assert.False(err.HasValue);
        Assert.True(err.HasError);
        Assert.True(err.Diagnostic.IsValid);
        Assert.Equal(DiagnosticSeverity.Error, err.Diagnostic.Severity);
        Assert.IsType<GenericErrorDiagnostic>(err.Diagnostic.Payload);
    }

    [Fact]
    public void Err_PartialSuccess_HasBothValueAndError()
    {
        var names = new List<string?> { "Adam", null, "Jonáš" };
        Err<List<string?>> err = (names, new Diagnostic(new GenericErrorDiagnostic()));
        Assert.True(err.HasError);
        Assert.True(err.HasValue);
        Assert.Equal(err.Value, names);
        Assert.IsType<GenericErrorDiagnostic>(err.Diagnostic.Payload);
    }

    [Fact]
    public void Err_ForParameter_AttachesValidatedPathWithoutWrappingDiagnostic()
    {
        Err<TestEntity> err = Err.Fail<TestEntity>(new GenericErrorDiagnostic());
        var originalDiagnostic = err.Diagnostic;
        Expression<Func<TestEntity, object?>> path = entity => entity.Id;

        var result = err.ForParameter(path);

        Assert.True(result.HasError);
        Assert.False(result.HasValue);
        Assert.Equal(originalDiagnostic.Payload, result.Diagnostic.Payload);
        Assert.Equal(originalDiagnostic.StackTrace, result.Diagnostic.StackTrace);
        Assert.NotNull(result.Diagnostic.ParameterPath);
        Assert.Same(path, result.Diagnostic.ParameterPath.Expression);
        Assert.Equal(typeof(TestEntity), result.Diagnostic.ParameterPath.RootType);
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
        Assert.Equal(DiagnosticSeverity.Warning, result.Diagnostic.Severity);
        Assert.NotNull(result.Diagnostic.ParameterPath);
    }

    [Fact]
    public void Err_SelectWithDifferentType_DropsParameterPathFromFailure()
    {
        Err<TestEntity> err = Err.Fail<TestEntity>(new GenericErrorDiagnostic())
            .ForParameter(entity => entity.Id);

        Err<string> result = err.Select(entity => entity.Id);

        Assert.True(result.HasError);
        Assert.Null(result.Diagnostic.ParameterPath);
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
        Assert.Equal(DiagnosticSeverity.Warning, result.Diagnostic.Severity);
        Assert.Null(result.Diagnostic.ParameterPath);
    }

    [Fact]
    public void Err_Combine_PreservesParameterPath()
    {
        Err<TestEntity> err = Err.Fail<TestEntity>(new GenericErrorDiagnostic())
            .ForParameter(entity => entity.Id);

        var result = err
            .Combine(new Diagnostic(new GenericErrorDiagnostic()))
            .Combine(new Diagnostic(new GenericErrorDiagnostic()));

        Assert.NotNull(result.Diagnostic.ParameterPath);
    }

    private sealed record TestEntity(string Id);
}


