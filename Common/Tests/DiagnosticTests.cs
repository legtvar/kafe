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

        var message = err.Diagnostic.ToDiagnosticMessage(registry, serializerOptions: options);

        Assert.Equal("/id", message.Parameter);
    }

    private sealed record TestEntity(string Id);
}
