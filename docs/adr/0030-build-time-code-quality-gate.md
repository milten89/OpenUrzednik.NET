---
status: accepted
date: 2026-12-24
confidence: high
decision-makers: milten89
---

# 0030. Build-time code-quality gate

## Context and Problem Statement

Code quality was checked in three places with different timing. The build ran the .NET analyzers (their default rules, plus every performance rule in `src/` through `AnalysisModePerformance` `All`), IDisposableAnalyzers and the IDE rules with `TreatWarningsAsErrors`; `dotnet format --verify-no-changes` repeated the analyzers in CI's `format` job, which took about 6 minutes; and CodeQL's `security-and-quality` suite ran only on GitHub, after a push. Its `Analyze (…)` jobs pass even when they find something, so an agent had to wait for them, read the alerts through the API and fix them in a second round. Of the alerts it raised on this code base, most were advice the code follows on purpose (P/Invoke, LINQ on per-item paths) and the rest were rules a Roslyn analyzer can check during the build.

How does every finding that a deterministic tool can make fail the build on the developer's machine, before CI, with one tool owning each rule and every exception visible in the code?

## Decision Drivers

* Fail fast: a finding fails the local build (`check.py --fast`) or the local `check.py --full`, never only CI.
* Deterministic: the same code gives the same findings on every machine; no rule depends on a service.
* One owner per rule: when two tools check the same thing, one of them is turned off for it, so a fix or a suppression happens once.
* Suppressions are explicit, narrow and carry their reason in the code.
* No new runtime dependency of a package ([ADR-0024](0024-dependency-policy-with-a-7z-reader.md)): analyzers are build-only.
* The library's hot paths stay as fast as before ([`performance.md`](../../.claude/rules/performance.md)): a complexity rule is met by extracting code, never by adding allocations or indirection per request.

## Considered Options

* Analyzers in the build for every rule they can check, the rest from CodeQL's CLI in `check.py --full`, one owner per rule
* Status quo: the analyzers as they were, CodeQL only on CI
* More analyzer packages (Roslynator, Microsoft.VisualStudio.Threading.Analyzers, AsyncFixer, ErrorProne.NET) on top of the chosen ones
* CodeQL as a merge gate only: a required check that fails on an alert

## Decision Outcome

Chosen option: "Analyzers in the build for every rule they can check, the rest from CodeQL's CLI in `check.py --full`, one owner per rule".

**Analyzers.** Every project (`src/`, `tests/`, `samples/`, `benchmarks/`) gets the same rules with the same thresholds; the only differences by area are listed under *Area exceptions*.

* Microsoft's .NET analyzers: `AnalysisMode` `All` in the root `Directory.Build.props` (before, the default rules, and `AnalysisModePerformance` `All` in `src/`). The SDK sets an analysis level only for .NET 5 and later, so the .NET Framework targets of `tests/` and `benchmarks/` set `EnableNETAnalyzers`, `AnalysisLevel` and `WarningLevel` themselves, as netstandard2.0 does in `src/`: the `#if !NET` branches and the test polyfills are analyzed too.
* IDE rules that catch defects rather than taste, as warnings (`EnforceCodeStyleInBuild` was already on): IDE0004, IDE0035, IDE0045, IDE0051, IDE0052, IDE0059, IDE0060, IDE0080, IDE0082, IDE0100, IDE0110, IDE0240, IDE0241, IDE0280. IDE0046 and IDE0057 stay off: their fixes (nested conditional returns, range indexers) read worse and IDE0057 isn't available on netstandard2.0.
* Three analyzer packages, opt-in: every rule is off (`.globalconfig`) and `.editorconfig` turns on the chosen ones. `.github/scripts/analyzer_globalconfig.py` generates `.globalconfig` from the rule IDs in the analyzer assemblies of the versions `Directory.Packages.props` pins (read from the NuGet global packages folder), and its `--check` fails when the committed file doesn't list exactly those rules: in CI right after the restore (`build.yml`, before the build runs a new rule at its default severity) and in `check.py`'s default tier. A version update (Dependabot) therefore fails until someone runs the script, commits the file and decides about each new rule.
  * SonarAnalyzer.CSharp: S107, S108, S127, S134, S1067, S1117, S1215, S1244, S1696, S1764, S1858, S2178, S2184, S2190, S2445, S2681, S2696, S3237, S3776, S3981, with Sonar's default thresholds (S3776 15, S134 3, S107 7, S1067 3). Sonar treats a project that references xUnit, Shouldly or NSubstitute as a test project and skips its rules scoped to main code there (S1696, S1764, S2178, S2696, whose CodeQL queries are excluded below), so `tests/Directory.Build.props` gives every project under `tests/` a `SonarProjectConfig.xml` that makes it product code. Its licence, the Sonar Source-Available License v1, allows use as a build tool; the maintainer accepted it on 24.12.2026.
  * Meziantou.Analyzer: MA0009, MA0051 (60 lines, 40 statements), MA0076, MA0077, MA0150, MA0166, MA0167, MA0191. MA0039 and MA0049, errors by default, are off with the rest.
  * StyleCop.Analyzers: SA0002 and SA1404 (a `[SuppressMessage]` needs a `Justification`) everywhere; the documentation rules SA1604, SA1606, SA1611, SA1614, SA1615, SA1616, SA1618 and SA1622 only in `src/` (`src/.editorconfig`), for publicly visible API (`stylecop.json`: `documentExposedElements` true, internal and private elements false, and `documentInterfaces` false, so an internal interface isn't checked; a public one is, as an exposed element). CS1591 owns "missing XML comment", so SA1600 stays off.
  * IDisposableAnalyzers stays.
* The packages are central versions in `Directory.Packages.props`, referenced from the root `Directory.Build.props` with `PrivateAssets="all"`, listed in `OpenUrzednikBuildOnlyPackageReferences` (`src/Directory.Build.targets`, approved by the maintainer on 24.12.2026), so no package depends on them, and in Dependabot's `build-tooling` group.

**One owner per rule.** Where two tools check the same thing: IDE0059 over S1854 (unused assignment), S1764 over MA0172 (identical operands), S3776, S134 and MA0051 over CA1502 and CA1505 (complexity and maintainability index, off), CS1591 over SA1600, and each analyzer rule over its CodeQL query (below). Calls to obsolete members keep two owners, CS0618 and CodeQL's `cs/call-to-obsolete-method`: CodeQL doesn't read `#pragma warning disable`, so an intentional call carries both suppressions, and the query covers method calls only (CS0618 also covers properties, fields and types).

**Global settings.**

* CA1303 is off: messages and logs are English by convention, with no resources.
* CA1716 checks namespaces, types and members but not parameter names, which are released API (a rename breaks named arguments, [ADR-0029](0029-compatibility-policy-with-marked-caller-only-interfaces.md)).
* CA1062 skips `CollectMetadata`: `OpenUrzednikError` calls it with its own dictionary ([ADR-0031](0031-result-pattern-and-error-details-without-the-obsolete-http-members.md)).
* CA2007 runs on libraries only (`output_kind = DynamicallyLinkedLibrary`): an executable (the samples, the test and benchmark apps) owns its synchronization context.

**Clocks, timers and delays.** Code reads time only through a `TimeProvider`, so a test can drive it with `FakeTimeProvider` instead of waiting: RS0030 with `BannedSymbols.Time.txt` (wired from `src/Directory.Build.props` and `tests/Directory.Build.props`) fails the build on the clock properties (`DateTime.Now`, `Today` and `UtcNow`, `DateTimeOffset.Now` and `UtcNow`), `Stopwatch`, `Environment.TickCount` and `TickCount64`, `Thread.Sleep`, the `System.Threading.Timer` and `System.Timers.Timer` types, `new PeriodicTimer(TimeSpan)`, the overloads of `Task.Delay`, `Task.WaitAsync`, `new CancellationTokenSource` and `CancelAfter` that take a delay without a `TimeProvider`, and the timeout overloads of waits that have no `TimeProvider` form (`Task.Wait`, `WaitAll` and `WaitAny`, `SemaphoreSlim.Wait` and `WaitAsync`, `WaitHandle.WaitOne`, `ManualResetEventSlim.Wait`, `Monitor.Wait` and `TryEnter`, `Thread.Join`, `Process.WaitForExit`, `SpinWait.SpinUntil`, `BlockingCollection<T>`'s `TryTake`, `TryAdd`, `TryTakeFromAny` and `TryAddToAny`, the static `WaitHandle.WaitAny`, `WaitAll` and `SignalAndWait`, `CountdownEvent.Wait`, `Barrier.SignalAndWait`, `ReaderWriterLockSlim`'s `TryEnterReadLock`, `TryEnterWriteLock` and `TryEnterUpgradeableReadLock`, `SpinLock.TryEnter`): such a wait runs without a timeout, its deadline driven by a `TimeProvider`, or, where no form takes its deadline from a `TimeProvider` and the wait still needs a timeout, or where only polling on the real clock can see a state (the operating system releasing a file), behind a narrow `#pragma warning disable RS0030` with its reason. The integration tests' WireMock.Net response delays are on the list too (`WithDelay`, `WithRandomDelay`, `AddGlobalProcessingDelay`, the `GlobalProcessingDelay` setting, the delays of `Response`, of the admin `ResponseModel` and of its `ResponseModelBuilder` (the generated `int?` and `Func<int?>` overloads too), and the WireMock.org mapping model's `FixedDelayMilliseconds` and `DelayDistribution`; the projects that don't reference WireMock.Net ignore those entries): a timeout or cancel test holds the response until it ends (`HeldResponse`, #613). Library code uses the client's `TimeProvider` (on netstandard2.0 through `Microsoft.Bcl.TimeProvider`'s `TimeProviderTaskExtensions`), tests a `FakeTimeProvider`; where real time is the point (a hang guard that fails a test instead of letting it hang, a real process, an elapsed-time test of a span), the code passes `TimeProvider.System` to the `TimeProvider` overload and says why in a comment. The files `src/.editorconfig` exempts from RS0030 for the ADRs' banned APIs are exempt from this list too: `ActivitySpan` keeps its `Stopwatch` ([ADR-0025](0025-telemetry-abstractions-with-metrics.md)). MA0166 and MA0167 stay on as before.

**Area exceptions.** A rule differs by area only where a binding convention of the repository makes it impossible to meet there; each line in `.editorconfig` names that convention.

* `tests/`: IDISP005 (from before this record).
* The xUnit test projects only (`tests/*.Tests`, `tests/OpenUrzednik.IntegrationTests`; not TestCommon, the test hosts or the AotSmoke app): CA1707 (test names are `<Method>_<Condition>_<Result>`, `TestConventionsTest`), CA1062 (xUnit passes the arguments of a test method), CA1054 (`[InlineData]` can't hold a `System.Uri`), CA2007 (xUnit1030 forbids `ConfigureAwait(false)` in test methods; redundant with `output_kind` for these executables), MA0191 (ADR-0031 requires tests that pass `null` to non-nullable parameters). TestCommon, a library, awaits with `ConfigureAwait(false)` like `src/`.
* `benchmarks/`: CA1515 (BenchmarkDotNet runs only public benchmark classes) and CA5394 (benchmark data comes from a seeded `Random`, for repeatable runs); the time list `BannedSymbols.Time.txt` isn't wired there (a benchmark measures wall-clock time, and the polyfills it compares run on the real clock).
* `src/` only: the StyleCop documentation rules above.

**Suppressions.** A finding is fixed, or suppressed at the place it occurs with its reason:

* `[SuppressMessage("<Category>", "<ID>:<Title>", Justification = "<reason>")]` on the narrowest member (SA1404 fails one without a justification), or
* `#pragma warning disable <ID> // <reason>` and a matching `#pragma warning restore <ID>` in the same file, around the fewest lines.
* A CodeQL-only finding that is wrong for this code gets `// codeql[<query id>] <reason>` on a line of its own above it.
* A rule is never turned off for a project or folder to make a build pass; the area exceptions above are the complete list.

**CodeQL.** `.github/codeql/codeql-config.yml` is the one configuration, used by the `CodeQL Advanced` workflow (`config-file:`) and by `check.py --full`: the `security-and-quality` suite, `AlertSuppression.ql` (reads the `// codeql[…]` comments into the SARIF `suppressions`), and query filters that exclude each query an analyzer above owns (named next to it) and two that are noise here (`cs/linq/missed-where`, `cs/linq/missed-select`: the library avoids LINQ on per-item paths). The security queries all stay, and so do the P/Invoke and obsolete-call queries: a result that is wrong for its code gets a `// codeql[…]` comment there. `Path.Combine` (it drops the earlier parts when a later one is rooted) is banned in every project instead: RS0030 with the repository-wide list `BannedSymbols.Repository.txt` (root `Directory.Build.props`) fails the build. `cs/path-combine` stays on: the files `src/.editorconfig` exempts from RS0030 for the ADRs' banned APIs (Core's `Telemetry/Activities` and `Telemetry/Metrics`, two files of `OpenUrzednik.Diagnostics`) are exempt from the whole diagnostic, `Path.Combine` included, and CodeQL still flags a call there. Code joins paths with `Path.Join` (a polyfill in `src/Polyfills/PathPolyfills.cs` on .NET Framework and netstandard2.0), never by concatenating separators or with a helper of its own.

GitHub's code scanning opens an alert for a result whatever its SARIF `suppressions` say, so the workflow's C# job dismisses them: on `develop` only, after the maintainer reviewed the comment in its PR (a dismissal applies to every branch), `advanced-security/dismiss-alerts` dismisses each open alert whose result the SARIF marks suppressed (reason won't fix, comment `Suppressed via SARIF`) and reopens an alert it dismissed whose suppression is gone. Until the PR is merged, its new alerts stay open on the PR; one at or above the code scanning rule's thresholds (errors, security high or higher) blocks the merge, and the maintainer dismisses it by hand after reviewing the comment. Agents never dismiss an alert. A comment that reaches `main` or a support branch `release/N.x` before `develop` (a hotfix, a backport) leaves its alert open there until the maintainer dismisses it or the comment reaches `develop`.

`check.py --full` runs `.github/scripts/codeql_local.py`: it reads the codeql-action commit the workflow pins, takes the bundle version from that commit's `defaults.json`, downloads the bundle once into a cache outside the repository, copies the working tree's files (tracked, and untracked but not ignored) to `artifacts/codeql/src`, creates a C# database without a build (as CI) and analyzes it with the shared configuration. Any result without a suppression fails the step. A machine whose network is unreachable shows the step as SKIP, and CI's CodeQL job still runs; any other download failure (an HTTP error status, a TLS failure, a cache that can't be written) fails it.

**Format.** `dotnet format` checks only whitespace and code style (`dotnet format whitespace` and `dotnet format style`, both with `--verify-no-changes`), in `check.py` and in CI's `format` job: the analyzers already ran in the build, with `TreatWarningsAsErrors`.

### Consequences

* Good, because every finding a tool can make shows up in the local build or `check.py --full`, before a push, and an agent fixes it in the same change.
* Good, because each rule has one owner, so a finding is fixed or suppressed once, and every suppression carries its reason where it applies.
* Good, because CI's `format` job no longer runs the analyzers a second time.
* Good, because the local run uses CI's bundle, build mode and queries, so a PR's alerts are known before it opens.
* Bad, because every build runs more analyzers, so a full build takes longer.
* Bad, because a package update that adds rules fails CI until `.globalconfig` is regenerated (`analyzer_globalconfig.py`); the failure names the new rule IDs, and each one gets a decision instead of running unnoticed at its default severity.
* Bad, because the first `check.py --full` downloads the CodeQL bundle (about 600 MB) and the database and analysis add minutes to `--full`.
* Bad, because SonarAnalyzer.CSharp isn't open source; replacing it later means finding owners for its rules.
* Bad, because the local run can still differ from CI's in a few results: without a build, the extractor resolves types by itself (the netstandard2.0 `DateOnly` alias, the SDK it downloads), and CI runs on Linux. CI's alerts are still read after a PR opens.

### Confirmation

* The build with `TreatWarningsAsErrors` (`check.py`, CI's `ContinuousIntegrationBuild`) fails on any analyzer warning.
* `PragmaSuppressionTest` in `tests/OpenUrzednik.Architecture.Tests` fails on a `#pragma warning disable` without rule IDs, without a reason on its line, or without a matching restore later in the file, on a `// codeql[<id>]` comment without a query or a reason or that doesn't start its line (CodeQL applies it only then, to the next line), on every `lgtm` suppression comment (CodeQL still reads them, but only the codeql form is allowed), and on an `[assembly: SuppressMessage(...)]` without a `Target` (it would silence the rule in the whole project), in `src/`, `tests/`, `samples/` and `benchmarks/`.
* `check.py --full` fails on an unsuppressed CodeQL result; the edge tests (`tests/Scripts/edge-tests.sh`, section R) cover the step.
* `CheckPackageReferenceAllowList` in `src/Directory.Build.targets` fails the build of a `src/` project whose analyzer reference isn't build-only (`PrivateAssets="all"`) and named in `OpenUrzednikBuildOnlyPackageReferences`, so no package depends on an analyzer.
* `analyzer_globalconfig.py --check` (`build.yml` after the restore, `check.py`'s default tier) fails when `.globalconfig` doesn't list exactly the rules of the pinned analyzer versions; the edge tests (section S) cover the script and the step.
* The `reviewer` agent (`.claude/agents/reviewer.md`) treats a change to the gate's configuration (a rule turned off or an area exception in an `.editorconfig`, `.globalconfig` beyond what `analyzer_globalconfig.py` writes, `stylecop.json`, a query filter in `codeql-config.yml`, the RS0030 lists `BannedSymbols.Repository.txt` and `BannedSymbols.Time.txt`) as a change to the rule, which needs this record or the maintainer's approval, and flags such a line or a suppression whose stated reason isn't true for the code.

* After a merge into `develop`, each C# alert whose result carries a `// codeql[…]` comment is dismissed with the comment `Suppressed via SARIF` (`gh api "repos/milten89/OpenUrzednik.NET/code-scanning/alerts?state=dismissed"`).

## Pros and Cons of the Options

### Analyzers in the build for every rule they can check, the rest from CodeQL's CLI in `check.py --full`, one owner per rule

* Good, because most findings fail the build in seconds, and the rest fail `check.py --full` before a push.
* Good, because an opt-in configuration takes only the rules that catch defects, so the analyzers' style rules don't fight `.editorconfig`.
* Bad, because three more build-only packages need updates, and the opt-in list needs regenerating after each.

### Status quo: the analyzers as they were, CodeQL only on CI

* Good, because nothing changes.
* Bad, because CodeQL's findings arrive minutes after a push and need a second round, and analyzers and CodeQL report the same problem twice.

### More analyzer packages (Roslynator, Microsoft.VisualStudio.Threading.Analyzers, AsyncFixer, ErrorProne.NET) on top of the chosen ones

* Good, because more rules would run.
* Bad, because a probe of every CodeQL query and common defect showed each of their quality rules duplicating a rule already chosen (S1066, MA0155, CA2200, MA0027, CA2007); the rest are style (Roslynator) or advice for apps with a UI thread (VS Threading).

### CodeQL as a merge gate only: a required check that fails on an alert

* Good, because no local tool is needed.
* Bad, because the finding still arrives after a push, which is what this record removes.

## More Information

* The probe of the analyzers against CodeQL's queries and the classification of the alerts CodeQL raised before this record were done for PR #507.
* Sonar Source-Available License v1: <https://www.sonarsource.com/license/ssal/>.

### Corrections before release

* 2026-12-25 · #507 · `.globalconfig` is generated and checked by `.github/scripts/analyzer_globalconfig.py` (in the repository, with `--check` in `build.yml` and `check.py`) instead of a one-off script: a version update that adds rules now fails with their IDs. Its first run added 26 IDs the hand-generated file lacked: MA0216, from Meziantou's `roslyn5.9` assembly, which an SDK with Roslyn 5.9 or later loads, so there it kept its default severity, and 25 IDs that SonarAnalyzer.CSharp's assembly names but none of its C# analyzers reports (setting them to none changes nothing).
* 2026-12-25 · #507 · Review fixes: Sonar analyzes `tests/` as product code (`SonarProjectConfig.xml`), so its main-code rules no longer skip the test projects; the .NET Framework targets of `tests/` and `benchmarks/` run the .NET analyzers; `documentInterfaces` is false; CA1707, CA1062 and CA1054 are off only in the xUnit test projects; `cs/path-combine`, `cs/unmanaged-code`, `cs/call-to-unmanaged-code` and `cs/call-to-obsolete-method` run again, with a `// codeql[…]` comment at each result that is wrong for its code; `PragmaSuppressionTest` also checks those comments and assembly-level `SuppressMessage`; the local CodeQL step is SKIP only when the network is unreachable. Corrected: `src/` set only `AnalysisModePerformance` before this record, not `AnalysisMode` Recommended; the package guard is `CheckPackageReferenceAllowList`, not `package_guard.py`; the reviewer's duties are now in `reviewer.md`.
* 2026-12-25 · #507 · Second review: CA2007 and MA0191 are off only in the xUnit test projects, whose conventions their reasons name (TestCommon awaits with `ConfigureAwait(false)`); `PragmaSuppressionTest` reads suppression comments as CodeQL's `AlertSuppression.qll` does (codeql or lgtm with a query id anywhere in a comment line, any case, and the bare lgtm), fails every lgtm form and a codeql comment that doesn't start its line; the record says why calls to obsolete methods keep two owners.
* 2026-12-25 · #507 · Code scanning doesn't honour SARIF suppressions (seven alerts on #507 stayed open although CI's SARIF marked them suppressed), so the C# job of `codeql.yml` runs `advanced-security/dismiss-alerts` on `develop`; the record no longer implies that a `// codeql[…]` comment closes the alert by itself.
* 2026-12-25 · #507 · The maintainer banned `Path.Combine` in the whole repository: RS0030 runs in every project with `BannedSymbols.Repository.txt` (it ran only in `src/`), `cs/path-combine` stays on for the files exempt from RS0030, `benchmarks/Benchmarks.globalconfig` turns off CA1515 for the benchmarks project (the polyfill's C# 14 extension block compiles to public nested types that CA1515 reports without a source location, so the `[benchmarks/**.cs]` exception can't reach it), and every path is joined with `Path.Join` (polyfilled on .NET Framework and netstandard2.0); the hand-written joins (separator concatenation, the benchmarks' `PathUtil.Join`) and their `// codeql[cs/path-combine]` comments are gone.
* 2026-12-26 · #517 · The maintainer banned the clocks, timers and delays that bypass `TimeProvider` in `src/` and `tests/` (`BannedSymbols.Time.txt`; the clock properties moved there from `src/BannedSymbols.txt`), with `benchmarks/` as an area exception. A request's deadline from the client's options now runs on the client's `TimeProvider` (`RequestDeadline`); the `HttpClient.Timeout` fallback stays on the real clock, as `HttpClient` applies it.
* 2026-12-26 · #517 · The maintainer narrowed RS0030's exemption of `RestRequestExecutor.cs`: `src/.editorconfig` no longer exempts the whole file, and the one `HttpClient.SendAsync` call (ADR-0019) has a `#pragma warning disable RS0030` around it, so the time list and `Path.Combine` are checked in the rest of the file.
* 2026-12-26 · #517 · The maintainer extended the time list to `new PeriodicTimer(TimeSpan)` and the timeout overloads of waits that have no `TimeProvider` form; the flat-file store tests wait for a signal where the store sends one, and poll through one suppressed `SpinWait.SpinUntil` where it doesn't.
* 2026-12-26 · #285 · Citations of ADR-0002 and ADR-0021 point to [ADR-0031](0031-result-pattern-and-error-details-without-the-obsolete-http-members.md), which supersedes both and restates their rules; no rule changes.
* 2026-12-29 · #487 · The maintainer extended the time list to `BlockingCollection<T>`'s timeout overloads (`TryTake`, `TryAdd`, `TryTakeFromAny` and `TryAddToAny` with an `int` or `TimeSpan` timeout, the `int` form also with a `CancellationToken`): a wait on the collection takes no timeout and gets its deadline from a cancellation token on a `TimeProvider`, as the other waits do. The forms with no timeout (`Take`, `Add`, `GetConsumingEnumerable`, each with a token, and `TryTake` or `TryAdd` with none) stay allowed.
* 2026-12-30 · #613 · The maintainer extended the time list to WireMock.Net's response delays (`WithDelay`, `WithRandomDelay`, `AddGlobalProcessingDelay`, the `GlobalProcessingDelay` setting, the delays of `Response`, of the admin `ResponseModel` and of its `ResponseModelBuilder` (the generated `int?` and `Func<int?>` overloads too), and the WireMock.org mapping model's `FixedDelayMilliseconds` and `DelayDistribution`), which only the integration tests resolve: a timeout or cancel test holds the response with `HeldResponse` instead of a real-clock delay, and a hang guard replaces a server's real delay among the reasons for `TimeProvider.System`.
* 2026-12-31 · #580 · The maintainer extended the time list to every remaining timeout wait without a `TimeProvider`, as #517 did for `Monitor.TryEnter` and `Thread.Join`: the static `WaitHandle.WaitAny`, `WaitAll` and `SignalAndWait` with an `int` or `TimeSpan` timeout (also with `exitContext`), `CountdownEvent.Wait` and `Barrier.SignalAndWait` with an `int` or `TimeSpan` timeout, with or without a `CancellationToken`, `ReaderWriterLockSlim`'s `TryEnterReadLock`, `TryEnterWriteLock` and `TryEnterUpgradeableReadLock` with an `int` or `TimeSpan` timeout, and `SpinLock.TryEnter` with an `int` or `TimeSpan` timeout. Where a form without the timeout takes the deadline from a `TimeProvider`, the code uses it (`CountdownEvent.Wait(CancellationToken)`, `Barrier.SignalAndWait(CancellationToken)`, `WaitAny` with the cancellation token's `WaitHandle` among the handles); where none does (`WaitAll`, whose handles can't include the token without waiting for the cancellation too, `SignalAndWait`, and the lock entries, which take no token), the code waits without a timeout or suppresses RS0030 at the place with its reason. `ReaderWriterLockSlim`'s zero timeout, its only non-blocking try, is banned with the rest.
