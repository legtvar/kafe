using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using Kafe.Diagnostics;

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
    public void EntityNotFoundDiagnostic_MultipleIds_FormatsAllIds()
    {
        var first = Hrib.Create();
        var second = Hrib.Create();
        var diagnostic = new Diagnostic(new EntityNotFoundDiagnostic(typeof(string), [first, second]));

        var message = diagnostic.ToString(CultureInfo.InvariantCulture);

        Assert.True(message.Contains(first.ToString()), message);
        Assert.True(message.Contains(second.ToString()), message);
    }

    [Fact]
    public void Diagnostic_RegistryDescriptorOverride_FormatsLocalizedString()
    {
        var descriptor = DiagnosticDescriptor.FromPayloadType<GenericErrorDiagnostic>() with
        {
            MessageFormat = LocalizedString.CreateInvariant("Overridden message.")
        };
        var diagnostic = new Diagnostic(new GenericErrorDiagnostic());

        var defaultMessage = diagnostic.ToLocalizedString();
        var registeredMessage = diagnostic.ToLocalizedString(CreateRegistry(descriptor));

        Assert.Equal(GenericErrorDiagnostic.MessageFormat?.Invariant, defaultMessage.Invariant);
        Assert.Equal("Overridden message.", registeredMessage.Invariant);
    }

    [Fact]
    public void Diagnostic_RegistryDescriptorOverride_FormatsChildren()
    {
        var descriptor = DiagnosticDescriptor.FromPayloadType<GenericErrorDiagnostic>() with
        {
            Title = LocalizedString.CreateInvariant("Overridden title"),
            MessageFormat = LocalizedString.CreateInvariant("Overridden message.")
        };
        var diagnostic = new Diagnostic(
            new GenericErrorDiagnostic(),
            children: [new Diagnostic(new GenericErrorDiagnostic())]);

        var message = diagnostic.ToDiagnosticMessage(CreateRegistry(descriptor));
        var child = Assert.Single(message.Children);

        Assert.Equal("Overridden title", message.Title);
        Assert.Equal("Overridden message.", message.Message);
        Assert.Equal("Overridden title", child.Title);
        Assert.Equal("Overridden message.", child.Message);
    }

    [Fact]
    public void Diagnostic_RegistryDescriptorSeverity_DoesNotChangeInstanceSeverity()
    {
        var descriptor = DiagnosticDescriptor.FromPayloadType<GenericErrorDiagnostic>() with
        {
            Severity = DiagnosticSeverity.Warning
        };
        var diagnostic = new Diagnostic(new GenericErrorDiagnostic());

        var message = diagnostic.ToDiagnosticMessage(CreateRegistry(descriptor));

        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Equal(DiagnosticSeverity.Error, message.Severity);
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
    public void Diagnostic_ParameterPath_AddsJsonPointerToMessage()
    {
        var registry = CreateRegistry();
        Err<TestEntity> err = Err.Fail<TestEntity>(new GenericErrorDiagnostic());
        err = err.ForParameter(entity => entity.Id);
        var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

        var message = Assert.IsType<Diagnostic>(err.Diagnostic)
            .ToDiagnosticMessage(registry, serializerOptions: options);

        Assert.Equal("/id", message.Parameter);
    }

    [Fact]
    public void Diagnostic_Children_AreRecursivelyConvertedToMessages()
    {
        var grandchild = new Diagnostic(new GenericErrorDiagnostic());
        var child = new Diagnostic(new GenericErrorDiagnostic(), children: [grandchild]);
        var diagnostic = new Diagnostic(new GenericErrorDiagnostic(), children: [child]);

        var message = diagnostic.ToDiagnosticMessage(CreateRegistry());

        var childMessage = Assert.Single(message.Children);
        Assert.Single(childMessage.Children);
    }

    [Fact]
    public void Diagnostic_InvalidChild_ThrowsArgumentException()
    {
        Assert.Throws<ArgumentException>(() => new Diagnostic(
            new GenericErrorDiagnostic(),
            children: [default(Diagnostic)]
        ));
    }

    [Fact]
    public void KafeErrorException_ComposedDiagnostic_IncludesChildren()
    {
        var diagnostic = new Diagnostic(
            new GenericErrorDiagnostic(),
            children: [new Diagnostic(new BadHribDiagnostic("child-value"))]
        );

        var exception = new KafeErrorException(diagnostic);

        Assert.Contains("child-value", exception.Message);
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

    private static KafeTypeRegistry CreateRegistry(DiagnosticDescriptor? descriptor = null)
    {
        var registry = new KafeTypeRegistry();
        registry.Register(new KafeTypeMetadata(
            new KafeType("test", "diagnostic", "generic-error"),
            typeof(GenericErrorDiagnostic),
            ImmutableHashSet<Type>.Empty,
            GenericErrorDiagnostic.Title,
            null,
            descriptor ?? DiagnosticDescriptor.FromPayloadType<GenericErrorDiagnostic>()));
        return registry;
    }

    private sealed record TestEntity(string Id);
}
