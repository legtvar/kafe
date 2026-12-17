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
    private LocalizedString? message = null;

    public Diagnostic(
        IDiagnosticPayload payload,
        DiagnosticDescriptor? descriptorOverride = null,
        DiagnosticSeverity? severityOverride = null,
        ImmutableArray<Diagnostic> children = default,
        string? stackTrace = null,
        int skipFrames = 1
    )
    {
        var descriptor = descriptorOverride;
        descriptor ??= DiagnosticDescriptor.FromPayloadType(payload.GetType());
        Debug.Assert(payload.GetType() == descriptor.Value.PayloadType);

        Descriptor = descriptor.Value;
        Payload = payload;
        Severity = severityOverride ?? descriptor.Value.Severity;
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

    public DiagnosticDescriptor Descriptor { get; init; }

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

    public LocalizedString ToLocalizedString()
    {
        ThrowIfInvalid();
        message ??= Descriptor.GetLocalizedString(Payload);
        return message;
    }

    public DiagnosticMessage ToDiagnosticMessage(
        KafeTypeRegistry typeRegistry,
        CultureInfo? culture = null,
        JsonSerializerOptions? serializerOptions = null
    )
    {
        ThrowIfInvalid();
        return Descriptor.GetMessage(typeRegistry, Payload, culture) with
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
