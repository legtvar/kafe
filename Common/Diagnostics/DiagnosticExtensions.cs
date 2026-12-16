using System;
using System.Linq.Expressions;

namespace Kafe;

public static class DiagnosticExtensions
{
    extension(Diagnostic diagnostic)
    {
        /// <summary>
        /// Re-creates the diagnostic with a specific parameter expression.
        /// </summary>
        /// <remarks>
        /// Use <see cref="ErrExtensions.ForParameter"/> whenever possible to avoid diagnostics with invalid parameter
        /// expressions.
        /// </remarks>
        public Diagnostic ForParameter<T>(Expression<Func<T, object?>> parameterPath)
        {
            return diagnostic with { ParameterPath = new DiagnosticParameterPath(parameterPath) };
        }
    }
}
