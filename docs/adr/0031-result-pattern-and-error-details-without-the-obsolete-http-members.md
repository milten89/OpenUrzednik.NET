---
status: accepted
date: 2026-12-26
confidence: high
decision-makers: milten89
---

# 0031. Result pattern, error contract and error details, without the obsolete HTTP members

## Context and Problem Statement

This record supersedes [ADR-0002](0002-result-pattern-and-error-handling.md) (the result pattern and the error contract, released in 1.0.0) and [ADR-0021](0021-transport-subclasses-of-condition-errors.md) (transport and provider subclasses of the condition errors and the JSON-shaped metadata view, released in 1.1.0). It restates both decisions as they stand for 2.0, so a reader never combines three records, and makes the change ADR-0021 planned for 2.0.

Core 1.0.0 shipped seven condition types with an HTTP `statusCode` constructor parameter, the accessor class `HttpErrorMetadata`, and a `retryAfter` metadata key holding a `TimeSpan`. 1.1.0 moved the HTTP details into `OpenUrzednik.Transport.Http` and marked those members `[Obsolete]`, but kept them working: library code no longer calls them, the HTTP accessors still fall back to the metadata key, and `retryAfter` is still written next to its ISO form `retryAfterDuration`. [ADR-0029](0029-compatibility-policy-with-marked-caller-only-interfaces.md) lets a major remove a member that shipped as `[Obsolete]` in at least one minor. What is the contract between a returned and a thrown failure, where do transport and provider details live, what may `Metadata` hold, and which 1.x leftovers go in 2.0?

## Decision Drivers

* A consumer can handle every expected failure without `try/catch`; consumers preferring exceptions still have a simple path (`EnsureSuccess()`).
* Real bugs and fatal conditions aren't hidden inside results, and caller-initiated cancellation behaves as everywhere else in .NET.
* Core is transport-agnostic: its condition types are used as they are by every transport (REST, SOAP, a downloaded file), and it holds no transport types.
* Details are typed, read without string keys, and not boxed unless someone asks for them (CLAUDE.md "Performance").
* `Metadata` can be copied as it is into a ProblemDetails response, logs or OpenTelemetry attributes, and read from other languages, also under Native AOT.
* A new detail can be added without changing a released type or interface; a provider adds typed details of its own API without a change in Core or the transport package, and without losing the transport's details.
* An app that builds its own client in this style can create the same errors as the providers.
* Packages of different versions meet in one app (NuGet resolves the highest version a dependency asks for), so nothing internal may become a contract between packages.
* A major version is the only place to remove members, so 2.0 removes everything that 1.1 marked obsolete for it: one break, not one per major.

## Considered Options

The contract:

* All failures that can happen during normal execution are returned in the result
* Only API responses (HTTP status, payload) are returned in the result; transport failures are thrown
* Replace the custom result with a third-party library or plain exceptions

Parts of the result API:

* A dual surface: a throwing and a result-returning method for each operation
* Implicit conversions from a value or an error to `OpenUrzednikResult<T>`
* .NET's `ValidationException` and `SerializationException` as the exceptions of validation and serialization errors

Error details:

* Transport packages with subclasses that implement detail interfaces, provider subclasses of them for a provider's own details, typed detail subclasses for a condition's own details, and `Metadata` as a lazily built, JSON-shaped view of them
* Sealed transport subclasses, with a provider's details in Core (a generic service-error-code interface implemented by the transport subclasses)
* Provider subclasses with typed properties only, no provider detail interface
* Provider details only in the message text
* The same subclasses and interfaces in Core
* Transport subclasses with the details only in `Metadata`
* Keep the status-code constructor parameters
* An interface on the condition types themselves (`NotFoundError : IHasHttpStatusCode`)
* Any .NET value in `Metadata`, a range as a tuple or a bounds string (`"from/to"`, `"min/max"`, etc.)

The 1.x leftovers in 2.0:

* Remove every member 1.1 marked obsolete for 2.0, with the accessors' metadata fallback and the `retryAfter` key
* Keep them, still obsolete, through 2.x

## Decision Outcome

Chosen options: "All failures that can happen during normal execution are returned in the result", with no dual surface, no implicit conversion to `OpenUrzednikResult<T>` and the library's own exception types; "Transport packages with subclasses…" for the details; and "Remove every member 1.1 marked obsolete for 2.0". The result covers every expected failure without `try/catch`; the details take the transport out of Core, are typed where they exist, let a provider add its own without touching Core or the transport, and serialize the same everywhere; and 2.0 leaves Core with no HTTP member at all.

### Returned and thrown

**Returned as a failed `OpenUrzednikResult` (never thrown):**

| Condition | Error | `Code` | Metadata |
|---|---|---|---|
| An argument fails a format or range check (a currency code in the wrong format, an empty string, a date or top count out of range) | `ValidationError` (`ValidationError<T>`, `RangeValidationError<T>`, below) | `validation` | `ruleName`; `name` and `value` when known; `startName`, `start`, `endName`, `end` for a range |
| 400 | `HttpBadRequestError`; the message includes up to 500 characters of the server's message | `badRequest` | `statusCode` |
| 401, 403 | `HttpUnauthorizedError` | `unauthorized` | `statusCode` |
| 404 | `HttpNotFoundError` | `notFound` | `statusCode` |
| 200 with an empty array, for endpoints that return an array (no data for the date or range) | `NotFoundError` | `notFound` | none |
| 408 | `HttpRequestTimeoutError` | `requestTimeout` | `statusCode`, `timeout` |
| 429 | `HttpRateLimitExceededError` with `RetryAfter` | `rateLimitExceeded` | `statusCode`, `retryAfterDuration` |
| 5xx (504 included: it is the gateway, not the client, that timed out) | `HttpServiceUnavailableError` | `serviceUnavailable` | `statusCode` |
| A resilience handler's open circuit breaker or rate limiter (through the DI package, which marks these rejections so the executor tells them apart from network failures, [ADR-0024](0024-dependency-policy-with-a-7z-reader.md)) | `ServiceUnavailableError`; `Exception` is an `HttpRequestException` whose `InnerException` is the rejection | `serviceUnavailable` | none |
| Any other non-success status | `HttpUnknownError` | `unknown` | `statusCode` |
| Empty or malformed payload, deserialization or mapping failure | `SerializationError` (or a more specific error) | `serialization` | none |
| DNS, TLS or connection failure while sending (`HttpRequestException`); network failure while reading the body (`HttpRequestException`, `IOException`) | `ConnectionFailedError` with the cause in `Exception` | `connectionFailed` | none |
| Timeout: an `OperationCanceledException` while the **caller's** token is not cancelled (the request deadline, `HttpClient.Timeout`, a resilience handler's timeout) | `RequestTimeoutError`, with `Timeout` when the limit is known | `requestTimeout` | `timeout` |
| `default(OpenUrzednikResult<T>)` | `UnknownError` | `unknown` | none |

A provider may return a provider subclass of the type in the table (below), and may map a status to another condition (e.g. a quota answered with 400). The White List flat file's integrity errors (`IntegrityCheckFailedError`, `ChecksumMismatchError`) and its rule for the app's own file system are [ADR-0027](0027-white-list-flat-file-storage-and-lookup.md)'s.

The metadata keys are public constants next to the type that writes them: `HttpStatusExtensions.StatusCodeMetadataKey` (`"statusCode"`, in `OpenUrzednik.Transport.Http`), `RateLimitExceededError.RetryAfterDurationMetadataKey`, `RequestTimeoutError.TimeoutMetadataKey`, `ValidationError.RuleNameMetadataKey`, `NameMetadataKey` and `ValueMetadataKey`, and `RangeValidationError`'s four keys. A validator for a personal identifier (PESEL, NIP, REGON, bank account number) passes a masked value to `GetValidationErrorResult`, which puts it into the error's metadata ([ADR-0025](0025-telemetry-abstractions-with-metrics.md)).

**Compatibility of the error contract** (from the first stable release):

* Within a major version, the error type and `Code` of a documented condition don't change, and neither do the documented metadata keys.
* The set of errors is open: callers always handle a default case (e.g. treat any unknown error like `UnknownError`).
* A minor version may turn an `UnknownError` case into a more specific error, and may return a subclass of a condition's error type that keeps the parent's `Code` (unsealing a type is additive).

**Thrown:**

* Caller cancellation: `OperationCanceledException` when the caller's `CancellationToken` was cancelled.
* Programmer errors: `ArgumentNullException`, `ArgumentException`, invalid configuration detected in constructors/options. In every public method of a public type that returns a task (the provider clients' methods, Core's extensions on `Task<…>` such as `EnsureSuccessAsync`, `MapAsync` and `BindAsync`), a `null` argument (`ArgumentNullException`) and a value that isn't a defined enum member (`ArgumentOutOfRangeException`) are thrown **synchronously**, before the method returns its task, as the task-based asynchronous pattern says for usage errors: the method isn't `async` and checks them before it creates the task, typically by returning the task of a private `async` method. The line between thrown and returned is where the .NET design guidelines draw it: a usage error throws; a non-null value of the right type that fails a format or range check is a returned `ValidationError`.
* Fatal runtime conditions: `OutOfMemoryException`, `StackOverflowException`, etc. are never caught.

**Rules for code:**

* Never write `catch (Exception)` or a bare `catch`. Catch the specific exception types listed above and convert them to errors. The rule is not dogmatic: if a new specific exception type is expected during normal execution, add it explicitly and document why. Example: the exceptions a resilience handler throws when it rejects a request are translated in the DI packages ([ADR-0024](0024-dependency-policy-with-a-7z-reader.md)).
* Mappers and other internal code must not throw on bad API data; they return a result or the caller converts a known exception type to an error.
* Every `OpenUrzednikError` implements the protected `CreateException()` returning an `OpenUrzednikException`-derived type (the original exception, if any, becomes `InnerException`). The public, non-virtual `ToException()` calls it and attaches the error, so `EnsureSuccess()` always throws exceptions from the library's hierarchy that keep their error.
* The exception keeps the error it was created from (`OpenUrzednikException.Error`, with its metadata) and, when there were several, all of them (`Errors`).
* Several errors are produced only by validation. `EnsureSuccess()` then throws **one `OpenUrzednikValidationException` whose `Errors` lists every failure**, the pattern used by FluentValidation, never an `AggregateException` (which is outside the library's hierarchy). If a result ever holds several errors of other kinds, the first error's exception is thrown, with all of them in `Errors`.
* The exceptions of validation and serialization errors are `OpenUrzednikValidationException` and `OpenUrzednikSerializationException`, named so they don't clash with `System.ComponentModel.DataAnnotations.ValidationException` and `System.Runtime.Serialization.SerializationException`.
* `default(OpenUrzednikResult<T>)` must not be observable as a successful result: it is a failure with an `UnknownError`.
* `default(OpenUrzednikResult)` (the non-generic result) is a success on purpose: it has no value that could be uninitialized, and it is the same as `new OpenUrzednikResult()` and `OpenUrzednikResult.Success()`.
* `OpenUrzednikResult<T>.Value` on a failure throws `InvalidOperationException`, as `Nullable<T>.Value` does; the message lists each error's code and message, and the first error's exception is the `InnerException`. Callers read `Value` after `IsSuccess` or `TryGetValue`, or call `EnsureSuccess()` for a typed exception.
* Results compose with `Map`, `Bind`, `BindAsync`, `Match` and `TryGetValue`, which forward errors without copying them.
* From a value or an error, the only implicit conversion is `OpenUrzednikError` → the non-generic `OpenUrzednikResult`. There is no implicit conversion from a value or an error to `OpenUrzednikResult<T>`. A failed `OpenUrzednikResult` converts implicitly to a failed `OpenUrzednikResult<T>` with the same errors, so a failure can be passed on from a method returning the generic result; converting a successful one throws `InvalidOperationException`, because it has no value.
* Results are not comparable: `OpenUrzednikResult` and `OpenUrzednikResult<T>` don't implement `IEquatable<>`, `Equals` overrides or `==`, and the performance analyzer's CA1815 stays suppressed with that justification. Value equality would have to define when two failures are equal (the same error instances? the same codes?) and would invite comparing results instead of inspecting them. Callers compare `IsSuccess`, the value or the error codes.

### Core and the condition types

* `OpenUrzednikError` and the condition types (`BadRequestError`, `UnauthorizedError`, `NotFoundError`, `RequestTimeoutError`, `RateLimitExceededError`, `ServiceUnavailableError`, `UnknownError`, `ValidationError`, `SerializationError`, `ConnectionFailedError`, and ADR-0027's `IntegrityCheckFailedError`) have no transport members: no transport property and no transport constructor parameter. A provider maps its failures onto them, whatever the transport. A condition no existing type describes gets a new condition type (an additive change), never a transport type, base class or interface.
* A condition type may get subclasses that add typed details: a transport's, a provider's (both below) or the condition's own (`ValidationError<T>`). They keep the condition's `Code` and exception type, so `is`, `Code` checks and `EnsureSuccess()` treat them like the condition. Such a condition type is designed for inheritance, so it isn't sealed (ADR-0029): `BadRequestError` to `UnknownError`, `ValidationError` and `IntegrityCheckFailedError`; `SerializationError`, `ConnectionFailedError` and a new condition type stay sealed until one needs a subclass. `CreateException()` stays overridable, so a transport subclass can attach its transport's exception (e.g. a BCL `HttpRequestException`) as the `InnerException`; it returns its condition's exception type.
* Core holds no transport types and no provider types.
* The underlying exception, when there is one, stays in the error's `Exception` property (on the types that have it), whatever the transport.

### Validation details

* `ValidationError` has `RuleName` and `Name`. `ValidationError<T>` (sealed) carries the rejected value as `T Value`, unboxed; its exception boxes it only when created. The constructor taking `object? value` stays, and its value is reachable only through `Metadata`.
* A rule over two parameters is a `RangeValidationError` (abstract, with a `private protected` constructor, so only Core derives from it: it isn't an extension point) carrying `StartName` and `EndName`, and `RangeValidationError<T>` (sealed) with `T Start` and `T End`. Start and end name the lower and upper bound of any pair (`from`/`to`, `min`/`max`, etc.); the parameters' own names are in `StartName` and `EndName`. Its `Name` is `null`. A range is never a tuple, in a property or in `Metadata`.
* `ValueValidator<T>.GetValidationErrorResult(string message)` returns a `ValidationError<T>`; the overload taking an `object` value returns a plain `ValidationError`.
* Public dates are `DateTime` on every target ([ADR-0005](0005-target-frameworks.md)), so a provider reports a date as `ValidationError<DateTime>` or `RangeValidationError<DateTime>`, never with its internal `DateOnly`.

### Metadata

* `Metadata` is the serialization view of an error's details; the typed properties are the typed view. Every error type keeps its own keys in it, also for details it exposes as properties, so an app can copy `Metadata` into ProblemDetails, logs or traces without a type check.
* It is built on first read: `OpenUrzednikError` calls a `protected virtual CollectMetadata` hook, in which each type adds its keys (a subclass calls the base first, so the condition's and the transport's keys stay), then the entries added with `AddMetadata`, and caches the result with `Interlocked.CompareExchange`. A value nobody reads is never converted or boxed. `AddMetadata` belongs in the constructor and invalidates the cache; a build that overlapped an `AddMetadata` call isn't cached.
* Values (the library's own keys, a provider's included), with no exception: `string`, `bool`, `int`, `long`, `double`, `null`, or arrays of one of these types (for lists of items of one kind). Smaller integers and `float` are widened, a `ulong` above `long.MaxValue` is a string. A `decimal` is an invariant string (`"1234.50"`): exact, while a JSON number is read as a `double` in most languages. A `char` and a `Guid` are strings. Dates, times and durations are ISO 8601 strings: `"2026-01-05"` (a date: midnight with no time zone, the library's public dates, or a `DateOnly`), `"2026-01-05T14:30:00"` (with the offset when the value has one, `Z` for UTC), `"14:30:00"` (a `TimeOnly`), `"PT30S"` (a duration, written by Core's own formatter as `System.Xml.XmlConvert` would, without loading `System.Xml`). An enum is its member name, unless its numbers carry a standard meaning, when the owning type writes its number (an HTTP status is an `int`, as OpenTelemetry's `http.response.status_code`). Tuples, ranges in any form, records, anonymous types, dictionaries and other objects are forbidden. Keys are camelCase public constants on the type that writes them. Identifiers stay masked ([ADR-0025](0025-telemetry-abstractions-with-metrics.md)).
* Core converts values in one internal place. The library's errors only produce convertible values; tests enforce it. A `ValidationError` value with no form (from the `object` constructor or `ValidationError<T>`) stays in `Metadata` as passed, so an app's own `ValueValidator<T>` still has its `value` key. A `RangeValidationError<T>` bound with no form is left out (`Start` and `End` keep it). Entries added through `AddMetadata` are stored as passed: for app-defined errors the rule is a recommendation.
* Core's keys: `RateLimitExceededError.RetryAfterDurationMetadataKey` (`"retryAfterDuration"`, ISO duration, always present, `null` when unknown), `RequestTimeoutError.TimeoutMetadataKey` (`"timeout"`, the same form), `ValidationError`'s `ruleName`, `name` and `value`, and `RangeValidationError`'s `startName`, `start`, `endName`, `end`, in that order.

### Transport packages

* A transport's public types live in a package of their own, `OpenUrzednik.Transport.<Transport>`, which depends only on Core; the providers that use the transport depend on it (ADR-0024 lets a provider depend on other OpenUrzednik packages). A transport's internal machinery stays shared source compiled into each provider (for HTTP, [ADR-0019](0019-shared-http-layer-tested-through-test-host.md)), never a package that providers reach through `InternalsVisibleTo`: NuGet resolves the highest version a dependency asks for, so an app can run an older provider against a newer package even with lockstep releases ([ADR-0008](0008-branching-versioning-and-release.md)). For HTTP, `src/Http/Http.props` brings the `ProjectReference` to `OpenUrzednik.Transport.Http`, so every REST provider and the shared layer's test-only hosts depend on it too. This public package holds only the error types, detail interfaces and accessors apps use, so it doesn't reopen ADR-0019's rejection of a public `OpenUrzednik.Http` package, which was about the executor's provider-only types. A new transport's package is decided in its provider ADR ([ADR-0016](0016-next-providers-and-package-naming.md)'s readiness checklist), following this pattern.
* The same holds for any internal code that several packages need, not only a transport's: it is shared source, a `src/<Area>` folder with a `.props` file that each package imports, tested and mutated through a test-only host ([ADR-0019](0019-shared-http-layer-tested-through-test-host.md), [ADR-0028](0028-mutation-testing-in-shards-of-at-most-10-minutes.md)), as `src/Http`, `src/Identifiers`, `src/Privacy`, `src/Dates` and `src/Compatibility` are. It never moves into a package that others reach through `InternalsVisibleTo`, and it isn't made public for that reason: through `InternalsVisibleTo` the internals become a contract between packages of different versions, and on netstandard2.0 their polyfills clash (CS0436); a public type would freeze API that only providers need. Core's telemetry internals ([ADR-0025](0025-telemetry-abstractions-with-metrics.md)) stay the one exception, and within a major they are only added to.
* An error caused by the transport is the transport subclass of its condition, named after the transport, or a provider subclass of it (below). For HTTP, in `OpenUrzednik.Transport.Http` (namespace `OpenUrzednik.Transport.Http`): `HttpBadRequestError`, `HttpUnauthorizedError`, `HttpNotFoundError`, `HttpRequestTimeoutError`, `HttpRateLimitExceededError`, `HttpServiceUnavailableError`, `HttpUnknownError`. Each takes its details (for HTTP the status code, a `System.Net.HttpStatusCode`) in a public constructor and keeps its condition's `Code`. Each is designed for inheritance, so it isn't sealed (ADR-0029): its `CollectMetadata` and `CreateException()` stay overridable, and it adds no abstract member.
* Transport details are read through detail interfaces, one per detail, named after the detail and implemented only by that transport's subclasses (and so by the provider subclasses that derive from them). For HTTP: `IOpenUrzednikHttpStatusCode` with `HttpStatusCode StatusCode` (429 has no named member on netstandard2.0, so callers there compare with `(HttpStatusCode)429`). A detail interface is frozen from its release, like the telemetry interfaces ([ADR-0025](0025-telemetry-abstractions-with-metrics.md)): a further detail (e.g. response headers) comes as a separate interface that callers check with `is`, never as a new member (ADR-0029).
* Each transport has extension accessors in one static class, on any error, built on its interfaces. For HTTP: `HttpStatusExtensions.GetHttpStatus()` (`HttpStatusCode?`) and `TryGetHttpStatus(out HttpStatusCode)`, with the key constant `StatusCodeMetadataKey` (`"statusCode"`). They read only the interface: an error that doesn't implement it has no HTTP status, whatever its `Metadata` holds.
* The shared HTTP layer returns the HTTP subclass for every error caused by a response status, and a provider's `MapErrorAsync` returns the HTTP subclass or a provider subclass of it for the responses it maps. An error with no response behind it is the plain condition type, or a provider subclass of it: an empty answer, a client-side timeout, a resilience handler's rejection, a network failure (`ConnectionFailedError`).

### Provider details

* Typed details of a provider's own API (an error code, the id that proves a check) are a sealed subclass in the provider package, named after the provider's type prefix (`WhiteListBadRequestError`). When the transport caused the error, it derives from the transport subclass (`WhiteListBadRequestError : HttpBadRequestError`), so `is BadRequestError`, `is HttpBadRequestError`, `IOpenUrzednikHttpStatusCode`, `GetHttpStatus()` and `Code` all work. A parameter the server rejects is the transport's bad-request subclass too (`WhiteListBadRequestError` with the server's code), not a `ValidationError`: that condition is the client's own argument check before sending. When no response caused the error, the provider subclass derives from the condition type, e.g. a condition read from a successful answer (`WhiteListNotFoundError : NotFoundError` for an entity not in the register, with the proof).
* A detail that several of a provider's error types carry is read through a provider detail interface in the provider package, named after the provider and the detail (`IWhiteListErrorCode` with `string WhiteListCode`), so one `is` check covers every condition. It follows the transport detail interfaces' rules: one per detail, frozen from its release, a further detail is a new interface. A detail only one type carries is a property of that type.
* A provider's metadata keys are camelCase public constants in the provider package, written in its subclasses' `CollectMetadata` after the base call, and follow the value rule. A provider key never reuses a key of Core or the transport (`statusCode`, `retryAfterDuration`, …), which it would overwrite. A provider ADR names the provider's error types, interfaces and keys ([ADR-0016](0016-next-providers-and-package-naming.md)).
* A provider never adds a detail to Core, to a transport package or to another provider's types.

### Removed in 2.0

These shipped in 1.0.0 and were `[Obsolete]` in 1.1.0, as ADR-0021 planned; 2.0 removes them, with baseline suppressions for exactly these members (ADR-0029):

* The constructors of the condition types that take a `statusCode`: `BadRequestError(string, int?)`, `NotFoundError(string, int?)`, `UnauthorizedError(string, int?)`, `UnknownError(string, int?)`, `RateLimitExceededError(string, TimeSpan?, int?)`, `RequestTimeoutError(string, TimeSpan?, Exception?, int?)` and `ServiceUnavailableError(string, int?, Exception?)`. The constructors without a status stay.
* `HttpErrorMetadata` (`StatusCodeKey`, `GetHttpStatusCode()`, `TryGetHttpStatusCode()`), the last transport type in Core, and with it the metadata fallback of `GetHttpStatus()` and `TryGetHttpStatus()`.
* The `retryAfter` metadata key with its `TimeSpan`, and its constant `RateLimitExceededError.RetryAfterMetadataKey`; `retryAfterDuration` and the `RetryAfter` property stay.

`"statusCode"` stays in `Metadata` as an `int`, written by the HTTP subclasses.

### Consequences

* Good, because consumers can write total handling code using `result.IsFailure` and error types only, and `EnsureSuccess()` users get a consistent exception hierarchy.
* Good, because Core describes conditions only, the same for every transport and provider, and from 2.0 has no HTTP member left.
* Good, because details are typed (`HttpNotFoundError.StatusCode`, `ValidationError<int>.Value`, `RangeValidationError<DateTime>.Start`, `IWhiteListErrorCode.WhiteListCode`) and only the errors that have them carry them; a provider adds its own details in its own package, and an error keeps its condition's and its transport's details as well.
* Good, because `Metadata` serializes the same way in JSON, logs and traces, with no exception to the value rule, can go into a ProblemDetails response as it is, and holds only types that need no registration beyond the primitives under Native AOT; nothing is converted or boxed for it unless someone reads it.
* Good, because a new detail is a new interface or subclass, so nothing released changes, and `is NotFoundError`, `is ValidationError`, a `switch` on the condition type and `Code` behave as in 1.x.
* Good, because internal code shared as source is no contract between packages: each package carries the copy it was built with, so packages of different versions can't break each other.
* Good, because `new ServiceUnavailableError(message, null)`, ambiguous in 1.1 (CS0121), compiles again: it binds to `(string, Exception?)`.
* Bad, because the HTTP layer must carefully distinguish timeout from caller cancellation, and new expected exception types must be added deliberately.
* Bad, because it departs from the .NET Framework Design Guidelines, which report failures with exceptions. The departure is deliberate: for a public API these failures (a holiday without data, a rate limit, an outage) are normal flow, and a result works like the Try pattern the guidelines recommend for common failures, without a `try/catch` per call.
* Bad, because callers must check `IsFailure` (or call `EnsureSuccess()`); a forgotten check surfaces only when they read `Value`.
* Bad, because code that compares the exact type (`error.GetType() == typeof(NotFoundError)`, Shouldly's `ShouldBeOfType<ValidationError>()`) doesn't match an HTTP, a provider or a typed validation error.
* Bad, because the HTTP subclasses are extension points: they can't be sealed again, and their constructors and overridable members are frozen within a major; each provider with its own details adds public error types and interfaces that are frozen from their release.
* Bad, because each package carries its own copy of the shared code, so a fix in it ships only in a new version of every package that compiles it; lockstep releases ([ADR-0008](0008-branching-versioning-and-release.md)) publish them together.
* Bad, because the 2.0 removal breaks source and binaries that still use the obsolete members, and changes behaviour without a compile error in two places: `GetHttpStatus()` no longer reads a `"statusCode"` an app's own error added through `AddMetadata` (such an error implements `IOpenUrzednikHttpStatusCode` or derives from an HTTP subclass instead), and `Metadata` (and an exception's `Data`) has no `retryAfter` entry. `new RequestTimeoutError(message, exception: e)`, which bound to the obsolete constructor, no longer compiles: write `new RequestTimeoutError(message, null, e)`. The 2.0.0 release notes list each under Upgrading.

### Confirmation

* WireMock tests cover every error path for each client, asserting the error type: 400 with the server's message, 401 and 403, 404, 429 with `Retry-After`, 5xx, a 200 with an empty array (`NotFoundError`, for endpoints that return an array), malformed JSON, a timeout and a connection failure. This is the canonical list; `CLAUDE.md`, `.claude/rules/testing.md` and the `/new-endpoint` skill point to it, and `WireMockErrorPathsTest` checks each client has them. Unit tests cover the status mapping in the request executor.
* The analyzer rule CA1031 (do not catch general exception types) is a warning in `src/` (`src/.editorconfig`), which CI turns into an error; the `reviewer` agent and code review reject `catch (Exception)` too. Tests aren't covered, since they may catch broadly on purpose.
* Core's tests check the metadata forms of every value type through `ValidationError` and `ValidationError<T>`, the duration formatter against `XmlConvert`, the lazy build (no collection before the first read, one cached result, `AddMetadata` after a read or during a build, concurrent first reads), `ValidationError<T>`, `RangeValidationError<T>` with its key order, `retryAfterDuration`, `timeout`, and that every Core error type follows the value rule, with no exception (`ShouldFollowTheMetadataRule()` in `TestCommon`; `ErrorMetadataTest` runs it on a sample of every error type).
* The Native AOT smoke app reads `Metadata` of a typed validation error, a range error, a rate-limit error and a timeout, so the converter runs in the native binary ([ADR-0014](0014-trimming-and-native-aot.md)).
* `OpenUrzednik.Transport.Http.Tests` checks that each HTTP subclass is its condition with the condition's `Code` and exception type, implements `IOpenUrzednikHttpStatusCode`, holds the status as an `int` in `Metadata` and follows the value rule; that a type derived from each one keeps the status, the condition's and transport's metadata keys and its own; and every path of `GetHttpStatus()` / `TryGetHttpStatus()`, including that a `"statusCode"` entry alone gives no status.
* The shared HTTP layer's tests check the exact HTTP type for each status, and the plain type for an error with no response, including a resilience rejection. A provider's tests check each of its error types: its condition, its transport details when a response is behind it, its own interface and keys, and the value rule.
* Package validation against the latest release, with the baseline suppressions of exactly the removed members, and the public API files (`*REMOVED*` lines) show what 2.0 removed; `package_guard.py` accepts baseline suppressions only while `version.json` carries the unreleased major.
* The `reviewer` agent flags a transport member (a property or a constructor parameter) on `OpenUrzednikError` or a condition type, a transport or provider type in Core, an error caused by an HTTP response created as the plain condition type, a provider subclass of a condition type where the transport caused the error, a provider subclass that isn't sealed, a provider type that implements a transport's detail interface itself instead of deriving from the transport subclass, a detail several of a provider's types carry without a provider detail interface, a provider metadata key that reuses a key of Core or the transport, a provider detail added to Core or a transport package, a transport base class or interface on a condition type, a member added to a released detail interface, a metadata value outside the rule in the library's errors, a tuple or `DateOnly` in a public error, a new `InternalsVisibleTo` from one package to another (Core's telemetry internals excepted), and a type made public only so that another package can use it.

## Pros and Cons of the Options

### Only API responses are returned in the result; transport failures are thrown

* Good, because the result holds only what the API said.
* Bad, because every caller needs a `try/catch` for the common failures (a timeout, a broken connection) as well as the result check.

### Replace the custom result with a third-party library or plain exceptions

* Good, because no own type to maintain.
* Bad, because a library would be a dependency of every package (ADR-0024), and plain exceptions put a `try/catch` around every call for failures that are normal flow.

### A dual surface: a throwing and a result-returning method for each operation

* Bad, because it doubles the API and its documentation; `EnsureSuccess()`/`EnsureSuccessAsync()` give the exception style on top of one API.

### Implicit conversions from a value or an error to `OpenUrzednikResult<T>`

* Bad, because C# doesn't apply user-defined conversions from interface types (e.g. `IReadOnlyList<T>`).
* Bad, because for `OpenUrzednikResult<object>` an error could silently become a successful value.

### .NET's `ValidationException` and `SerializationException` as the exceptions of validation and serialization errors

* Bad, because they don't derive from `OpenUrzednikException`, so they can't carry `Error`/`Errors`.
* Bad, because their meaning is different: attribute-based model validation, and the obsolete formatter serialization.
* Bad, because `DataAnnotations` is an extra package on netstandard2.0.

### Sealed transport subclasses, with a provider's details in Core

* Good, because one interface (`IOpenUrzednikServiceErrorCode`) would read every provider's error code, and the transport subclasses stay sealed.
* Bad, because a provider's concept goes into Core and the transport package, and different providers' codes, with different meanings, share one property.

### Provider subclasses with typed properties only

* Good, because there is no provider interface to freeze.
* Bad, because an app tests every type (`is WhiteListBadRequestError b`, `is WhiteListServiceUnavailableError s`, …) to read one value, and generic handling falls back to `Metadata`.

### Provider details only in the message text

* Good, because no public type changes.
* Bad, because apps parse text to act on a code, and message text isn't covered by the compatibility policy (ADR-0029).

### The same subclasses and interfaces in Core

* Good, because no new package, and Core's accessors could read the interface.
* Bad, because Core would hold every transport's types, which breaks the transport-agnostic Core this decision is for.

### Transport subclasses with the details only in `Metadata`

* Good, because no interface to freeze.
* Bad, because the details stay untyped (a string key, an `object` value), and storing an `int` boxes it on every HTTP error.

### Keep the status-code constructor parameters

* Good, because nothing changes.
* Bad, because the condition types keep an HTTP parameter, and the next transport would add another one.

### An interface on the condition types themselves

* Good, because a property pattern reads the status.
* Bad, because the interface is declared by the type, while only some instances come from HTTP (a `NotFoundError` from an empty answer has no status), and it puts a transport into Core.

### Any .NET value in `Metadata`, a range as a tuple or a bounds string (`"from/to"`, `"min/max"`, etc.)

* Good, because no conversion and no new types.
* Bad, because logs and OpenTelemetry write `TimeSpan`, `DateTime`, `DateOnly` and tuples with `ToString()` (US date order, and a tuple in the server's culture), System.Text.Json writes a tuple as `{}`, and Native AOT needs every runtime type registered for ProblemDetails; a bounds string is still a tuple, which a consumer has to split.

### Keep the obsolete members, still obsolete, through 2.x

* Good, because code that ignored the 1.1 warnings keeps compiling and running for another major.
* Bad, because Core keeps an HTTP type, the HTTP accessors keep a fallback that reads a string key, and `Metadata` keeps a value outside its own rule, for years; the next chance to remove them is 3.0.

## More Information

* Supersedes [ADR-0002](0002-result-pattern-and-error-handling.md) and [ADR-0021](0021-transport-subclasses-of-condition-errors.md); written in [#285](https://github.com/milten89/OpenUrzednik.NET/issues/285), the removal is [#287](https://github.com/milten89/OpenUrzednik.NET/issues/287). The 1.x history of both decisions (the 1.0 error contract, the 1.1 transport subclasses and the obsolete members) is in those records.
* The other 2.0 changes, each in its own issue: dropping the `net8.0` target ([#286](https://github.com/milten89/OpenUrzednik.NET/issues/286); [ADR-0005](0005-target-frameworks.md) allows the lowest .NET target to go in a major, and the abstractions' minimum rises to 10.0.0 under [ADR-0024](0024-dependency-policy-with-a-7z-reader.md)); the NBP clients' obsolete 1.0 constructors ([#387](https://github.com/milten89/OpenUrzednik.NET/issues/387), ADR-0025); the NBP models in the root namespace ([#351](https://github.com/milten89/OpenUrzednik.NET/issues/351), [ADR-0026](0026-client-api-with-one-public-namespace-per-provider.md)); and the MF White List flat-file package ([#220](https://github.com/milten89/OpenUrzednik.NET/issues/220), [ADR-0027](0027-white-list-flat-file-storage-and-lookup.md)).
* Related: [ADR-0019](0019-shared-http-layer-tested-through-test-host.md) (the shared HTTP layer that maps responses to errors; it stays internal shared source), [ADR-0016](0016-next-providers-and-package-naming.md) (provider ADRs and type prefixes), [ADR-0029](0029-compatibility-policy-with-marked-caller-only-interfaces.md) (what a major may remove).
* Until a release ships it, this record is corrected in place, with a dated line under `Corrections before release`; a released record isn't edited ([ADR-0022](0022-record-architecture-decisions-frozen-at-release.md)): a changed decision gets a new record that supersedes it.
