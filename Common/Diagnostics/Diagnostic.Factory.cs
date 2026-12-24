using System;
namespace Kafe;

public partial record struct Diagnostic
{
    public static Diagnostic Fail(
        IDiagnosticPayload diagnosticPayload,
        int skipFrames = 1
    )
    {
        return new Diagnostic(
            payload: diagnosticPayload,
            severityOverride: DiagnosticSeverity.Error,
            skipFrames: skipFrames + 1
        );
    }

    public static Diagnostic FromException(
        Exception exception
    )
    {
        return new Diagnostic(
            payload: new InternalErrorDiagnostic(exception.GetType(), exception.Message),
            stackTrace: exception.StackTrace
        );
    }
}
