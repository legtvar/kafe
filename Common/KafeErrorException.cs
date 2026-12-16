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
        if (diagnostic.ParameterPath is not null)
        {
            message = $"{message} (Parameter: {diagnostic.ParameterPath.ToJsonPointer()})";
        }

        return diagnostic.Payload switch
        {
            AggregateDiagnostic aggregate =>
                $"{message} {string.Join(" | ", aggregate.Inner.Select(FormatDiagnostic))}",
            _ => message
        };
    }
}
