using System;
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
