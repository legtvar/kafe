using System.Globalization;
using Microsoft.Extensions.Logging;

namespace Kafe;

public static class LoggerExtensions
{
    extension(ILogger self)
    {
        public void LogErr<T>(Err<T> err, string? message, params object?[] args)
        {
            if (err.Diagnostic is { } diagnostic)
            {
                self.LogDiagnostic(diagnostic, message, args);
            }
        }

        public void LogErr<T>(Err<T> err)
        {
            self.LogErr(err, message: null);
        }

        public void LogDiagnostic(Diagnostic diagnostic, string? message, params object?[] args)
        {
            var level = diagnostic.Severity switch
            {
                DiagnosticSeverity.Debug => LogLevel.Debug,
                DiagnosticSeverity.Info => LogLevel.Information,
                DiagnosticSeverity.Warning => LogLevel.Warning,
                DiagnosticSeverity.Error => LogLevel.Error,
                _ => LogLevel.None
            };

            self.Log(level, message + "\n{Diagnostic}", [..args, diagnostic.ToString(CultureInfo.CurrentCulture)]);
        }
    }
}
