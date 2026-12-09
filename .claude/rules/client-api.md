---
paths:
  - "src/**/*.cs"
  - "tests/**/*.cs"
  - "samples/**/*.cs"
---

# Client API ([ADR-0026](../../docs/adr/0026-client-api-with-one-public-namespace-per-provider.md))

- The default case is one line (`new NbpGoldPriceClient(httpClient)`).
- No parallel API variants: one public method per operation, returning a result; the exception style comes only through `EnsureSuccess()` / `EnsureSuccessAsync()`.
- `CancellationToken cancellationToken = default` is the last parameter of every async method, in both interfaces and implementations. In `src/`, CA1068 checks the order and CA2016 that the token is passed on; `tests/OpenUrzednik.Architecture.Tests` checks that every public async method has one. Core's result combinators (`EnsureSuccessAsync`, `MapAsync`, `BindAsync`) take none: they continue an operation the caller started with its own token. Nor does a member whose signature comes from outside the packages (`IAsyncDisposable.DisposeAsync`).
- Parts that shape requests (the URL builders, `NbpTable`) are internal; tests replace them through an internal constructor. Each client has the public constructors `(HttpClient)` and `(HttpClient, <Prefix>Options? options = null, TimeProvider? timeProvider = null, OpenUrzednikTelemetry? telemetry = null)` (`NbpOptions`, `WhiteListOptions`; the telemetry container holds the logger, trace source and metrics, ADR-0025). Until 2.0 the NBP clients instead have prefix overloads without default values next to their obsolete 1.0 constructor. Gateways use the options' `ApiUrl` and a `DelegatingHandler`.
- Cross-cutting HTTP concerns belong in `DelegatingHandler`s. Auth that needs protocol calls (a session login, token acquisition) or credentials passed as API arguments belongs in the provider, designed in its provider ADR (ADR-0016).
