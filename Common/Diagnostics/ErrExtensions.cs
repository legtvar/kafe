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
            if (!err.Diagnostic.IsValid)
            {
                throw new InvalidOperationException(
                    "Cannot attach a parameter path to an invalid diagnostic."
                );
            }

            return new Err<T>(
                err.Value,
                err.Diagnostic with { ParameterPath = new DiagnosticParameterPath(parameterPath) }
            );
        }

        public Err<T> Combine(params IEnumerable<Diagnostic> diagnostics)
        {
            var validDiagnostics = diagnostics.Where(d => d.IsValid).ToImmutableArray();
            if (!validDiagnostics.Any())
            {
                return err;
            }

            return err.Diagnostic switch
            {
                { IsValid: false } or { Payload: GenericErrorDiagnostic }
                    => new Err<T>(
                        err.Value,
                        Diagnostic.Aggregate(validDiagnostics) with
                        {
                            ParameterPath = err.Diagnostic.ParameterPath
                        }
                    ),
                { Payload: AggregateDiagnostic agg }
                    => new Err<T>(
                        err.Value,
                        Diagnostic.Aggregate(agg.Inner.AddRange(validDiagnostics)) with
                        {
                            ParameterPath = err.Diagnostic.ParameterPath
                        }
                    ),
                _ => new Err<T>(err.Value, Diagnostic.Aggregate([err.Diagnostic, ..validDiagnostics]))
            };
        }

        public Err<TInner> Select<TInner>(Func<T, TInner> selector)
        {
            var diagnostic = typeof(T) == typeof(TInner)
                ? err.Diagnostic
                : err.Diagnostic with { ParameterPath = null };
            return err.HasError
                ? diagnostic
                : new Err<TInner>(selector(err.Value), diagnostic);
        }
    }
}
