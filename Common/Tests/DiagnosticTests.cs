using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;

namespace Kafe.Common.Tests;

public class DiagnosticTests
{
    [Fact]
    public void Diagnostic_Generic_ToString()
    {
        var diagnostic = new Diagnostic(new GenericErrorDiagnostic());
        var message = diagnostic.ToString(CultureInfo.InvariantCulture);
        Assert.NotNull(message);
        Assert.Equal(GenericErrorDiagnostic.MessageFormat?.Invariant, message);
    }

    [Fact]
    public void Diagnostic_Default_ThrowsOnFormatting()
    {
        Diagnostic diagnostic = default;

        Assert.False(diagnostic.IsValid);
        Assert.False(IInvalidable.GetIsValid(diagnostic));
        Assert.Throws<InvalidOperationException>(() => diagnostic.ToString());
    }

    [Fact]
    public void DiagnosticDescriptor_Default_IsInvalid()
    {
        DiagnosticDescriptor descriptor = default;

        Assert.False(descriptor.IsValid);
        Assert.False(IInvalidable.GetIsValid(descriptor));
    }

    [Fact]
    public void DiagnosticMessage_Default_IsInvalid()
    {
        DiagnosticMessage message = default;

        Assert.False(message.IsValid);
        Assert.False(IInvalidable.GetIsValid(message));
    }

    [Fact]
    public void Diagnostic_AggregateWithDefault_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() => Diagnostic.Aggregate(
            new Diagnostic(new GenericErrorDiagnostic()),
            default
        ));
    }

    [Fact]
    public void Diagnostic_ParameterPath_AddsJsonPointerToMessage()
    {
        var registry = new KafeTypeRegistry();
        registry.Register(new KafeTypeMetadata(
            new KafeType("test", "diagnostic", "generic-error"),
            typeof(GenericErrorDiagnostic),
            ImmutableHashSet<Type>.Empty,
            GenericErrorDiagnostic.Title,
            null,
            null));
        Err<TestEntity> err = Err.Fail<TestEntity>(new GenericErrorDiagnostic());
        err = err.ForParameter(entity => entity.Id);
        var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

        var message = Assert.IsType<Diagnostic>(err.Diagnostic)
            .ToDiagnosticMessage(registry, serializerOptions: options);

        Assert.Equal("/id", message.Parameter);
    }

    [Fact]
    public void Diagnostic_ForParameter_AttachesValidatedPathWithoutWrappingPayload()
    {
        var original = new Diagnostic(new GenericErrorDiagnostic());

        var diagnostic = original.ForParameter((TestEntity entity) => entity.Id);

        Assert.IsType<GenericErrorDiagnostic>(diagnostic.Payload);
        Assert.Equal(original.StackTrace, diagnostic.StackTrace);
        Assert.NotNull(diagnostic.ParameterPath);
        Assert.Equal(typeof(TestEntity), diagnostic.ParameterPath.RootType);
        Assert.Equal("/Id", diagnostic.ParameterPath.ToJsonPointer());
    }

    private sealed record TestEntity(string Id);
}
