namespace Kafe;

public static class Err
{
    public static Err<T> Wrap<T>(
        T value,
        IDiagnosticPayload diagnosticPayload,
        DiagnosticSeverity? severityOverride = null,
        int skipFrames = 1
    )
    {
        return new Err<T>(
            value,
            new Diagnostic(
                diagnosticPayload,
                skipFrames: skipFrames + 1,
                severityOverride: severityOverride
            )
        );
    }

    public static Err<T> Fail<T>(
        IDiagnosticPayload diagnosticPayload
    )
    {
        return Wrap<T>(default!, diagnosticPayload, DiagnosticSeverity.Error, skipFrames: 2);
    }

    public static Diagnostic Fail(
        IDiagnosticPayload diagnosticPayload
    )
    {
        return Diagnostic.Fail(diagnosticPayload, skipFrames: 2);
    }

    public static Err<T> Succeed<T>(T value)
    {
        return new Err<T>(value);
    }

    public static Err<T> Warn<T>(
        T value,
        IDiagnosticPayload diagnosticPayload
    )
    {
        return Wrap<T>(value, diagnosticPayload, DiagnosticSeverity.Warning, skipFrames: 2);
    }
}
