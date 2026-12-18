using System;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Kafe;

/// <summary>
/// A user-facing structure representing an error, a warning, or a less severe note.
/// Compared to exception messages, these must be localized as they are sent and may be displayed to the user through
/// the client.
/// </summary>
public partial record struct Diagnostic : IFormattable, IInvalidable
{
    public Diagnostic(
        IDiagnosticPayload payload,
        DiagnosticSeverity? severityOverride = null,
        ImmutableArray<Diagnostic> children = default,
        string? stackTrace = null,
        int skipFrames = 1
    )
    {
        Payload = payload;
        Severity = severityOverride
            ?? DiagnosticDescriptor.FromPayloadType(payload.GetType()).Severity;
        Children = children.IsDefault ? [] : children;
        foreach (var child in Children)
        {
            if (!child.IsValid)
            {
                throw new ArgumentException("Cannot compose a diagnostic with an invalid child.", nameof(children));
            }
        }

        StackTrace = stackTrace ?? new StackTrace(skipFrames: skipFrames, fNeedFileInfo: true).ToString();
    }

    /// <summary>
    /// Whether this diagnostic was properly initialized. This is a defensive check for default struct values;
    /// absence of a diagnostic on a successful <see cref="Err{T}"/> is represented by a null
    /// <see cref="Err{T}.Diagnostic"/>.
    /// </summary>
    public readonly bool IsValid => IInvalidable.GetIsValid(Payload);

    public IDiagnosticPayload Payload { get; init; }

    public DiagnosticSeverity Severity { get; init; }

    [JsonIgnore]
    public DiagnosticParameterPath? ParameterPath { get; init; }

    /// <summary>
    /// Diagnostics nested beneath this one, independently of its payload type.
    /// </summary>
    [JsonIgnore]
    public ImmutableArray<Diagnostic> Children { get; init; } = [];

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? StackTrace { get; init; }

    /// <summary>
    /// Formats the diagnostic using the built-in metadata declared by its payload type.
    /// </summary>
    public LocalizedString ToLocalizedString()
    {
        ThrowIfInvalid();
        return DiagnosticDescriptor.FromPayloadType(Payload.GetType()).GetLocalizedString(Payload);
    }

    /// <summary>
    /// Formats the diagnostic using the effective descriptor registered for its payload type.
    /// </summary>
    public LocalizedString ToLocalizedString(KafeTypeRegistry typeRegistry)
    {
        ThrowIfInvalid();
        return typeRegistry.RequireDiagnosticDescriptor(Payload.GetType()).GetLocalizedString(Payload, typeRegistry);
    }

    public DiagnosticMessage ToDiagnosticMessage(
        KafeTypeRegistry typeRegistry,
        CultureInfo? culture = null,
        JsonSerializerOptions? serializerOptions = null
    )
    {
        ThrowIfInvalid();
        var kafeType = typeRegistry.RequireType(Payload.GetType());
        var descriptor = typeRegistry.RequireDiagnosticDescriptor(kafeType);
        return descriptor.GetMessage(kafeType, Payload, culture, typeRegistry) with
        {
            Severity = Severity,
            Parameter = ParameterPath?.ToJsonPointer(serializerOptions),
            Children = Children.IsDefaultOrEmpty
                ? []
                : [
                    ..Children.Select(child => child.ToDiagnosticMessage(typeRegistry, culture, serializerOptions))
                ],
            StackTrace = StackTrace
        };
    }

    public static Diagnostic FromDiagnosticMessage(KafeTypeRegistry typeRegistry, DiagnosticMessage message)
    {
        // TODO: Implement diagnostic deserialization if we ever collect diagnostics from the outside.
        throw new NotImplementedException();
    }

    public string ToString(CultureInfo culture)
    {
        return ToLocalizedString()[culture];
    }

    public override string ToString()
    {
        return ToString(CultureInfo.InvariantCulture);
    }

    string IFormattable.ToString(string? _, IFormatProvider? formatProvider)
    {
        if (formatProvider is not CultureInfo culture)
        {
            throw new ArgumentException("Format provider must be a CultureInfo.", nameof(formatProvider));
        }

        return ToString(culture);
    }

    private readonly void ThrowIfInvalid()
    {
        if (!IsValid)
        {
            throw new InvalidOperationException("A default or invalid diagnostic cannot be formatted or serialized.");
        }
    }
}
