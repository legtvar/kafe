using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Linq.Expressions;

namespace Kafe;

public static class ErrExtensions
{
    extension<T>(Err<T> err)
    {
        public Err<T> ForParameter(Expression<Func<T, object?>> parameterPath)
        {
            if (err.Diagnostic is not { } diagnostic)
            {
                throw new InvalidOperationException(
                    "Cannot attach a parameter path without a diagnostic."
                );
            }

            return new Err<T>(err.Value, diagnostic.ForParameter(parameterPath));
        }

        public Err<T> Combine(params IEnumerable<Diagnostic> diagnostics)
        {
            var newDiagnostics = diagnostics.ToImmutableArray();
            if (newDiagnostics.IsEmpty)
            {
                return err;
            }

            var diagnostic = err.Diagnostic;
            return diagnostic switch
            {
                null => new Err<T>(err.Value, Diagnostic.Aggregate(newDiagnostics)),
                { Payload: UninitializedErrDiagnostic }
                    => new Err<T>(
                        err.Value,
                        Diagnostic.Aggregate(newDiagnostics) with
                        {
                            ParameterPath = diagnostic.Value.ParameterPath
                        }
                    ),
                { Payload: AggregateDiagnostic }
                    => new Err<T>(
                        err.Value,
                        Diagnostic.Aggregate(diagnostic.Value.Children.AddRange(newDiagnostics)) with
                        {
                            ParameterPath = diagnostic.Value.ParameterPath
                        }
                    ),
                _ => new Err<T>(
                    err.Value,
                    Diagnostic.Aggregate([diagnostic.Value, ..newDiagnostics]) with
                    {
                        ParameterPath = diagnostic.Value.ParameterPath
                    }
                )
            };
        }

        public Err<TInner> Select<TInner>(Func<T, TInner> selector)
        {
            var diagnostic = typeof(T) == typeof(TInner) || err.Diagnostic is not { } current
                ? err.Diagnostic
                : current with { ParameterPath = null };
            return err.HasError
                ? diagnostic ?? err.Diagnostic
                : new Err<TInner>(selector(err.Value), diagnostic);
        }
    }
}
