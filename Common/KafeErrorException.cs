using System;
using System.Globalization;
using System.Linq;

namespace Kafe;

public class KafeErrorException : Exception
{
    public KafeErrorException(Diagnostic diagnostic)
        : base($"A diagnostic with a '{diagnostic.Payload.GetType().Name}' payload has been thrown as exception. "
            + FormatDiagnostic(diagnostic))
    {
        Diagnostic = diagnostic;
        StackTrace = diagnostic.StackTrace;
    }

    public Diagnostic Diagnostic { get; }

    public override string? StackTrace { get; }

    private static string FormatDiagnostic(Diagnostic diagnostic)
    {
        var message = diagnostic.ToString(CultureInfo.InvariantCulture);
        return diagnostic.Payload switch
        {
            ParameterDiagnostic parameter => $"{message} {FormatDiagnostic(parameter.Inner)}",
            AggregateDiagnostic aggregate =>
                $"{message} {string.Join(" | ", aggregate.Inner.Select(FormatDiagnostic))}",
            _ => message
        };
    }
}
