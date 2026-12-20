---
paths:
  - "src/**/*.cs"
  - "samples/**/*.cs"
  - "benchmarks/**/*.cs"
---

# Code conventions

- Shared internal code ([ADR-0021](../../docs/adr/0021-transport-subclasses-of-condition-errors.md), [ADR-0019](../../docs/adr/0019-shared-http-layer-tested-through-test-host.md)):
  - Internal code that several packages need is shared source: a `src/<Area>` folder with a `.props` file that each package imports, tested and mutated through a test-only host (`src/Http`, `src/Identifiers`, `src/Privacy`, `src/Dates`).
  - Never move such code into a package that others reach through `InternalsVisibleTo`, and never make it public for that reason: an app can pair packages of different versions, so internals would become a cross-package contract, and on netstandard2.0 the polyfills would clash (CS0436). Core's telemetry internals (ADR-0025) are the one existing exception.
  - Types that apps use belong in a real package, such as `OpenUrzednik.Transport.Http`.
- Banned APIs (RS0030, `src/BannedSymbols.txt`): every request method of `HttpClient` and `HttpMessageInvoker`, and `HttpClientJsonExtensions` (`GetFromJsonAsync`, ADR-0019), the clock properties `DateTime.Now`/`Today`/`UtcNow` and `DateTimeOffset.Now`/`UtcNow` (use `TimeProvider` or `WarsawCalendar.Today`), `ActivitySource` and `Meter` (ADR-0025). Only the places the ADRs allow are exempt, in `src/.editorconfig` (`RestRequestExecutor.cs`, Core's `Telemetry/Activities` and `Telemetry/Metrics`, `OpenUrzednik.Diagnostics/ActivityTraceSource.cs` and `MeterMetrics.cs`); never add a symbol exemption to make a build pass (Claude Code asks before it edits `src/BannedSymbols.txt` or `src/.editorconfig`: `permissions.ask` in `.claude/settings.json`).
- Namespaces ([ADR-0026](../../docs/adr/0026-client-api-with-one-public-namespace-per-provider.md)): every public type of a provider (clients, interfaces, options, telemetry, log events, errors, models and enums) in the provider's root namespace (`OpenUrzednik.MF.WhiteList`), files in the project root; model names carry their own context (`VatStatusResult`); internal code may use area or role namespaces (`.Common`, `.Dto`, `.Search`). NBP keeps its 1.x area namespaces (`.Currency`, `.Table`, `.Gold`) until 2.0 (#351). Core: results and their `Task<…>` extensions in `OpenUrzednik.Core`, operations on a result as instance methods, extension methods next to the type they extend. No public `.Extensions`, `.Options` or `.Models` namespaces in Core or providers (package names like `OpenUrzednik.Extensions.Logging` and internal namespaces are exempt).
- Public models are `sealed record`s with `IReadOnlyList<T>` collections. Records holding lists override `Equals`/`GetHashCode` (see `Currency/CurrencyExchangeRates.cs`). New data on an existing model is a non-`required` `init` property, never a new positional parameter (it would change the constructor and `Deconstruct`); include it in a custom `Equals`/`GetHashCode` (ADR-0011).
- DTOs are `internal sealed class` in `Dto/`, with `[JsonPropertyName]`. Mark a property `required` **only if the real API always returns it**: check with `/verify-api`.
- Mappers are `internal static class Mapper` per area.
- Validators derive from `ValueValidator<T>` in `Validation/` and are `internal sealed`.
- Polish identifiers (NIP, REGON, KRS number, NRB) use the shared validators in `src/Identifiers`: a provider imports `Identifiers.props` (it brings `Privacy.props`; don't import both), throws `ArgumentNullException` for `null` first (ADR-0002), validates (spaces, hyphens and, for NIP and account numbers, a `PL` prefix are accepted) and sends the validator's `Normalized` digits; the errors carry the value masked.
  - Like `src/Privacy`, the files must not reach an assembly twice through `InternalsVisibleTo` (CS0436): a DI package or a test project that sees a provider's internals doesn't import them too.
- Public API needs `///` XML docs: a missing one is warning CS1591 in `src/`, and CI treats every warning as an error (`TreatWarningsAsErrors` when `ContinuousIntegrationBuild`; NuGet vulnerability warnings excepted). Mention API limits (date ranges, top count, publication schedule).
- Library code stays trimming- and Native AOT-safe: the .NET targets set `IsAotCompatible`, so reflection-based APIs show up as IL2xxx/IL3xxx warnings.
  - The CI job `aot (net10.0)` publishes `tests/OpenUrzednik.AotSmoke` with Native AOT, every published `src/` assembly rooted (`TrimmerRootAssembly`), so a warning in the libraries or their dependencies fails it; then it runs the binary, which calls the clients offline with captured fixtures.
  - A new published package gets a `ProjectReference` and a `TrimmerRootAssembly` there, and its dependencies and transport code must be AOT-safe (e.g. no reflection-based `XmlSerializer` for SOAP).
  - The READMEs promise this compatibility for the .NET builds of every package ([ADR-0014](../../docs/adr/0014-trimming-and-native-aot.md)).
- Large clients are split into `partial` files by area (`NbpCurrencyExchangeRateClient.BuySell.cs`).
- Messages and logs are in English. Format dates invariantly (`yyyy-MM-dd`).
- Library code (`src/`) awaits with `ConfigureAwait(false)`; CA2007 flags a missing one.
- In `src/`, CA1068 flags a `CancellationToken` that isn't the last parameter, and CA2016 one that isn't passed on to a method that takes it. Suppress either only with `[SuppressMessage(..., Justification = "...")]` on the member, saying why (the `ReadAsStreamAsync` polyfill in `src/Http/Polyfills` is the one case).
