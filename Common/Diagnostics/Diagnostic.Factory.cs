using System;
namespace Kafe;

public partial record struct Diagnostic
{
    public static Diagnostic Fail(
        IDiagnosticPayload diagnosticPayload,
        DiagnosticDescriptor? descriptorOverride = null,
        int skipFrames = 1
    )
    {
        return new Diagnostic(
            payload: diagnosticPayload,
            descriptorOverride: descriptorOverride,
            severityOverride: DiagnosticSeverity.Error,
            skipFrames: skipFrames + 1
        );
    }

    public static Diagnostic FromException(
        Exception exception,
        DiagnosticDescriptor? descriptorOverride = null
    )
    {
        return new Diagnostic(
            payload: new InternalErrorDiagnostic(exception.GetType(), exception.Message),
            descriptorOverride: descriptorOverride,
            stackTrace: exception.StackTrace
        );
    }
}
