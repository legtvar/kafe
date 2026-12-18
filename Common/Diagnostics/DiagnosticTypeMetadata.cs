namespace Kafe;

public record DiagnosticTypeMetadata : KafeTypeMetadata
{
    public LocalizedString? Description { get; init; }

    public LocalizedString MessageFormat { get; init; } = DiagnosticDescriptor.FallbackMessageFormat;

    public DiagnosticSeverity Severity { get; init; } = DiagnosticSeverity.Error;
}
