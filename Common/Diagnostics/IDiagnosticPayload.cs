using System;

namespace Kafe;

/// <summary>
/// The type and arguments of an <see cref="Diagnostic"/> payload.
/// </summary>
public interface IDiagnosticPayload : IKafeTypeMetadata
{
    public static readonly string TypeCategory = "diagnostic";

    /// <summary>
    /// A long-form description of the diagnostic (without formatting placeholders).
    /// </summary>
    public static virtual LocalizedString? Description { get; }

    /// <summary>
    /// Message that will be composed for a specific instance of this diagnostic payload (with formatting placeholders).
    /// </summary>
    public static virtual LocalizedString? MessageFormat { get; }

    /// <summary>
    /// The default severity used when constructing a diagnostic of this type.
    /// The severity of a constructed <see cref="Diagnostic"/> is instance state and cannot be changed through
    /// registration metadata.
    /// </summary>
    public static virtual DiagnosticSeverity Severity { get; }
}
