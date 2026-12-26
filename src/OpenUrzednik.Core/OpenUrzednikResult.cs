using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;

using OpenUrzednik.Core.Errors;
using OpenUrzednik.Core.Exceptions;

namespace OpenUrzednik.Core;

/// <summary>
/// Represents the result of an operation, which can either be successful or failed with associated errors.
/// </summary>
/// <remarks>
/// <para>
/// Results are not meant to be compared: there is no <c>==</c>, and <see cref="object.Equals(object)"/> falls back to the slow,
/// reflection-based <see cref="ValueType.Equals(object)"/>. Compare <see cref="IsSuccess"/>, the value or the errors' <see cref="OpenUrzednikError.Code"/> instead.
/// </para>
/// </remarks>
[SuppressMessage("Performance", "CA1815:Override equals and operator equals on value types", Justification = "Results are deliberately not comparable (ADR-0002); compare IsSuccess, the value or the error codes instead.")]
public readonly struct OpenUrzednikResult
{
    private readonly OpenUrzednikError[]? _errors;

    /// <summary>
    /// Gets the list of errors associated with the result. If the result is successful, this will be an empty list.
    /// The list is shared with results created from this one (e.g. by <see cref="Bind{TOut}(Func{OpenUrzednikResult{TOut}})"/>); don't cast it to modify it.
    /// </summary>
    public IReadOnlyList<OpenUrzednikError> Errors => _errors ?? [];

    /// <summary>
    /// Gets a value indicating whether the result is successful. A result is considered successful if it has no associated errors.
    /// </summary>
    public bool IsSuccess => _errors is null;

    /// <summary>
    /// Gets a value indicating whether the result is a failure. A result is considered a failure if it has one or more associated errors.
    /// </summary>
    public bool IsFailure => _errors is not null;

    /// <summary>
    /// Initializes a new instance of the <see cref="OpenUrzednikResult"/> struct in a successful state.
    /// </summary>
    public OpenUrzednikResult()
        => _errors = null;

    /// <summary>
    /// Initializes a new instance of the <see cref="OpenUrzednikResult"/> struct in a failed state with a single error.
    /// </summary>
    /// <param name="error">The error associated with the failed result.</param>
    /// <exception cref="ArgumentNullException">Thrown when the error is null.</exception>
    public OpenUrzednikResult(OpenUrzednikError error)
    {
        ArgumentNullException.ThrowIfNull(error, nameof(error));

        _errors = [error];
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="OpenUrzednikResult"/> struct in a failed state with multiple errors.
    /// </summary>
    /// <param name="errors">The errors associated with the failed result.</param>
    /// <exception cref="ArgumentNullException">Thrown when the errors collection is null.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the errors collection is empty.</exception>
    public OpenUrzednikResult(IEnumerable<OpenUrzednikError> errors)
        : this(ToErrorArray(errors)) { }

    // Takes ownership of a non-empty array without copying it; used to forward the errors of another result.
    private OpenUrzednikResult(OpenUrzednikError[] errors)
        => _errors = errors;

    internal static OpenUrzednikError[] ToErrorArray(IEnumerable<OpenUrzednikError> errors)
    {
        ArgumentNullException.ThrowIfNull(errors, nameof(errors));
        var errorsArray = errors.ToArray();
        if (errorsArray.Length == 0)
            throw new InvalidOperationException("Cannot create a failure result without any errors.");

        return errorsArray;
    }

    internal OpenUrzednikError[]? ErrorArray => _errors;

    /// <summary>
    /// Creates a failed result from a single error, so an error can be returned where an <see cref="OpenUrzednikResult"/> is expected.
    /// </summary>
    /// <param name="error">The error associated with the failed result.</param>
    /// <exception cref="ArgumentNullException">Thrown when the error is null.</exception>
    [SuppressMessage("Usage", "CA2225:Operator overloads have named alternates", Justification = "The named alternative is OpenUrzednikResult.Failure(error), next to Success().")]
    public static implicit operator OpenUrzednikResult(OpenUrzednikError error) => new(error);

    /// <summary>
    /// Runs <paramref name="next"/> when this result is successful; otherwise returns this result's errors without running it.
    /// </summary>
    /// <typeparam name="TOut">The type of the value returned by <paramref name="next"/>.</typeparam>
    /// <param name="next">The operation to run after a success.</param>
    /// <returns>The result of <paramref name="next"/>, or a failure with this result's errors.</returns>
    public OpenUrzednikResult<TOut> Bind<TOut>(Func<OpenUrzednikResult<TOut>> next)
    {
        ArgumentNullException.ThrowIfNull(next);

        return _errors is null ? next() : OpenUrzednikResult<TOut>.FromErrors(_errors);
    }

    /// <summary>
    /// Runs <paramref name="next"/> when this result is successful; otherwise returns this result's errors without running it.
    /// </summary>
    /// <typeparam name="TOut">The type of the value returned by <paramref name="next"/>.</typeparam>
    /// <param name="next">The asynchronous operation to run after a success.</param>
    /// <returns>The result of <paramref name="next"/>, or a failure with this result's errors.</returns>
    public Task<OpenUrzednikResult<TOut>> BindAsync<TOut>(Func<Task<OpenUrzednikResult<TOut>>> next)
    {
        ArgumentNullException.ThrowIfNull(next);

        return _errors is null ? next() : Task.FromResult(OpenUrzednikResult<TOut>.FromErrors(_errors));
    }

    /// <summary>
    /// Returns the value of <paramref name="onSuccess"/> or <paramref name="onFailure"/>, depending on the state of the result.
    /// </summary>
    /// <typeparam name="TOut">The type of the returned value.</typeparam>
    /// <param name="onSuccess">Called when the result is successful.</param>
    /// <param name="onFailure">Called with the errors when the result is a failure.</param>
    /// <returns>The value returned by the called function.</returns>
    public TOut Match<TOut>(Func<TOut> onSuccess, Func<IReadOnlyList<OpenUrzednikError>, TOut> onFailure)
    {
        ArgumentNullException.ThrowIfNull(onSuccess);
        ArgumentNullException.ThrowIfNull(onFailure);

        return _errors is null ? onSuccess() : onFailure(_errors);
    }

    /// <summary>
    /// Throws when the result is a failure; does nothing when it is successful.
    /// </summary>
    /// <exception cref="OpenUrzednikException">
    /// Thrown when the result is a failure: the exception of its error, or one <see cref="OpenUrzednikValidationException"/> when there are several validation errors.
    /// <see cref="OpenUrzednikException.Errors"/> lists every error of the result.
    /// </exception>
    public void EnsureSuccess()
    {
        if (_errors is not null)
            throw ResultExceptions.Create(_errors);
    }

    /// <summary>
    /// Combines two results: successful if both are, otherwise a failure with the errors of both, this result's errors first.
    /// </summary>
    /// <param name="other">The second result.</param>
    /// <returns>The combined result.</returns>
    public OpenUrzednikResult And(OpenUrzednikResult other)
    {
        return IsSuccess && other.IsSuccess
            ? Success()
            : Failure(Errors.Concat(other.Errors));
    }

    /// <summary>
    /// Creates a successful <see cref="OpenUrzednikResult"/> instance.
    /// </summary>
    /// <returns>A successful <see cref="OpenUrzednikResult"/> instance.</returns>
    public static OpenUrzednikResult Success() => new();
    /// <summary>
    /// Creates a failed <see cref="OpenUrzednikResult"/> instance with a single error.
    /// </summary>
    /// <param name="error">The error associated with the failed result.</param>
    /// <returns>A failed <see cref="OpenUrzednikResult"/> instance.</returns>
    public static OpenUrzednikResult Failure(OpenUrzednikError error) => new(error);
    /// <summary>
    /// Creates a failed <see cref="OpenUrzednikResult"/> instance with multiple errors.
    /// </summary>
    /// <param name="errors">The errors associated with the failed result.</param>
    /// <returns>A failed <see cref="OpenUrzednikResult"/> instance.</returns>
    public static OpenUrzednikResult Failure(IEnumerable<OpenUrzednikError> errors) => new(errors);

    /// <summary>
    /// Creates a successful <see cref="OpenUrzednikResult{T}"/> instance with the specified value.
    /// </summary>
    /// <typeparam name="T">The type of the value associated with the successful result.</typeparam>
    /// <param name="value">The value associated with the successful result.</param>
    /// <returns>A successful <see cref="OpenUrzednikResult{T}"/> instance.</returns>
    public static OpenUrzednikResult<T> Success<T>(T value) => new(value);
    /// <summary>
    /// Creates a failed <see cref="OpenUrzednikResult{T}"/> instance with a single error.
    /// </summary>
    /// <typeparam name="T">The type of the value associated with the result.</typeparam>
    /// <param name="error">The error associated with the failed result.</param>
    /// <returns>A failed <see cref="OpenUrzednikResult{T}"/> instance.</returns>
    public static OpenUrzednikResult<T> Failure<T>(OpenUrzednikError error) => new(error);
    /// <summary>
    /// Creates a failed <see cref="OpenUrzednikResult{T}"/> instance with multiple errors.
    /// </summary>
    /// <typeparam name="T">The type of the value associated with the result.</typeparam>
    /// <param name="errors">The errors associated with the failed result.</param>
    /// <returns>A failed <see cref="OpenUrzednikResult{T}"/> instance.</returns>
    public static OpenUrzednikResult<T> Failure<T>(IEnumerable<OpenUrzednikError> errors) => new(errors);
}

/// <summary>
/// Represents the result of an operation that can either be successful with a value of type <typeparamref name="TValue"/> or failed with associated errors.
/// </summary>
/// <typeparam name="TValue">The type of the value contained in the result when it succeeds.</typeparam>
/// <remarks>
/// <para>
/// When <typeparamref name="TValue"/> is an error type (e.g. <see cref="OpenUrzednikError"/>), the constructors are ambiguous to read:
/// use <see cref="OpenUrzednikResult.Success{T}(T)"/> and <see cref="OpenUrzednikResult.Failure{T}(OpenUrzednikError)"/> instead.
/// </para>
/// <para>
/// Results are not meant to be compared: there is no <c>==</c>, and <see cref="object.Equals(object)"/> falls back to the slow,
/// reflection-based <see cref="ValueType.Equals(object)"/>. Compare <see cref="IsSuccess"/>, the value or the errors' <see cref="OpenUrzednikError.Code"/> instead.
/// </para>
/// </remarks>
[SuppressMessage("Performance", "CA1815:Override equals and operator equals on value types", Justification = "Results are deliberately not comparable (ADR-0002); compare IsSuccess, the value or the error codes instead.")]
public readonly struct OpenUrzednikResult<TValue>
{
    // The state lives in _errors so the struct stays two fields wide (16 bytes for a reference-type TValue):
    //   success -> the shared empty array, failure -> a non-empty array, default -> null (an uninitialized failure).
    // Read-only, because it is shared by every default instance of this closed type.
    // Stryker disable once String : false survivor, a static initializer runs once per test host, so Stryker activates its mutant only after a host restart; an empty message fails the tests of default instances
    private static readonly ReadOnlyCollection<OpenUrzednikError> UninitializedErrors = Array.AsReadOnly<OpenUrzednikError>(
        [new UnknownError($"The result was not initialized: default({nameof(OpenUrzednikResult)}<T>) was used instead of a result created with Success or Failure.")]);

    private readonly TValue? _value;
    private readonly OpenUrzednikError[]? _errors;

    /// <summary>
    /// Gets the list of errors associated with the result. If the result is successful, this will be an empty list.
    /// A <see langword="default"/> instance is a failure with a single <see cref="UnknownError"/>.
    /// The list is shared with results created from this one (e.g. by <see cref="Map{TOut}(Func{TValue, TOut})"/>); don't cast it to modify it.
    /// </summary>
    public IReadOnlyList<OpenUrzednikError> Errors => (IReadOnlyList<OpenUrzednikError>?)_errors ?? UninitializedErrors;

    /// <summary>
    /// Gets a value indicating whether the result is successful. Only results created with a value are successful;
    /// a <see langword="default"/> instance is not.
    /// </summary>
    public bool IsSuccess => _errors is { Length: 0 };

    /// <summary>
    /// Gets a value indicating whether the result is a failure. A result is a failure if it was created with errors or is a <see langword="default"/> instance.
    /// </summary>
    public bool IsFailure => !IsSuccess;

    /// <summary>
    /// Gets the value associated with the result. Read it only after <see cref="IsSuccess"/> or <see cref="TryGetValue"/>;
    /// <see cref="EnsureSuccess"/> returns the value or throws the error's <see cref="OpenUrzednik.Core.Exceptions.OpenUrzednikException"/>.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// Thrown when the result is a failure. The message lists each error's code and message, and the first error's exception is the
    /// <see cref="Exception.InnerException"/>.
    /// </exception>
    public TValue Value
        => IsSuccess ? _value! : throw ResultExceptions.CreateValueOfFailure(Errors);

    /// <summary>
    /// Throws an <see cref="InvalidOperationException"/> to prevent creating a generic result without explicitly providing a value.
    /// </summary>
    /// <exception cref="InvalidOperationException">Thrown when the constructor is invoked directly.</exception>
    public OpenUrzednikResult()
        => throw new InvalidOperationException("Cannot create a generic result without explicitly providing a value.");

    /// <summary>
    /// Initializes a new instance of the <see cref="OpenUrzednikResult{TValue}"/> struct in a successful state with the specified value.
    /// </summary>
    /// <param name="value">The value associated with the result.</param>
    public OpenUrzednikResult(TValue value)
        => (_value, _errors) = (value, Array.Empty<OpenUrzednikError>());

    /// <summary>
    /// Initializes a new instance of the <see cref="OpenUrzednikResult{TValue}"/> struct in a failed state with a single error.
    /// </summary>
    /// <param name="error">The error associated with the result.</param>
    /// <exception cref="ArgumentNullException">Thrown when the error is null.</exception>
    public OpenUrzednikResult(OpenUrzednikError error)
    {
        ArgumentNullException.ThrowIfNull(error, nameof(error));

        _value = default;
        _errors = [error];
    }

    /// <summary>
    /// Initializes a new instance of the <see cref="OpenUrzednikResult{TValue}"/> struct in a failed state with multiple errors.
    /// </summary>
    /// <param name="errors">The errors associated with the result.</param>
    /// <exception cref="ArgumentNullException">Thrown when the errors collection is null.</exception>
    /// <exception cref="InvalidOperationException">Thrown when the errors collection is empty.</exception>
    public OpenUrzednikResult(IEnumerable<OpenUrzednikError> errors)
        : this(OpenUrzednikResult.ToErrorArray(errors)) { }

    // Takes ownership of a non-empty array without copying it; used to forward the errors of another result.
    // It is private, so callers outside always get the public overloads.
    private OpenUrzednikResult(OpenUrzednikError[] errors)
    {
        // Stryker disable once Statement,Equality,String : the assertion only documents an invariant (every caller passes a non-empty array) and Release builds drop it
        Debug.Assert(errors.Length > 0, "A failure needs at least one error.");
        _value = default;
        _errors = errors;
    }

    internal static OpenUrzednikResult<TValue> FromErrors(OpenUrzednikError[] errors) => new(errors);

    // The errors of a failure; a default instance gets its UnknownError.
    private OpenUrzednikError[] FailureErrors => _errors ?? [UninitializedErrors[0]];

    /// <summary>
    /// Gets the value when the result is successful.
    /// </summary>
    /// <param name="value">The value when this method returns <see langword="true"/>; otherwise <see langword="default"/>.</param>
    /// <returns><see langword="true"/> when the result is successful.</returns>
    public bool TryGetValue([MaybeNullWhen(false)] out TValue value)
    {
        value = _value;
        return IsSuccess;
    }

    /// <summary>
    /// Returns the value of a successful result, or throws when the result is a failure.
    /// </summary>
    /// <returns>The value of the result.</returns>
    /// <exception cref="OpenUrzednikException">Thrown when the result is a failure, as in <see cref="OpenUrzednikResult.EnsureSuccess()"/>.</exception>
    public TValue EnsureSuccess()
    {
        if (IsFailure)
            throw ResultExceptions.Create(Errors);

        return _value!;
    }

    /// <summary>
    /// Transforms the value of a successful result. A failure is returned with its errors, and <paramref name="map"/> isn't called.
    /// </summary>
    /// <typeparam name="TOut">The type of the transformed value.</typeparam>
    /// <param name="map">The transformation. It must not fail; use <see cref="Bind{TOut}(Func{TValue, OpenUrzednikResult{TOut}})"/> if it can.</param>
    /// <returns>A successful result with the transformed value, or a failure with this result's errors.</returns>
    public OpenUrzednikResult<TOut> Map<TOut>(Func<TValue, TOut> map)
    {
        ArgumentNullException.ThrowIfNull(map);

        return IsSuccess ? new OpenUrzednikResult<TOut>(map(_value!)) : OpenUrzednikResult<TOut>.FromErrors(FailureErrors);
    }

    /// <summary>
    /// Runs <paramref name="next"/> with the value of a successful result. A failure is returned with its errors, and <paramref name="next"/> isn't called.
    /// </summary>
    /// <typeparam name="TOut">The type of the value returned by <paramref name="next"/>.</typeparam>
    /// <param name="next">The operation to run with the value.</param>
    /// <returns>The result of <paramref name="next"/>, or a failure with this result's errors.</returns>
    public OpenUrzednikResult<TOut> Bind<TOut>(Func<TValue, OpenUrzednikResult<TOut>> next)
    {
        ArgumentNullException.ThrowIfNull(next);

        return IsSuccess ? next(_value!) : OpenUrzednikResult<TOut>.FromErrors(FailureErrors);
    }

    /// <summary>
    /// Runs <paramref name="next"/> with the value of a successful result. A failure is returned with its errors, and <paramref name="next"/> isn't called.
    /// </summary>
    /// <typeparam name="TOut">The type of the value returned by <paramref name="next"/>.</typeparam>
    /// <param name="next">The asynchronous operation to run with the value.</param>
    /// <returns>The result of <paramref name="next"/>, or a failure with this result's errors.</returns>
    public Task<OpenUrzednikResult<TOut>> BindAsync<TOut>(Func<TValue, Task<OpenUrzednikResult<TOut>>> next)
    {
        ArgumentNullException.ThrowIfNull(next);

        return IsSuccess ? next(_value!) : Task.FromResult(OpenUrzednikResult<TOut>.FromErrors(FailureErrors));
    }

    /// <summary>
    /// Returns the value of <paramref name="onSuccess"/> or <paramref name="onFailure"/>, depending on the state of the result.
    /// </summary>
    /// <typeparam name="TOut">The type of the returned value.</typeparam>
    /// <param name="onSuccess">Called with the value when the result is successful.</param>
    /// <param name="onFailure">Called with the errors when the result is a failure.</param>
    /// <returns>The value returned by the called function.</returns>
    public TOut Match<TOut>(Func<TValue, TOut> onSuccess, Func<IReadOnlyList<OpenUrzednikError>, TOut> onFailure)
    {
        ArgumentNullException.ThrowIfNull(onSuccess);
        ArgumentNullException.ThrowIfNull(onFailure);

        return IsSuccess ? onSuccess(_value!) : onFailure(Errors);
    }

    /// <summary>
    /// Converts a failed <see cref="OpenUrzednikResult"/> instance to a failed <see cref="OpenUrzednikResult{TValue}"/> instance. If the result is successful, an <see cref="InvalidOperationException"/> is thrown.
    /// </summary>
    /// <param name="result">The result to convert.</param>
    /// <exception cref="InvalidOperationException">Thrown when the source result is successful.</exception>
    /// <returns>A failed <see cref="OpenUrzednikResult{TValue}"/> instance.</returns>
    [SuppressMessage("Usage", "CA2225:Operator overloads have named alternates", Justification = "The named alternative is OpenUrzednikResult.Failure<TValue>(result.Errors).")]
    [SuppressMessage("Design", "CA1065:Do not raise exceptions in unexpected locations", Justification = "Released, documented behaviour (ADR-0029): converting a successful untyped result has no value to give, a programmer error (ADR-0002).")]
    public static implicit operator OpenUrzednikResult<TValue>(OpenUrzednikResult result)
    {
        // A local and `is not null`, not a pattern variable, so that mutation testing checks the conditional (ADR-0028): replacing
        // the condition with `true` or `false` would remove the declaration of `errors`, so those mutants couldn't compile.
        var errors = result.ErrorArray;
        return errors is not null ? FromErrors(errors) : throw new InvalidOperationException("Cannot convert a successful Result to Result<TValue>.");
    }
}
