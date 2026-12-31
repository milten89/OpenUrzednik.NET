---
name: stryker
description: Run, read and fix Stryker.NET mutation tests in OpenUrzednik.NET - the shards and their gate (tests/Mutation, ADR-0028), scoped runs of one file, reading mutation-report.json, triaging survivors, NoCoverage and equivalent mutants, freeing compile-error collateral (mutants Stryker discards next to a CompileError), // Stryker disable comments, Stryker configs and shards, and known Stryker.NET 5 / MTP bugs. Use whenever a mutation shard fails, a report lists survivors or compile errors, code in a strict file changes, a Stryker config, shard or the mutation workflow is edited, or Stryker.NET's version changes and its known issues need updating.
argument-hint: "[shard | src file | path to mutation-report.json]"
---

# Mutation testing with Stryker.NET

[ADR-0028](../../../docs/adr/0028-mutation-testing-in-shards-of-at-most-10-minutes.md) is binding; this skill is the working manual. Stryker.NET is a local tool pinned to **5.2.0** (`.config/dotnet-tools.json`, `rollForward: false`). Facts about Stryker cite the 5.2.0 source (tag `dotnet-stryker@5.2.0`, commit `66294b6`; short paths such as `Compiling/…` are under `src/Stryker.Core/Stryker.Core/`, other projects' paths start with the project folder), its docs, or an issue (`sn#N` = stryker-mutator/stryker-net#N).

Read a reference file only when its case comes up:

| File | When |
|---|---|
| [references/known-issues.md](references/known-issues.md) | a shard misbehaves, before blaming the code |
| [references/debugging.md](references/debugging.md) | you need Stryker's logs, the injected code, or how CLI options override the config |
| [references/compile-errors.md](references/compile-errors.md) | a CompileError matches no shape in section 5, or a disable comment targets an uncompilable mutant |
| [references/setup.md](references/setup.md) | you edit a config, a shard, the workflow or a test-only host, add a provider, or need a mutator name |
| [references/updating-known-issues.md](references/updating-known-issues.md) | Stryker.NET's version changes, a symptom isn't in known-issues.md, or you're asked to update it |

## 1. Run

```bash
dotnet tool restore                          # once per clone
uv run tests/Mutation/run.py --list          # shard names
uv run tests/Mutation/run.py nbp             # one shard (several: nbp core)
uv run tests/Mutation/run.py --all
uv run tests/Mutation/run.py --changed-since origin/develop --all   # only the shards the branch's committed changes affect, as CI on a PR into develop
```

| Shard | Workdir (project mutated) | Strict globs (`tests/Mutation/shards.json`) |
|---|---|---|
| `identifiers` | `tests/OpenUrzednik.Identifiers.TestHost` | `src/Identifiers/**`, `src/Privacy/**` |
| `identifiers-netstandard` | `tests/OpenUrzednik.Identifiers.NetStandardBranch.TestHost` (no `NET` symbol) | the same, all of it again, built with the netstandard2.0 branches |
| `dates` | `tests/OpenUrzednik.Dates.TestHost` | `src/Dates/*.cs` (the polyfills aren't mutated) |
| `nbp` | `src/OpenUrzednik.Nbp` | validation, URL builders, extensions, models, payload, pipeline, options, `NbpDateOnlyExtensions.cs` |
| `mf-white-list` | `src/OpenUrzednik.MF.WhiteList` | options, validator, the public models in the project root (`Subject*`, `VatStatus*`, `BatchSearch*`, `AccountCheckResult`), `Common/**`, `Search/**`, `Check/**`, `Status/**`, `Validation/**`, the `WhiteList…Error` types, `WhiteListDateOnlyExtensions.cs`, `WhiteListRetry.cs` (shared source excluded) |
| `http` | `tests/OpenUrzednik.Http.TestHost` | `src/Http/Infrastructure/**` |
| `http-netstandard` | `tests/OpenUrzednik.Http.NetStandardBranch.TestHost` (no `NET` symbol) | the same, all of it again, built with the netstandard2.0 branches |
| `http-di` | `tests/OpenUrzednik.Http.DependencyInjection.TestHost` | `src/Http/DependencyInjection/**` |
| `core` | `src/OpenUrzednik.Core` | results, `Errors/`, `Exceptions/`, `Validation/` |
| `transport-http` | `src/OpenUrzednik.Transport.Http` | the whole package (CI runs it on the `core` runner) |
| `mf-white-list-flat-file` | `src/OpenUrzednik.MF.WhiteList.FlatFile` | the root files except the verifier, the stores, the hash types and the download client, `Common/**`, `Validation/**` (the config excludes `Archive/`, `Binary/`, `Json/`, `Checks/`, `Stores/`, those root files and the shared source) |
| `mf-white-list-flat-file-archive`, `-archive-headers`, `-archive-pipeline`, `-chunk-pipeline`, `-binary`, `-binary-validator`, `-binary-damaged`, `-binary-writer`, `-json`, `-json-tokenizer`, `-checks`, `-sha512`, `-multi-buffer`, `-hash`, `-day-directory`, `-day-opening`, `-disk-store`, `-lookups`, `-memory-store`, `-mapped-lookups`, `-random-access`, `-download-client`, `-cold-cache`, `-refresh`, `-refresh-restore`, `-refresh-stores` | the same | `Archive/**` but the header files of the layout check and the pipelined decode and its block pipeline; `Archive/PackedFileList.cs` with `Archive/SevenZipFileList.cs`, `Archive/SevenZipPackedHeader.cs` and `Archive/SevenZipStartHeader.cs` (#576); `Archive/ArchiveDecoder.Pipelined.cs` alone, and `Archive/ChunkPipeline.cs` with `Archive/PipelineReadStream.cs` (#487); `Binary/**` but the validator and the writer; `Binary/BinaryDayValidator.cs` alone, its check of a file with damaged blocks, the partial file `Binary/BinaryDayValidator.Damaged.cs`, alone (#553) and `Binary/BinaryDayWriter.cs` alone (#555); `Json/**` but the tokenizer; `Json/JsonTokenizer.cs` alone (#483); `Checks/**` with the verifier and its result except the SHA-512 files; `Checks/FusedSha512.cs` alone (the managed SHA-512, whose 5,000-round chains every mutant reruns); `Checks/MultiBufferSha512.cs` with `Checks/Sha512Lanes.cs` (the multi-buffer SHA-512, #478); `WhiteListFlatFileHash.cs` with `WhiteListFlatFileHashReader.cs` (#490); `Stores/DayDirectory.cs`; its opening path, the partial file `Stores/DayDirectory.Opening.cs` (#573); the disk store (`Stores/DayLease.cs`, `WhiteListFlatFileDiskStore*.cs`); the lookups' shared code (`Stores/DayLookup.cs`, `Stores/InterpolationSearch.cs`) with `WhiteListFlatFileDayInfo` and `WhiteListFlatFileMatch`; the memory store with its lookup (`WhiteListFlatFileMemoryStore.cs`, `Stores/ArrayDayLookup.cs`, #553); the memory-mapped file lookup (`Stores/BlockChecks.cs`, `Stores/FileDayLookup.cs`, `Stores/MappedDayLookup.cs`, `Stores/MappedView.cs`); the positioned-read file lookup (`Stores/PositionedFile.cs`, `Stores/RandomAccessDayLookup.cs`, #480); the download client (`WhiteListFlatFileDownloadClient.cs`, #553); the cold cache (`Formats/**`, `WhiteListFlatFile*ArchiveFormat.cs`, `WhiteListFlatFileDiskArchiveStore*.cs`, `WhiteListFlatFile*Retention*.cs`); the refresher (`WhiteListFlatFileRefresher.cs`; its result types stay in the main shard); its restore and import, the partial file `WhiteListFlatFileRefresher.Restore.cs`, and its saves and limits, the partial file `WhiteListFlatFileRefresher.Stores.cs` (#604): one area each (ADR-0028's time budget). Each of them and the main shard runs only the test folders or classes that kill its mutants (`test-case-filter`, [setup.md](references/setup.md#configs)) |
| `di`, `mf-white-list-di`, `logging` | the package's `src/` folder | the whole package |
| `diagnostics` | `src/OpenUrzednik.Diagnostics` | none (ratchet only) |

- Output: `artifacts/mutation/<shard>/reports/mutation-report.{json,html,md}`, plus `artifacts/mutation/summary.md` (git-ignored). Locally `run.py` prints one line per shard start and end and writes Stryker's console output to `artifacts/mutation/<shard>/stryker.log`, the run's state to `artifacts/mutation/status.json` and each shard's last duration (its ETA) to `artifacts/mutation/durations.json`; in GitHub Actions or with `--verbose` Stryker's output streams as before. A changed C# file whose code didn't change (comments, XML docs, whitespace) selects no shard, and a test file in a namespace folder selects only the shards whose `test-case-filter` can run its tests ([setup.md](references/setup.md#ci)). `run.py` deletes the old `reports/` first, so a failed run never leaves a stale report behind.
- Exit codes of `run.py`: 0 every shard passed, 1 a gate failed, 2 a shard couldn't run, has no report, tested no mutant, or has a strict glob matching no file.
- Time: each Linux CI shard job (the ones PRs wait on) aims at 5 minutes including setup and never takes more than 10 (ADR-0028; the weekly Windows leg is exempt and only times out after 30 minutes); split a shard along its folders rather than exceed it ([setup.md](references/setup.md)). Locally of the same order (single-threaded, `concurrency: 1`).
- **Never run two Stryker runs, or Stryker and `dotnet build`/`test`, at the same time in one checkout.** They share `obj/` and `bin/`; corrupted `obj/` has been seen here. For parallel work use a separate `git worktree`. `run.py` also gives each shard its own `TEMP`: before 5.1.0 the MTP runner passed the active mutant through a temp file without a run identity (sn#3818). 5.1.0 adds one (`stryker-mutant-{pid}-{id}-{nonce}.txt`, `Stryker.TestRunner.MicrosoftTestPlatform/MicrosoftTestingPlatformRunner.cs:92-93`), so the separate `TEMP` stays only until a run shows it can go, in its own PR.

### Scoped run (one file, fast loop)

`uv run tests/Mutation/scoped.py <shard> <file>…` (or `--changed-since origin/develop`: every shard that mutates a changed C# file under `src/`) does this for you: it passes `-m` for each file with the config's exclusions, writes `artifacts/mutation/scoped/<shard>/` (the report before it kept as `previous-mutation-report.json`), prints each undetected mutant, and runs one scoped run at a time on the machine (a lock in the git common directory, which every worktree shares; the `mutation-tester` agent's step, #571). By hand, run Stryker from the shard's workdir with the shard's config and an output folder outside the repo (the scratchpad):

```bash
cd src/OpenUrzednik.Nbp
OPEN_URZEDNIK_MUTATION_RUN=true TEMP=<scratch>/tmp TMP=<scratch>/tmp TMPDIR=<scratch>/tmp dotnet stryker --config-file ../../tests/Mutation/stryker-nbp.json \
  -m "**/NbpOptions.cs" --output <scratch>/nbp-options -r json --verbosity warning --skip-version-check
uv run ../../.claude/skills/stryker/references/mutants.py list <scratch>/nbp-options/reports/mutation-report.json
```

`OPEN_URZEDNIK_MUTATION_RUN=true` keeps the hang-dump extension out of the builds Stryker starts, as `run.py` and `scoped.py` do (`run.stryker_env`): on Linux, with it and a deep `TMPDIR`, every test app throws at startup ([known-issues.md](references/known-issues.md), #586). One file of the core shard took 41 s this way (2026-11-07); other files' mutants show as `Ignored` (`Removed by mutate filter`), and compile-error collateral is the same as in a full run.

- A CLI option **replaces** the config's value. With `-m` the config's exclusions are gone, so keep the pattern narrow or repeat them; once you pass one `-r`, pass `-r json` too, or the JSON report isn't written. Details: [debugging.md](references/debugging.md).
- A scoped run is for iterating. The gate is `run.py` on the whole shard, which CI runs after the push (`.claude/rules/testing.md`).
- Agent-friendly flags, adapted from Stryker's own `run-stryker` skill (see the end): `--verbosity warning` (also hides the banner), `--skip-version-check`, `-r json`. Its other suggestion, `-r cleartext`, prints a row for every file of the project, excluded ones included: skip it and read the JSON.

## 2. The gate

`run.py` reads each shard's JSON report and fails it when Stryker exits non-zero, when **no mutant was tested** (Stryker exits 0 when it can't compute a score, PR sn#3672), when a strict glob matches no file, when a mutant in a strict file is **Survived or NoCoverage**, or when the score is below the shard's `break`. Score = (Killed + Timeout) / (Killed + Timeout + Survived + NoCoverage); CompileError, RuntimeError and Ignored don't count (`Mutants/Mutant.cs:26`). Today every shard has `break: 100`.

- **Strict** files: code whose broken behaviour would harm users (ADR-0028 lists them). No undetected mutant may stay. **Ratchet** code: its `break` is the floor of its last score, raised when tests improve, until it turns strict.
- CI runs it as the check `mutation` on PRs into `main` and `release/*.x` (required there once the `release-mutation` ruleset exists) and weekly on `develop`, and on PRs into `develop` only the shards the PR affects (required there through the `develop-mutation` ruleset); before the PR, the `mutation-tester` agent's scoped run kills what the changed files' tests miss. The weekly and manual runs also run the flat-file shards on Windows (`shard-windows`, #503), not as a required check; a mutant only one system detects: section 4, item 6. Triggers, artifacts and the shared config settings: [setup.md](references/setup.md).

## 3. Read the report

`mutation-report.json` follows the mutation-testing-report-schema (`schemaVersion` 2): `files.<path>.mutants[]` with `id`, `mutatorName`, `replacement`, `location`, `status`, `statusReason`, `coveredBy`, `killedBy` (test ids), and `testFiles.<path>.tests[]` mapping ids to test names. File keys are absolute paths (sn#3725); `mutants.py` makes them relative to the repository root (from the first `src/` or `tests/` segment), so reports from a worktree or a CI artifact compare.

| Status | Meaning | Gate |
|---|---|---|
| `Killed` | a test failed with the mutant active | detected |
| `Timeout` | the run exceeded its time limit (e.g. a removed `i++`) | detected |
| `Survived` | covering tests ran and passed | undetected: fails a strict file |
| `NoCoverage` | no test executes the mutant | undetected: fails a strict file |
| `CompileError` | never tested: `Mutant caused compile errors` (rolled back, section 5) or `Could not be injected in code.` | not counted, invisible to the gate |
| `RuntimeError` | the test run itself crashed | not counted |
| `Ignored` | filtered: `statusReason` says by what (`Removed by method filter`, `Removed by block already covered filter`, the reason of a `// Stryker disable` comment) | not counted |

Use the bundled script (stdlib only) instead of ad-hoc parsing:

```bash
S=.claude/skills/stryker/references/mutants.py
uv run $S list artifacts/mutation/nbp/reports/mutation-report.json                # non-killed, non-ignored, per file
uv run $S list <report> --file NbpOptions --tests --all                            # every mutant of a file, with killing/covering tests
uv run $S diff <before.json> <after.json> [--file X] [--ignore-lines]              # status changes by file, line, mutator, replacement
```

Keep the "before" report: copy `artifacts/mutation/<shard>/reports/mutation-report.json` to the scratchpad before rerunning, because `run.py` deletes it. Mutant ids change between runs; the diff matches mutants by content. The HTML report shows the same data with the source.

## 4. Triage each undetected mutant

Work file by file from `mutants.py list`. For each Survived or NoCoverage mutant (and each CompileError, section 5), decide:

1. **Missing test** (the usual case). If the shard's config has a `test-case-filter`, first check whether a test outside it kills the mutant: a scoped run with a copy of the config without the filter, then `--tests`. If one does, move that test into a folder the filter runs, or add its folder to the filter ([setup.md](references/setup.md#configs)). Write a test that fails with the mutant: follow the testing conventions in `.claude/rules/testing.md` (names and files as `TestConventionsTest` checks them, deterministic data, `StubHttpMessageHandler`). Rerun a scoped run and check with `--tests` that the new test is in `killedBy`. NoCoverage means no test reaches the line at all; check first that the code is reachable on `net10.0`.
2. **Equivalent mutant** (no observable change, e.g. a performance-only path or a cache). Prefer **rewriting the code so the mutant doesn't exist**, at the same cost: PR #240 changed `end < 0` after `IndexOf` to `end == -1`, removing the equivalent `<= 0` mutant without hiding the killable `> 0`. Add a short comment citing ADR-0028 so the code doesn't drift back.
3. Only when no such rewrite exists: `// Stryker disable once <Mutator> : <reason>` on the line before the narrowest statement (mutator names: [setup.md](references/setup.md)). Rules (ADR-0028, and the `reviewer` agent checks them):
   - Only for an equivalent mutant or one Stryker can't activate (item 5), never for a missing test.
   - It covers every mutant of the listed kinds in the **whole following statement** (a block statement included). After adding it, diff the reports: only the intended mutants may turn `Ignored`; a killed one turning `Ignored` means the comment hides a test.
4. **Timeout** counts as detected. Before 5.2.0 the MTP runner produced false timeouts (sn#3956, sn#3915); 5.2.0 fixes both causes (each test's own duration, no contention in `IsActive`), so they should be rare, but keep checking until runs show it. A loop that no longer ends (a removed `i++`) is a real one; for any other Timeout in strict code, make the change by hand and check that a test fails, or add one.
5. **Static initializers**: the MTP runner reuses one test host across mutants, so a static field initializer's mutant is usually never activated and survives (sn#3897). Check by hand that breaking it fails tests, then disable it with that reason (`NbpConnection.Profile` in `src/OpenUrzednik.Nbp/Common/NbpConnection.cs`).
6. **Detected on one system only** (the Windows leg's report against the Linux shard's, or a local Windows run against CI; usually file-system behaviour: Windows refuses to delete or rename a file opened with `FileShare.None`, refuses a writer to a file opened without write sharing, and keeps a mapped file locked). Every mutant must be detected on Linux and on Windows (#503). A `// Stryker disable` comment acts on every system, so it is never the fix, and such a mutant isn't equivalent (item 2: the other system observes it). A test that only one system runs (`Assert.SkipWhen(MappedFiles.RefusesWriters, …)`) counts only there: the mutant needs a killer that runs on the other system too. Either:
   - Write a test that both systems run and that detects it on both: make the platform's difference irrelevant to what the test observes, through an internal test seam where the production call would hide it (a `Func<…>` parameter of an internal overload, the production overload passing the real call; never public API). #502's `delete = false;` → `true` mutant tried to delete a writer's file that Windows kept open with `FileShare.None`, so the delete failed quietly there; the test opens the file with `FileShare.Delete` through the writer's create seam, so the attempted delete shows on Windows too (`BinaryDayWriterTest.Ctor_Started_DoesNotDeleteTheFile`). In #503 the end-of-file path of `PositionedFile.ReadExactly` survived on Windows, where the tests that shrink the open file skipped; `PositionedFile.Open` takes the open function, and the test opens the file sharing writes, so it shrinks on both systems (`PositionedFileTest.ReadExactly_FileShorterThanItWasOpened_ThrowsEndOfStreamException`).
   - Or change the code so the mutant can't exist (item 2), at the same cost.
   - A test of a state the system can't produce at all (another writer to a file opened without write sharing) skips there with its reason; the code it covers still needs its mutants detected there (testing.md).

Report the before/after counts per shard in the PR, as PRs #237, #240 and #247 do.

## 5. Compile-error collateral (the main pitfall)

`StrictFilesTest` (`tests/OpenUrzednik.Architecture.Tests`) fails when a file on a strict list declares a pattern variable or an `out` variable inside an `&&`, `||` or ternary condition (the first two shapes below). A declaration in a plain `if (o is string s)` or in its own statement passes.

Stryker compiles all mutants together. When that fails, it rolls back the mutant **enclosing** each compiler error, even if that one compiles fine, or, finding none, every mutant of the method or file (Safe Mode); all of them become `CompileError` ([compile-errors.md](references/compile-errors.md)). So one uncompilable mutant can silently remove compilable, killable neighbours from testing, and the gate can't see it. Shapes found here and their fixes (PRs #237, #247):

| Shape | Uncompilable mutant | Fix used |
|---|---|---|
| Pattern variable `x is { } y`, `value is int code` | Equality `is not` leaves `y` unassigned where it is used (CS0165); for `{ } y` the ternary also declares `y` twice (CS0128, sn#3597). The mutant around the use (`y + 1` → `y - 1`) is blamed. | `HasValue` + `GetValueOrDefault()` for nullable structs; a local + `is not null` for references |
| Declaration inside a condition (`is { } errors ? … : …`, `TryGet(out var x) ? …`) | Conditional `true`/`false`, Logical, Negate remove or re-scope the declaration | Declare the local (or call `TryGet…`) in its own statement first |
| `list.Count` property (`IReadOnlyList<T>`) | Linq `Count` → `Sum` on a property: a method group (CS0019/CS0173); the comparison around it is blamed | Fixed in 5.2.0 (sn#2762, PR #4007: only invocations are mutated). Use the property directly; the locals that worked around it were removed in #391 (Core and White List), after 5.2.0 runs of the `core` and `mf-white-list` shards with no CompileError at the comparisons. A `count` local that only hoists a loop bound is fine |
| `StringBuilder.Append(...)` | Linq `Append` → `Prepend` (no such method) | Leave it: it blames nothing else |
| `string.Create(provider, $"…")` | Before 5.2.0: String `$""` as `IsActive(n) ? $"" : $"…"` lost the `ref` handler conversion (CS1620) | Fixed in 5.2.0 (sn#3984, PR #4046): the mutant wraps the whole call and is tested; `OpenUrzednikValidationException.cs` gets a tested mutant in the `core` shard |

How to tell genuine from collateral: for each CompileError ask **"would this mutant compile on its own?"** If yes (`errors.Count != 1`, `!=` → `==`, a removed statement), it is collateral; find the uncompilable mutant at or inside the same expression or statement (`mutants.py list --file X --all`, then `--diag --verbosity trace` if unclear) and restructure that code. The remaining CompileErrors must be genuinely uncompilable and must not wrap anything; state that in the PR.

Configuration (`ignore-mutations`, `ignore-methods`) can't free collateral; only a `// Stryker disable` comment acts before compilation. Prefer the code rewrite. A comment is allowed only under ADR-0028's second reason, a mutant Stryker can't activate: its reason must say the mutant can't compile, and the report diff must show that it hides no mutant a test kills.

## 6. MTP and xUnit v3 specifics

- `test-runner: mtp` is required (VSTest can't run xUnit v3) and is a preview: if a Stryker bug fails a shard, rerun it, and if it persists, fix or pin the tool before releasing. `concurrency: 1` stays until sn#3897 ships (sn#3832: parallel runs under-report kills; not in 5.2.0).
- Only `net10.0` is mutated; Stryker can't run the net472 tests (MTP: sn#3421; VSTest with xUnit v3 activates no mutant, sn#3920). The netstandard2.0 branches of shared source are mutated anyway: the `-netstandard` hosts compile them on net10.0 without the `NET` symbol ([setup.md](references/setup.md), ADR-0028). A test there runs on .NET's runtime, so a branch only .NET Framework reaches (`HttpContentJson`'s `null` content) needs a direct test. `Polyfills/` isn't mutated; the net472 test jobs run the real netstandard2.0 build.
- Stryker 5 needs the .NET 10 runtime, and restore needs the newest 10.0 SDK (the `global.json` pin). Restore the solution before running: without restored packages Stryker's design-time build drops test projects silently (fewer tests, false NoCoverage). CI does this.
- A run that tested nothing exits 0 (in a shallow clone, Nerdbank.GitVersioning makes every mutant a RuntimeError); check the summary, not only the exit code, when running Stryker by hand. Keep the test suite green: under MTP one failing test aborts the run.

Every other known bug, with its state in 5.2.0 and the workaround used here: [references/known-issues.md](references/known-issues.md). Check it before blaming the code, and add to it when you find a new one.

## 7. Keep the known issues current

Update [references/known-issues.md](references/known-issues.md) when Stryker.NET changes version (in that PR, before it is merged), when a shard misbehaves with a symptom it doesn't list, or on request. Follow [references/updating-known-issues.md](references/updating-known-issues.md); never post upstream yourself.

---

License: MIT ([LICENSE](LICENSE)); copy and adapt it freely. Option advice in section 1 is adapted from Stryker.NET's `run-stryker` agent skill (`.github/skills/run-stryker/SKILL.md`, stryker-mutator/stryker-net at `dotnet-stryker@5.2.0`, commit 66294b6cc0c2e924fa03e974d62c09b9ed82c6da; unchanged since 5.0.0), Apache License 2.0; see the notice in [LICENSE](LICENSE).
