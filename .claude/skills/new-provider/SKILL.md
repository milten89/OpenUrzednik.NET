---
name: new-provider
description: Checklist for adding a new provider package (e.g. MF White List, KRS, GUS BIR) and its DI package - every place in the repository a provider must touch (projects, solution filter, telemetry, tests, AOT smoke app, icon, release filters and scripts, READMEs, issue forms). Use when a provider ADR is accepted and its packages are created, and when reviewing such a PR.
argument-hint: "<package id, e.g. OpenUrzednik.MF.WhiteList>"
---

# Add a provider package

A provider PR ticks off every item below. Some fail the build or CI when missed (the allow-list, the AOT smoke app); others fail only at release or not at all (the solution filter, the release filters, the issue forms). The rules live in the ADRs, `CLAUDE.md` and `.claude/rules/`: this list says **where** each one applies. Endpoints follow `/new-endpoint`; fixtures follow `/verify-api`.

Notation, with MF White List as the example:

| Placeholder | Meaning | Example |
|---|---|---|
| `<Package>` | package id = root namespace = `ActivitySource` name | `OpenUrzednik.MF.WhiteList` |
| `<Name>` | the package id without `OpenUrzednik.` and dots: DI method names | `MFWhiteList` |
| `<Prefix>` | the type prefix the provider ADR chose | `WhiteList` |
| `<Provider>` | the folder name in shared test projects: one folder per authority, then one per provider (`MF/WhiteList`); a provider without an authority prefix uses one folder (`Nbp`) | `MF/WhiteList` |
| `<provider>` | the short name in telemetry: snake_case of the id without `OpenUrzednik.` | `mf_white_list` |
| `<icon>` | the icon file name | `icon-mf` |
| `<label>` | the GitHub label | `provider:white-list` |

## 0. Before any code

- [ ] Start from the API's file in the [public API catalogue](../../../docs/providers/catalogue/README.md) (`docs/providers/catalogue/<api>.md`): check its facts again with `/verify-api` before the provider ADR relies on them, and correct the file where they differ.
- [ ] The provider ADR is **accepted** and answers the whole readiness checklist of [ADR-0016](../../../docs/adr/0016-next-providers-and-package-naming.md), including the legal basis for automated access, the legal meaning of the output and partial batch results.
- [ ] Names follow ADR-0016: the table above. DI methods carry the package name, not the type prefix: `AddOpenUrzednik<Name>()`, `AddKeyedOpenUrzednik<Name>()`, `AddOpenUrzednik<Name>RejectionHandler()`.

## 1. Projects

- [ ] `src/<Package>/<Package>.csproj`:
  - `Description` ("Unofficial …", "Not affiliated with …"), `PackageTags`, `OpenUrzednikPackageIcon` = `<icon>.png`, `<None Include="README.md" Pack="true" PackagePath="\" Visible="false" />`;
  - **`IsPackable=false` until the package has a usable client** (ADR-0016): every merge into `develop` publishes previews of all packable projects. Next to it, `<OpenUrzednikPackableFromRelease>X.Y.Z</OpenUrzednikPackableFromRelease>` names the release planned to ship it (`ProjectListsTest` fails an unpackable project without one, #632); the PR that makes the package packable removes both, or `/prepare-release` of that version does on the release branch, as for the flat-file packages;
  - `PublicAPI.Shipped.txt` and `PublicAPI.Unshipped.txt` next to the csproj, each starting with `#nullable enable` (a missing one fails the build, CS2001); the new API goes into Unshipped, and `PublicAPI/net/` holds members only the .NET builds have;
  - an **empty** `PackageValidationBaselineVersion` until its first release (the back-merge after that release removes it; `.github/scripts/package_guard.py` fails once a released package still has it);
  - `InternalsVisibleTo` for its test projects, and `DynamicProxyGenAssembly2` with Castle's `Key` if tests mock internals (copy it from `OpenUrzednik.Nbp.csproj`);
  - netstandard2.0-only BCL packages in a `Condition="'$(TargetFramework)' == 'netstandard2.0'"` group, never `Version=` (ADR-0024); the allow-list in `src/Directory.Build.targets` fails the build on anything else;
  - dates: import `src/Dates/Dates.props` (ADR-0005): the `DateOnly` alias on netstandard2.0, its polyfills, `ToPublicDate()`, `ToIso8601String()` and `WarsawCalendar.Today` (which needs `Microsoft.Bcl.TimeProvider` on netstandard2.0, like the HTTP layer). Its tests and mutants stay in `OpenUrzednik.Core.Tests` and the `dates` shard; the provider's shard excludes `!**/Dates/**`.
  - client interfaces: import `src/Compatibility/Compatibility.props` and put `[CallerOnlyInterface]` on every public interface apps only call or mock (each `I…Client`), so a minor version may add members to it (ADR-0029; `CallerOnlyInterfaceTest` fails without it); an interface apps implement stays unmarked and goes into the test's `Frozen` list. The provider's shard excludes `!**/Compatibility/**`.
- [ ] Shared source: `src/Http/Http.props` (REST/JSON, ADR-0019; it also brings the `OpenUrzednik.Transport.Http` package, whose `Http…Error` types the executor returns, ADR-0031), `src/Identifiers/Identifiers.props` (NIP, REGON, KRS, account numbers; brings `src/Privacy`), or `src/Privacy/Privacy.props` alone (masking only). A SOAP provider follows its ADR for the transport, including its transport package (`OpenUrzednik.Transport.<Transport>`, ADR-0031).
- [ ] Code skeleton, as NBP has it: `<Prefix>Options` (with `ApiUrl` and `Timeout`, checked by the shared `RestOptions` in `src/Http/Infrastructure`: `ParseBaseUrl`, `ValidateTimeout`, `ResolveBaseAddress`; a provider-only rule goes into its own validator on top of them, as `WhiteListOptionsValidator` does), the connection that builds the executor and its `RestProviderProfile` (NBP: `Nbp/Common/NbpConnection.cs`), the `JsonSerializerContext`, and clients with the two public constructors of ADR-0026; every public type, models included, in the package's root namespace with its file in the project root (ADR-0026).
- [ ] Provider error types, if the API has details of its own (an error code, a proof id; ADR-0031): sealed `<Prefix>…Error` subclasses of the `Http…Error` types (or of the condition type when no response caused the error), a provider detail interface for a detail several of them carry, metadata keys as public constants, and a `ShouldFollowTheMetadataRule()` test for each, plus a sample of each in `tests/OpenUrzednik.Architecture.Tests/ErrorMetadataTest.cs` (its coverage test fails without one); the provider ADR names them.
- [ ] `src/<Package>.DependencyInjection`: imports `src/Http/DependencyInjection/Common/Common.props` (the rejection handler, the `ResilienceRejection.cs` marker and `OptionsValidation<TOptions>`, from which its `<Name>OptionsValidation` derives), sets `OpenUrzednikAllowedPackageReferences`, returns the `IHttpClientBuilder`, adds `AddOpenUrzednik<Name>RejectionHandler()` (ADR-0024). If request paths or queries carry identifiers: imports `src/Http/DependencyInjection/DependencyInjection.props`, calls `AddOpenUrzednikDisplayPathLogging()` on every named client, and has a test that the factory's logging carries no identifier ([ADR-0017](../../../docs/adr/0017-http-client-logging-for-identifier-paths.md)).
- [ ] Every new project in `OpenUrzednik.slnx`; the `src/` ones also in **`OpenUrzednik.Packages.slnf`**.

## 2. Telemetry (ADR-0025, ADR-0015)

- [ ] `public static class <Prefix>Telemetry` with `SourceName = "<Package>"`, as `NbpTelemetry` (`TelemetryNamesTest` checks it).
- [ ] `public static class <Prefix>LogEvents`: a REST provider mirrors the `RestLogEvents` ids (1xxx); the provider's own events from 2001 on; new ids only, never reused (`LogEventsTest` checks the ranges and the mirror). A SOAP provider's ADR decides its HTTP-level ids.
- [ ] `<InternalsVisibleTo Include="<Package>" />` in Core's .NET-only group (`src/OpenUrzednik.Core/OpenUrzednik.Core.csproj`): every provider that uses the .NET fallback trace source, SOAP ones too.
- [ ] Span names `<provider>.<area>.<operation>`, the HTTP span `<provider>.http.get` (from `RestProviderProfile`), tags `<provider>.<parameter>`; identifiers only masked or as display paths, proven per method with TestCommon's `ShouldNotLeak` (`/new-endpoint`). `TelemetryNamesTest` checks the span names, tag keys and the profile's short name; `LeakTestsTest` the leak tests.

## 3. Tests

- [ ] `tests/<Package>.Tests` (unit, a `<Prefix>LogEventsTest` like `NbpLogEventsTest`) and `tests/<Package>.DependencyInjection.Tests`.
- [ ] `tests/OpenUrzednik.IntegrationTests`: a `ProjectReference` to each package, `<Provider>/WireMock/`, `<Provider>/Fixtures/` (copied to the output like `Nbp\Fixtures`), and `[ManualFact]` real-API tests (`TestConventionsTest` checks they're explicit; `WireMockErrorPathsTest` that each client's `<Client>WireMockTest` covers ADR-0031's error paths). The WireMock tests start their server with the shared `LoopbackWireMockServer`, and each timeout and cancel test holds the response with the shared `HeldResponse` (both in `tests/OpenUrzednik.IntegrationTests/WireMock/`), cancels or advances the client's clock after `ReceivedAsync()` and awaits the call through `HeldResponse.WithoutTheResponse(call)`; no WireMock response is delayed on the real clock (RS0030 bans WireMock.Net's response delays through `BannedSymbols.Time.txt`, and `TestConventionsTest` checks the held responses and that no `WithCallback`, `WithBody`, `WithBodyAsJson` or `WithSseBody` function of the same file reads `TimeProvider.System`; `testing.md`).
- [ ] Mutation testing ([ADR-0028](../../../docs/adr/0028-mutation-testing-in-shards-of-at-most-10-minutes.md)): a shard per project under test in `tests/Mutation/shards.json`, split along folders if its CI job would take more than 10 minutes (strict files: validators, mappers, models, URL building, error mapping, anything handling identifiers) with its `stryker-<shard>.json` (it mutates only the provider's code: `!**/Http/**`, plus `!**/Identifiers/**`, `!**/Privacy/**`, `!**/Dates/**` and `!**/Compatibility/**` if the provider imports them, since their hosts' shards mutate the shared source, and it runs only the provider's tests), and a matrix entry in `.github/workflows/mutation.yml`; the shard passes on CI before the first release (the `mutation-tester` agent's scoped runs of the changed files come first, `/delegate`). If strict code has netstandard2.0 branches (`#if NET` … `#else`) that produce mutants, add a host without the `NET` symbol and a `<shard>-netstandard` shard, like `tests/OpenUrzednik.Identifiers.NetStandardBranch.TestHost` (ADR-0028). Use `/stryker` to read a report and free mutants Stryker discards next to compile errors.
- [ ] The adapter tests, with a `ProjectReference` in each test csproj: the fallback source in `tests/OpenUrzednik.Diagnostics.Tests` (like `NbpClientTracingTest`), logging and log-trace correlation in `tests/OpenUrzednik.Extensions.Logging.Tests` (like `NbpClientLoggingTest`, `NbpClientLogTraceCorrelationTest`).

## 4. Native AOT (ADR-0014)

- [ ] The dependencies and transport are AOT-safe: source-generated `JsonTypeInfo<T>` for JSON; for SOAP, no reflection-based `XmlSerializer`.
- [ ] `tests/OpenUrzednik.AotSmoke/OpenUrzednik.AotSmoke.csproj`: a `ProjectReference` and a `TrimmerRootAssembly` per package, and an `EmbeddedResource` per fixture it uses.
- [ ] `tests/OpenUrzednik.Architecture.Tests`: a `ProjectReference` per package and a type of each in `SrcAssemblies.All`, so the public-API rules cover it. Its `ProjectListsTest` fails until each new `src/` project is in the solution filter, the solution, the AotSmoke app (`ProjectReference` and `TrimmerRootAssembly`), a Stryker shard's `project`, and its shard in the `mutation.yml` matrix.
- [ ] `tests/OpenUrzednik.AotSmoke/Program.cs`: an offline call per client through a stub handler with a captured fixture (result, span, log entry), and the DI registration, default and keyed, as the NBP checks do.

## 5. Packaging and release (ADR-0008)

- [ ] Icon: an `[[icons.icon]]` entry in `assets/branding/branding.toml`, then `uv run assets/branding/generate.py` writes `<icon>.svg` and `<icon>.png`; a row in the "Package → icon" table of `assets/branding/BRANDING.md`.
- [ ] The icon PNG in `version.json` `pathFilters` and in the `paths` filter of `.github/workflows/nuget-pre-release.yml`, and in the icon list of `docs/RELEASE-PROCESS.md` (its `pathFilters` description).
- [ ] The package ids in `PACKAGES` of `.claude/skills/prepare-release/scripts/check_nuget.py`. `ProjectListsTest` checks that it, the issue forms' package dropdowns (section 6) and the icon table above list exactly the packages of the solution filter, those still unpackable with a release marker included.
- [ ] Each netstandard2.0 dependency the provider adds: a patch-only `ignore` entry and a pattern in the `published-dependencies` group of `.github/dependabot.yml`, unless an existing one covers it.
- [ ] `dotnet pack OpenUrzednik.Packages.slnf -c Release` passes package validation once the package is packable.

## 6. Docs and repository (ADR-0009)

- [ ] `src/<Package>/README.md` (what it is, the "unofficial" notice, installation, quick start, API limits, errors, telemetry reference, configuration) and `README.pl.md` (informational parts only, linking to the English sections with absolute `https://github.com/milten89/OpenUrzednik.NET/blob/main/…` URLs); the same for the DI package. `/stop-slop` on the English, `/miodkuj` on the Polish.
- [ ] Root `README.md` and `README.pl.md`: a row per package in the package table, with the state `🆕 X.Y` (the release that will ship it; never `🧪 Preview` or `✅ Stable` before that release, `/prepare-release` changes it to `✅ Stable`), and the intro and "next providers" paragraphs. `src/OpenUrzednik.Core/README.md` where it names the providers ("today `OpenUrzednik.Nbp`").
- [ ] `CLAUDE.md`: the provider in the Project section's list.
- [ ] `docs/ROADMAP.md`: the provider moves to Tier 0; in `docs/providers/catalogue/README.md` it moves to Already covered, and its catalogue file names the package.
- [ ] The package ids in the package dropdowns of `.github/ISSUE_TEMPLATE/bug_report.yml`, `feature_request.yml` and `0-question.yml`.
- [ ] The "missing or unexpected data" hints name the provider's source: `SUPPORT.md` (first bullet) and the intro of `.github/ISSUE_TEMPLATE/0-question.yml` (bilingual).
- [ ] `<label>` exists (`/triage` creates it when the provider is proposed; create it now if it is missing), its row is in the Labels table of `docs/GITHUB-SETUP.md` (the provider's ADR PR adds it; add it here if it is missing), and it is on every issue and PR of the provider, this one included.

## 7. Finish

- [ ] `uv run .github/scripts/check.py`: build, the net10.0 tests, format and the pack; then `dotnet test` of the new test projects with `-f net472` (Windows). CI runs the rest (AOT smoke publish, the edge tests, CodeQL, the mutation shards); run `check.py --full` only when the maintainer asks.
- [ ] The `reviewer` agent on the diff; the PR starts with `Closes #<issue>`.
