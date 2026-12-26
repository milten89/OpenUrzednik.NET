---
paths:
  - "src/**/*.cs"
  - "tests/**/*.cs"
---

# Errors ([ADR-0031](../../docs/adr/0031-result-pattern-and-error-details-without-the-obsolete-http-members.md))

- Rule of thumb: return an error when the failure is an expected outcome of normal execution that the caller can act on in code (retry, fix the input, try another day, report bad data); throw when no caller code can fix it: caller cancellation, a programmer error (a `null` argument, invalid options), a broken environment (the app's own disk or permissions) or a fatal condition. Transient isn't required: a `ValidationError`, a 404 or a `SerializationError` are returned too. The bullets below apply it.
- Public async APIs return `Task<OpenUrzednikResult<T>>`. Failures that can happen during normal execution are returned, not thrown: validation, every non-success HTTP status, bad payloads, network errors, timeouts.
- Never write `catch (Exception)` or a bare `catch`. Catch specific types and convert them to errors. CA1031 flags it in `src/` (`src/.editorconfig`).
- Throw only for caller cancellation (`OperationCanceledException` when the caller's token is cancelled), programmer errors (`ArgumentNullException`, invalid options) and fatal errors. In every public method of a public type that returns a `Task`, a `null` argument and an undefined enum value (`ArgumentOutOfRangeException`) throw **synchronously**: the method isn't `async` and checks them before it creates the task (typically it returns the task of a private `…CoreAsync` method). A non-null value of the right type that fails a format or range check is a returned `ValidationError`.
- The flat-file package ([ADR-0027](../../docs/adr/0027-white-list-flat-file-storage-and-lookup.md), Local file-system failures) lets `IOException` and `UnauthorizedAccessException` of the app's own file system (the work directory, the built-in stores' files) propagate, documented with `<exception>` on each method: a full disk or a missing permission is the machine's problem, not a result. Library code catches them only to clean up (or resume a hash reader) and rethrows: no partial file stays, and a failed import leaves the stored days as they were. Only the hosting package handles them, by type. A store package that keeps its data elsewhere returns its failures as results.
- A timeout is an `OperationCanceledException` while `cancellationToken.IsCancellationRequested == false`. Return it as an error.
- New error types derive from `OpenUrzednikError`, define `public const string ErrorCode`, and implement `CreateException()` returning an `OpenUrzednikException` subtype. The public `ToException()` calls it and attaches the error (`OpenUrzednikException.Error`/`Errors`).
- Error types describe conditions, not transports ([ADR-0031](../../docs/adr/0031-result-pattern-and-error-details-without-the-obsolete-http-members.md)): `OpenUrzednikError` and the condition types have no transport members, and Core holds no transport types (except the obsolete `HttpErrorMetadata`, kept through 1.x).
  - A transport's public types live in `OpenUrzednik.Transport.<Transport>`, depending only on Core; its internals stay shared source.
  - An error caused by an HTTP response is the condition's subclass in `OpenUrzednik.Transport.Http` (`HttpNotFoundError : NotFoundError, IOpenUrzednikHttpStatusCode`, …, with a `System.Net.HttpStatusCode`; not sealed), read through `IOpenUrzednikHttpStatusCode` or `GetHttpStatus()` / `TryGetHttpStatus()`; an error with no response behind it (empty answer, client-side timeout, resilience rejection) is the plain condition type or a provider subclass of it.
  - A provider's own typed details (its API's error code, a proof id) are a sealed subclass in the provider package, named with its type prefix: derived from the HTTP subclass when a response caused the error (`WhiteListBadRequestError : HttpBadRequestError`), else from the condition type (`WhiteListNotFoundError : NotFoundError`); a detail several of its types carry is a provider detail interface (`IWhiteListErrorCode`), and its metadata keys are its own constants that never reuse a key of Core or the transport.
  - Never put a provider detail into Core or a transport package.
  - Detail interfaces are frozen: a new detail is a new interface.
  - A condition's own typed details are subclasses that keep its `Code`: `ValidationError<T>` (`Value`), `RangeValidationError<T>` (`Start`/`End`, for rules over two parameters; never a tuple).
  - Public dates in errors are `DateTime`, never `DateOnly` (ADR-0005).
  - The 1.0 `statusCode` constructors and `HttpErrorMetadata` are `[Obsolete]` until 2.0: never call them.
  - A new condition gets a new condition type, never a transport base class or interface.
- `Metadata` is the JSON-shaped view of an error's details (ADR-0031), built lazily: a type adds its keys in `protected override void CollectMetadata(...)`, not in its constructor.
  - The library's own keys hold only `string`, `bool`, `int`, `long`, `double`, `null` or arrays of one of these; `decimal` as an exact invariant string; dates, times and durations as ISO 8601 strings (`"2026-01-05"`, `"PT30S"`); enums by name unless their numbers carry a standard meaning (an HTTP status is an `int`); never tuples, ranges in one value, or other objects.
  - Keys are camelCase public constants.
  - The one exception until 2.0 is `retryAfter` (`TimeSpan`); `retryAfterDuration` is its ISO form. Its constant `RetryAfterMetadataKey` is `[Obsolete]` from 1.1: suppress CS0618 only where `CollectMetadata` writes it and in the tests that check it.
  - `TestCommon`'s `ShouldFollowTheMetadataRule()` checks it in tests; `tests/OpenUrzednik.Architecture.Tests` (`ErrorMetadataTest`) runs it on a sample of every error type and fails when a type has none or isn't public (an app matches an error's details by its type).
- Several errors (only validation produces them) are thrown by `EnsureSuccess()` as one `OpenUrzednikValidationException` listing all of them, never as `AggregateException`. Several errors of other kinds: the first error's exception, with all of them in `Errors`.
- Results are not comparable: don't add `Equals`/`==` to `OpenUrzednikResult` (CA1815 stays suppressed); compare `IsSuccess`, the value or error codes.
