using System;
using System.Diagnostics.CodeAnalysis;

namespace Kafe;

// Inspired in part by: https://stackoverflow.com/questions/3151702/discriminated-union-in-c-sharp
// And: https://ziglang.org/documentation/master/#while-with-Error-Unions

/// <summary>
/// An error type. Can contain a <see cref="Diagnostic "/>, a value of <typeparamref name="T"/> or both.
/// </summary>
///
/// <remarks>
/// Guarantees that:
/// <list type="bullet">
/// <item>
/// If there's no error diagnostic (!HasError), there MUST be a valid <see cref="Value"/> (HasValue).
/// </item>
/// <item>
/// If there's no valid value (!HasValue), there MUST be an error diagnostic (HasError).
/// </item>
/// <item>
/// If there IS a valid value (HasValue), there MAY still be an error diagnostic (HasError).
/// </item>
/// </list>
///
/// In other words, <see cref="Value"/> may be null, but when it is, there must be an error <see cref="Diagnostic"/>
/// explaining why. A default-initialized <see cref="Err{T}"/> without a valid value receives an
/// <see cref="UninitializedErrDiagnostic"/> to preserve this guarantee.
/// </remarks>
public readonly record struct Err<T>
{
    private readonly T? value = default;

    private readonly Diagnostic? diagnostic = null;

    public Err(T? value, Diagnostic? diagnostic)
    {
        if (diagnostic is { IsValid: false })
        {
            throw new ArgumentException("Cannot create an Err<T> using an invalid diagnostic.", nameof(diagnostic));
        }

        if ((value is null || value is IInvalidable { IsValid: false })
            && diagnostic is not { Severity: DiagnosticSeverity.Error })
        {
            throw new ArgumentException(
                "Value cannot be null or invalid if there is no error diagnostic.",
                nameof(value)
            );
        }

        this.value = value;
        this.diagnostic = diagnostic;
    }

    public Err(T value) : this(value, null)
    {
    }

    public Err(Diagnostic? diagnostic) : this(default!, diagnostic)
    {
    }

    public T? Value => value;

    /// <summary>
    /// The diagnostic associated with this result, or <see langword="null"/> for a successful <see cref="Value"/>
    /// without any diagnostic messages.
    /// </summary>
    public Diagnostic? Diagnostic => !HasValue && diagnostic is not { Severity: DiagnosticSeverity.Error }
        ? new Diagnostic(new UninitializedErrDiagnostic(), skipFrames: 2)
        : diagnostic;

    /// <summary>
    /// Is there an error diagnostic? If yes, <see cref="Value"/> is undefined.
    /// </summary>
    [MemberNotNullWhen(true, nameof(Diagnostic))]
    [MemberNotNullWhen(false, nameof(Value))]
    public bool HasError => Diagnostic is { Severity: DiagnosticSeverity.Error };

    [MemberNotNullWhen(true, nameof(Value))]
    public bool HasValue => value is not null
        && (value is not IInvalidable invalidableValue || invalidableValue.IsValid);


    public static implicit operator Err<T>(T value)
    {
        return new Err<T>(value);
    }

    public static implicit operator Err<T>(Diagnostic diagnostic)
    {
        return new Err<T>(diagnostic);
    }

    public static implicit operator Err<T>([DisallowNull] Diagnostic? diagnostic)
    {
        if (!diagnostic.HasValue)
        {
            throw new ArgumentException("Cannot turn a null diagnostic into an Err<T>.", nameof(diagnostic));
        }

        return new Err<T>(diagnostic.Value);
    }

    public static implicit operator Err<T>((T value, Diagnostic? diagnostic) pair)
    {
        return new Err<T>(pair.value, pair.diagnostic);
    }

    public static implicit operator Err<T>((T value, Diagnostic error) pair)
    {
        return new Err<T>(pair.value, pair.error);
    }

    // NB: This is explicit to force people to unwrap their errors properly.
    public static explicit operator T(Err<T> err)
    {
        return err.Unwrap();
    }

    public KafeErrorException AsException()
    {
        if (!HasError)
        {
            throw new InvalidOperationException("This Err<T> has no error diagnostic to convert into an exception.");
        }

        return new KafeErrorException(Diagnostic.Value);
    }

    public static T Unwrap(Err<T> err)
    {
        if (err.HasError)
        {
            throw new KafeErrorException(err.Diagnostic.Value);
        }

        return err.Value;
    }

    public T Unwrap()
    {
        return Unwrap(this);
    }

    public T? GetValueOrDefault()
    {
        return HasValue ? Value : default;
    }
}
