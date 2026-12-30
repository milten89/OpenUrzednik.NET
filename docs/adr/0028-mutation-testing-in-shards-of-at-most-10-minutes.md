---
status: accepted
date: 2026-12-20
confidence: medium
decision-makers: milten89
---

# 0028. Mutation testing as a required check before every release, on every target branch, in shards of at most 10 minutes

## Context and Problem Statement

This record supersedes [ADR-0020](0020-mutation-testing-of-every-target-branch.md). It keeps its decision (Stryker.NET as a required check before every release and on the PRs into `develop` its change affects, a weekly run, strict and ratchet shards, every target branch mutated) and changes one rule: a project under test may have several shards, split along its folders (and by file only where one file's mutants need a shard of their own), so that no CI shard job that a PR waits on takes longer than 10 minutes.

Stryker.NET mutates one target framework per run, `net10.0`, and it can't run our net472 tests: its Microsoft Testing Platform runner fails on .NET Framework test projects (stryker-net #3421, fix in PR #3854, not released), and its VSTest runner never activates mutants with xUnit v3 tests (stryker-net #3920, #3117; checked in #251). So ADR-0020 mutates the netstandard2.0 branches (`#if NET` … `#else`) through test-only hosts built without the `NET` symbol; three of those branches are separate copies of strict, privacy-relevant logic (the masking loop of `SensitiveValue.Mask`, the normalising loop of `IdentifierNormalizer` and the digit check of `IdentifierValidator`). That part stands.

ADR-0020 gave each project under test one shard and put several shards on one runner. The flat-file package outgrew that: its shard took 17 minutes, the `mf-white-list` runner that also ran the provider and its DI package took 21 to 22 minutes, and the `http` runner (the shared HTTP layer twice, once per target branch) 11 minutes. Stryker.NET runs single-threaded here (`concurrency: 1`, stryker-net #3832), so a slow shard can only be made faster by running parts of it on other runners. Every PR that touches the flat file waited for the longest job, and the package is still growing. How do we keep every shard job short without mutating less?

## Decision Drivers

* Every release (and hotfix, and backport to a support branch) is checked, without relying on someone remembering to run it.
* An occasional check on `develop` catches erosion between releases.
* The scope follows risk to users, not today's test strength: all production code, on every branch a target compiles, minus mutants that can't harm anyone.
* Fast enough for a release PR and for a PR into `develop`: each CI shard job aims at 5 minutes and never takes more than 10.
* A gap shows up in the PR that causes it, not weeks later in the weekly run or on the release PR.
* A shard's scope stays easy to read: a reader can tell from a folder which shard mutates a file.
* No change to the published packages.

## Considered Options

For the gate (unchanged from ADR-0020):

* Stryker.NET on every release PR as a required check, plus a weekly run
* Stryker.NET as a report only (weekly or on demand), no gate
* Stryker.NET on every PR into `develop`, only the shards its change affects
* Stryker.NET on every PR into `develop`, every shard
* No mutation testing; keep hand-made mutation checks in PRs

For the branches only netstandard2.0 compiles (unchanged from ADR-0020):

* Test-only hosts that compile the code on net10.0 without the `NET` symbol
* A net472 shard on Stryker's VSTest runner
* Wait for a .NET Framework-capable MTP runner (stryker-net PR #3854)
* Don't mutate them

For how the work is cut into CI jobs:

* Several shards per project, split along folders, each job at most 10 minutes
* One shard per project, several shards per runner (ADR-0020)
* Several shards per project, split by balanced file lists
* Raise Stryker's `concurrency`

## Decision Outcome

Chosen options: "Stryker.NET on every release PR as a required check, plus a weekly run", because it checks every release automatically; "Stryker.NET on every PR into `develop`, only the shards its change affects", because a gap then shows up in the PR that causes it while a PR that touches no shard's code doesn't wait; "Test-only hosts that compile the code on net10.0 without the `NET` symbol", because it is the only way that works with Stryker.NET 5 and xUnit v3 today; and "Several shards per project, split along folders, each job at most 10 minutes", because it keeps every job short with the runner that works today, and a folder is a boundary a reader can see.

* **Tool:** [Stryker.NET](https://stryker-mutator.io/docs/stryker-net/introduction/) as a local tool (`.config/dotnet-tools.json`), with the Microsoft Testing Platform runner (`test-runner: mtp`): its VSTest runner can't run xUnit v3 tests. One target framework per run, `net10.0`. `concurrency: 1` while the MTP runner under-reports kills in parallel sessions (stryker-net #3832).
* **Shards:** `tests/Mutation/shards.json` lists the shards, each with its Stryker config (`tests/Mutation/stryker-<shard>.json`). The workflow runs them on parallel runners. Shared source that only a test project compiles (`src/Identifiers`, `src/Privacy`, `src/Dates`, `src/Http`) is compiled into test-only host libraries in `tests/`, because Stryker never mutates a test project's own files. A new provider adds its shards (`/new-provider`).
* **Time budget:** each CI shard job (one runner, `mutation.yml`) that a PR waits on, the Linux `shard` jobs, aims at 5 minutes, setup included, and never takes more than 10 (the Windows leg is exempt, below). A project starts with one shard. When its job would take longer than 10 minutes, the project is split into several shards, never along file lists balanced by hand:
  * by default along its folders: a folder is one shard, together with the files in the project root of the public types built only on it (the verifier next to `Checks/`, the stores next to `Stores/`);
  * by file only where a folder's shard would still exceed the budget: a single file, or a file and the one helper only it uses, gets its own shard when its mutants alone take so much of the budget that any shard that also held other files would exceed it (in the flat-file package, mutants that hang until Stryker's timeout); the folder's other files stay grouped by the public type that uses them. A class whose own mutants take that much is split into partial files (`partial class`) along a path through it, and each of them counts as a file here: the path's members move unchanged into a file of their own, and a member that later joins the path goes into that file (`Stores/DayDirectory.Opening.cs`, the opening path of `Stores/DayDirectory.cs`);
  * the shards' `mutate` globs don't overlap, so no mutant runs twice;
  * their strict globs together cover what the single shard's covered, so no file loses its gate;
  * each shard of a split project gets its own runner, or shares one with small shards while the job stays within the budget;
  * a shard may set `test-case-filter` to run only the test folders that can kill its mutants, when other test folders reach its code only through their fixtures. A filter can only lose kills, never hide a survivor: a mutant that only an excluded test kills shows as Survived or NoCoverage, so it fails a strict file or lowers the score. A PR that adds or narrows a filter compares the filtered run with an unfiltered one (`mutants.py diff`, `/stryker`), and both must detect the same mutants. A filter also helps a shard whose time goes to mutants that hang until the timeout, through a shorter coverage run (Stryker measures only the tests the filter keeps), but it changes Stryker's time limit for each mutant, which follows the tests' measured durations: a mutant that a test kills only after a long wait can turn from Killed into Timeout, still detected but costing the limit and a restart of the test host. The PR checks the diff for such changes too and makes that test fail at once.

  A runner runs several small shards when together they stay within the budget. The shard list and the runners are in `shards.json` and `mutation.yml`, and the `/stryker` skill describes them and their test filters; today the flat-file package has twenty-one shards (`Archive/`, `Binary/`, `Json/` and `Checks/`; the pipelined decode `Archive/ArchiveDecoder.Pipelined.cs`, and its block pipeline `Archive/ChunkPipeline.cs` with `Archive/PipelineReadStream.cs`; the binary day file's validator `Binary/BinaryDayValidator.cs` and its writer `Binary/BinaryDayWriter.cs`, one each; the JSON tokenizer `Json/JsonTokenizer.cs`; the managed SHA-512 `Checks/FusedSha512.cs`; the multi-buffer SHA-512 `Checks/MultiBufferSha512.cs` with `Checks/Sha512Lanes.cs`; six for `Stores/` and the stores in the project root: `DayDirectory.cs`, its opening path `DayDirectory.Opening.cs`, `MappedDayLookup.cs` with `MappedView.cs`, `RandomAccessDayLookup.cs` with `PositionedFile.cs`, the disk store, the in-memory lookups; `WhiteListFlatFileHash.cs` with `WhiteListFlatFileHashReader.cs`; the cold cache's archive formats, disk archive store and retention policy (`-cold-cache`); the refresher (`-refresh`); and the rest), and the HTTP layer's two target-branch shards run on separate runners.
* **Every target branch:** code that only some targets compile (`#if NET` … `#else`) is mutated on each branch where a test-only host can compile and run it. For the netstandard2.0 branches, a host sets `DisableImplicitFrameworkDefines` (no `NET` symbol) and compiles the source on `net10.0`; a test project links the existing tests and sets the same property, so the tests' own `#if NET` expectations match. Its shard is strict like the default one and mutates the whole source again (built this way, not only the `#else` branches), on the same runner as the default shard or on its own, as the time budget allows. Providers still never mutate shared source ([ADR-0019](0019-shared-http-layer-tested-through-test-host.md) stands): the `-netstandard` host is a second build of it, not a provider's copy. Today: `identifiers-netstandard` (`tests/OpenUrzednik.Identifiers.NetStandardBranch.TestHost`) and `http-netstandard` (`tests/OpenUrzednik.Http.NetStandardBranch.TestHost`). Limits:
  * The branch is compiled against the net10.0 class library, so the shard checks its logic, not .NET Framework's runtime behaviour; the net472 test jobs still run the real thing. A branch that the net10.0 runtime never reaches gets a test that reaches it directly (`HttpContentJson`'s `null` content, which only .NET Framework produces), not a disable comment.
  * Code in a netstandard2.0 branch avoids the shapes whose mutants can't compile (pattern variables, declarations inside a condition), as the default branch does.
  * Polyfills that give netstandard2.0 a member .NET has are not reached: on net10.0 the real member wins. They stay excluded (`Polyfills/`) until a .NET Framework runner works.
  * A provider's own netstandard2.0 branches get a host when they produce mutants. NBP's don't today: a spike in #251 compiled the whole provider this way (with `DateOnly` as the `DateTime` alias) and found one mutant on a netstandard2.0-only line, in `DateOnlyPolyfills.DayNumber`, killed; not worth a shard.
* **Scope:** all production code, on every branch as above, except low-value mutants: log calls (message text and properties aren't contract, ADR-0025 and ADR-0011), mutants inside exception constructor calls (`*Exception.ctor`; a rule that matters, such as which constructor gets the inner exception, goes in a statement outside the call), `Polyfills/` and `Dto/`, and mutants marked `// Stryker disable once <Mutator> : <reason>` because they're equivalent (performance-only paths, caches), or because Stryker can't activate them (static field initializers, verified by hand). The comment covers every mutant of the listed kinds in the statement that follows, so it goes on the narrowest statement, and it never stands for missing tests.
* **Gate:** `tests/Mutation/run.py` fails a shard when no mutant was tested, when a mutant in one of its **strict** files is undetected (Survived or NoCoverage), or when its score is below its `break` value. Strict files are the code whose broken behaviour would harm users: the error contract and the HTTP executor, validators and options validation, results, errors and exceptions, identifiers and masking, mappers, models, payload selection and URL building, display paths and their logging, resilience translation. The rest is **ratchet** code: its `break` is the floor of its last score, raised whenever tests improve, until it can turn strict.
* **When it runs:** every shard on every PR into `main` and `release/*.x` (release, hotfix and backport PRs), where the `mutation` job is a required status check (ruleset `release-mutation`, [GITHUB-SETUP](../GITHUB-SETUP.md)); every Monday on `develop`; and on demand. On every PR into `develop`, only the shards its change affects (`run.py --changed-since <base>`): a change to a shard's project, strict files, Stryker config, test projects, or what those projects compile or import from outside their folders; a change to what every shard runs with (`run.py`, `shards.json`, `mutation.yml`, `.config/dotnet-tools.json`, `global.json`, `Directory.Packages.props`, `tests/Directory.Build.props`) runs every shard. A test file selects a shard with a `test-case-filter` only when the filter can run a test the change can alter: a test in a namespace the file declares at the PR's base or at its head, or in a namespace of the test project whose files use one of those, directly or through others; skipping a shard because the change is only in tests is ruled out, since a weakened or deleted test must still be caught on the PR. Everything else that changes what the shard compiles or runs still selects every shard of the test project: a file in its root folder (the shared helpers), the project file, a data file, a C# file without a namespace or deleted, a file it links from elsewhere, a file that reaches tests of other namespaces without naming them (a global using, an assembly or module attribute, a module initializer, an xUnit collection definition), and any test file of a project that imports one of its test namespaces globally; so does any filter shape other than ours (`FullyQualifiedName~<namespace>.` clauses joined by `|`, or `FullyQualifiedName!~<namespace>.` clauses joined by `&`). A dependency a shard neither mutates nor tests (Core under a provider, `TestCommon`, the other `Directory.*` files) doesn't count; the weekly and release runs cover it. Nor does a C# file whose code didn't change, only its comments, XML docs or whitespace: Roslyn compares both versions (`.github/scripts/CodeChanges.cs`), with preprocessor directives, the code of every target's `#if` branches and `// Stryker disable` comments (where they sit, too) counting as code; when the comparison can't run, every changed file counts. The `mutation` job always reports, passing when no shard is affected, and is a required status check on `develop` too (ruleset `develop-mutation`).
* **Windows leg:** the weekly and manual runs also run the flat-file shards (`mf-white-list-flat-file*`, listed from `shards.json` by the `windows-shards` job) on `windows-latest`, one runner each (`shard-windows`), because their code reads, writes, maps, renames and deletes files (the glob also takes the `-di` and `-hosting` shards, whose code doesn't; their jobs are short), and Windows behaves differently there (a file opened with `FileShare.None` can't be deleted or renamed): a mutant can be killed on one system and survive on the other (#502). The other shards mutate no file-system code, so they run on Linux only. The leg never runs on a PR and is not a required check: the `mutation` job doesn't wait for it, and a failure fails the run, reported as a failed weekly Linux shard is (the job's summary and GitHub's notification of the failed scheduled run). The leg is exempt from the time budget (the maintainer's decision of 30.12.2026): the 10-minute limit exists because PRs wait on the shard jobs, and no PR waits on this leg. A Windows job has only its timeout, set from the measured times (30 minutes, about twice the slowest job of the first manual run, 52768892042: 16m03s), and a Windows job over 10 minutes needs no split and no issue. Every mutant must be detected on both systems. A `// Stryker disable` comment acts on every system, so it is never the answer to a mutant that only one system's run detects (nor is such a mutant equivalent), and a test that only one system runs counts only there: the mutant gets a test that both systems run, through an internal test seam where the platform's behaviour would hide it, or a change of the code that removes it (`/stryker`, section 4).
* Locally: `dotnet tool restore`, then `uv run tests/Mutation/run.py <shard>` (or `--all`).

### Consequences

* Good, because no release goes out with strict code whose tests don't catch a change in it, on either branch of the shared source.
* Good, because the weekly run shows erosion between releases, and the reports name the exact mutant.
* Good, because a PR into `develop` that leaves strict code without tests that kill its mutants fails there, so the gap never reaches a release PR.
* Good, because a PR waits at most about 10 minutes for its mutation shards, however large a project grows: a project that outgrows the budget is split, not tolerated.
* Bad, because each extra runner repeats the setup (checkout, SDKs, restore) and Stryker's build and initial test run, so a split shard costs more runner minutes in total than the single one, while the wall clock drops.
* Bad, because a PR that changes any production file of a split project runs all of its shards: the selection (`run.py --changed-since`) follows the project's folder, not the shards' globs (a test file is placed more finely, by the shards' test filters; a shard without one runs on every change to its test project).
* Bad, because a test filter is one more list to keep right: a new test folder that kills a filtered shard's mutants runs there only once the filter names it, and until then a change to its tests doesn't select the shard either (a filter that excludes folders, as the flat-file package's main shard's does, runs a new folder by default). A wrong filter shows up as undetected mutants in the report (failing a strict file, lowering a ratchet score); it never hides one.
* Bad, because a PR into `develop` that touches a shard's code waits for that shard, and a flaky result of the preview runner can hit any contributor; rerun the shard.
* Bad, because a change only to a dependency of a shard (Core, `TestCommon`, the build's `Directory.*` files) isn't mutation-tested until the weekly or release run, and a PR that bumps the SDK or a package version (Dependabot) runs every shard.
* Good, because the shared source is compiled into real libraries for the tests, which also runs it on net472 like production.
* Good, because a separate copy of a rule for netstandard2.0 can no longer drift from its tests unnoticed.
* Bad, because the MTP runner is a preview: a Stryker bug can fail a release PR; rerun the shard, and if it persists, fix or pin the tool before releasing.
* Bad, because new code in strict files needs tests that kill its mutants before the next release, which takes more work than coverage alone.
* Bad, because each host and its test project are two more projects, and the linked tests run again in the normal test jobs (seconds).
* Bad, because the `identifiers` and `http` source is mutated twice, once per target branch. Limiting the `-netstandard` configs to the files with an `#if` would be faster, but a file that gains one would need a config change.
* Bad, because the netstandard2.0 branches are mutated on .NET's runtime, not .NET Framework's: a bug that only .NET Framework's behaviour shows is left to the net472 tests.
* Good, because a mutant that only Windows' file system hides (#502) shows up in the weekly run, instead of only when a contributor runs the shards on Windows.
* Bad, because the Windows leg adds a job per flat-file shard to the weekly run, and its Windows-only failures need someone to triage them. Its minutes are free in a public repository ("Use of the standard GitHub-hosted runners is free and unlimited on public repositories", GitHub Docs, "Choose the runner for a job"), but its jobs queue with the Linux ones behind the account's limit of concurrent jobs (20 on GitHub Free, 40 on Pro; GitHub Docs, "Actions limits"), so the weekly run takes longer.

### Confirmation

* The required `mutation` check on release, hotfix and backport PRs and on PRs into `develop`; the weekly run's result.
* `/prepare-release` waits for `mutation` on the release PR and stops when it fails.
* `ProjectListsTest` checks that every `src/` project is mutated by a shard, that every shard runs in the workflow, and that each file of a split project (outside `Polyfills/` and `Dto/`) is strict in exactly one of its shards.
* The shard jobs' times in each run. A job over 10 minutes is split in the PR that makes it slow, or in an issue opened for it at once; the `reviewer` agent flags a shard change that adds a job over the budget. This check applies to the Linux shard jobs, which gate PRs; the Windows leg is exempt and only its timeout bounds it.
* The `reviewer` agent flags a `// Stryker disable` comment without a reason, or one that hides missing tests; new strict code without tests that kill its mutants; and a new `#if` branch in strict code that no shard mutates.

## Pros and Cons of the Options

### Stryker.NET on every release PR as a required check, plus a weekly run

* Good, because every release is checked automatically, and `develop` PRs stay fast.
* Bad, because a problem found on the release PR delays that release.

### Stryker.NET as a report only

* Good, because nothing can block.
* Bad, because nothing makes anyone read it before a release.

### Stryker.NET on every PR into `develop`, only the shards its change affects

* Good, because problems show up in the PR that causes them, and a PR that touches no shard's code (docs, CI, other tests) doesn't wait.
* Bad, because the preview runner's flaky results can hit contributors, and a change only to a dependency is caught later.

### Stryker.NET on every PR into `develop`, every shard

* Good, because a dependency's change is checked at once too.
* Bad, because every PR waits for the longest shard, and the preview runner's flaky results would hit every contributor.

### No mutation testing

* Bad, because hand-made checks cover only what the author thought of.

### Test-only hosts without the `NET` symbol

* Good, because it works today with the MTP runner, and the existing tests killed every mutant in the three copied rules.
* Bad, because the branch runs on .NET's runtime, and polyfills stay out of reach.

### A net472 shard on the VSTest runner

* Bad, because with xUnit v3 no mutant is activated: every mutant survives (stryker-net #3920; reproduced on net472 in #251).

### Wait for a .NET Framework-capable MTP runner

* Good, because it would mutate the real netstandard2.0 build, polyfills included.
* Bad, because PR #3854 is open with no release date; the gap would stay open until then.

### Don't mutate the netstandard2.0 branches

* Bad, because separate copies of masking and validation logic stay unchecked.

### Several shards per project, split along folders, each job at most 10 minutes

* Good, because the wall clock of the slowest job drops to a fraction (the flat-file package from 17 minutes to three jobs of 5 to 7 minutes in their first run, #471), and it works with today's single-threaded runner.
* Good, because a folder is a visible boundary: which shard mutates a file is clear from its path, and a new file in a folder joins its shard without a config change.
* Bad, because a folder split by file loses that: a new file in it is strict in no shard until a config names it (`ProjectListsTest` fails until then).
* Bad, because folders don't weigh the same, so the parts aren't equal; the largest folder sets the floor of the job time.
* Bad, because every split runner repeats the setup and the initial test run.

### One shard per project, several shards per runner (ADR-0020)

* Good, because one config per project is the simplest to read.
* Bad, because a large project's job grows with it: 17 minutes for the flat file, 21 to 22 for its runner.

### Several shards per project, split by balanced file lists

* Good, because the parts can be made almost equal.
* Bad, because the lists drift as files are added or grow, and a reader can't tell a file's shard from its path.

### Raise Stryker's `concurrency`

* Good, because one shard would use every core of its runner, with no extra setup.
* Bad, because the MTP runner under-reports kills in parallel sessions (stryker-net #3832), so a mutant could pass the gate untested.

## More Information

* Supersedes [ADR-0020](0020-mutation-testing-of-every-target-branch.md), which superseded [ADR-0018](0018-mutation-testing-before-release.md).
* Issues [#227](https://github.com/milten89/OpenUrzednik.NET/issues/227) (ADR-0018), [#251](https://github.com/milten89/OpenUrzednik.NET/issues/251) (every target branch), [#280](https://github.com/milten89/OpenUrzednik.NET/issues/280) (PRs into `develop`) and [#469](https://github.com/milten89/OpenUrzednik.NET/issues/469) (the time budget and the first split). Revisit `concurrency` when stryker-net #3897 ships (the fix of #3832; the budget might then be met without splits), running every shard on PRs into `develop` when the MTP runner leaves preview, and a real net472 shard (polyfills included) when a release ships stryker-net PR #3854; `/stryker` tracks these.

### Corrections before release

* 2026-12-25 · #507 · Validating every stored day put more of the flat-file code under each test and added mutants that hang until Stryker's timeout, so the shards were cut finer: the rule now says when a folder is split by file (`DayDirectory.cs`; `MappedDayLookup.cs` with `MappedView.cs`) and that a shard may run only the test folders that can kill its mutants (`test-case-filter`, checked with `mutants.py diff` against an unfiltered run). The shard count is current again (nine flat-file shards, not three). A filter is no longer ruled out for a shard whose time goes to mutants that hang: the `-day-directory` shard runs only the `Stores/` tests, which cut its coverage run from 78 to 28 seconds and, with a test that now fails at once instead of waiting 10 seconds, its Stryker time from 7.7 to 5.1 minutes locally.
* 2026-12-26 · #477 · The managed SHA-512 of netstandard2.0's hash chain (`Checks/FusedSha512.cs`) gets a shard of its own, by the by-file rule: every mutant reruns its tests' 5,000-round chains through Stryker's instrumented loops, which would push the `Checks/` shard past the budget. Its filter names one test class, `FusedSha512Test`.
* 2026-12-26 · #478 · The multi-buffer SHA-512 of the mask candidates (`Checks/MultiBufferSha512.cs`, `Checks/Sha512Lanes.cs`) gets a shard of its own by the same by-file rule. Its tests have their own namespace (`Tests.MultiBuffer`), which its filter names, so neither SHA-512 shard reruns the other's tests for each mutant; the CAVP vectors both use stay in `Tests.Sha512`. The hardware-only tests (the CAVP vectors, the ministry's pairs at 5,000 rounds, the property) skip under Stryker: the tests that force each width in software kill every mutant on any CPU, so the shard's time doesn't depend on the runner's.
* 2026-12-26 · #539 · `FusedSha512Test` moves to its own test namespace (`Tests.Sha512`), and the `-sha512` shard's filter names that namespace: in `Tests.Checks` the `-binary` shard's filter also ran it, which took that shard past the budget (11 minutes on #538's run).
* 2026-12-26 · #534 · A test file selects a shard with a test filter only when the filter can run a test the change can alter (its namespace, or one whose files use it): #533 changed one test in `Binary/` and ran all nine flat-file shards, although only two run that folder. Shared helpers, the project file, data and anything the script can't place still select every shard of the test project. The flat-file shards without a filter got one (`-checks`: `Checks/` and `Verifier/`; `-disk-store`, `-lookups`, `-mapped-lookups`: `Stores/`), chosen from #533's unfiltered reports, so that a test-only change selects only the shards that run it.
* 2026-12-26 · #517 · A change to a C# file's comments, XML docs or whitespace no longer selects a shard on a PR into `develop`: such a change can't alter a mutant or a test, and it ran every shard of the file's project (`run.py` compares the code with Roslyn).
* 2026-12-27 · #483 · The JSON tokenizer (`Json/JsonTokenizer.cs`) gets a shard of its own by the by-file rule (`-json-tokenizer`, filter `Tests.Json.JsonTokenizerTest.`): its 245 mutants also reran every decoder, validator and archive test that reaches it through the decoder, so with the decoder's 178 the one JSON shard took 18m48s locally, and the CI job hit its timeout. The comparisons with `Utf8JsonReader` and the reference decoder over every truncation, changed byte and pass size skip under Stryker, as the properties do, because the fixed cases kill the mutants. Locally the `-json` shard then took 6m22s and `-json-tokenizer` 4m52s, after its test drivers fail at once on a token that takes no byte (its timeouts fell from 10 to 4); the flat-file package has fifteen shards.
* 2026-12-27 · #446 · The flat-file `-refresh` shard is split by the by-file rule: the damaged-archive handling took its local run to 10m57s. `-cold-cache` mutates the archive formats (`Formats/**`, `WhiteListFlatFile*ArchiveFormat.cs`), the disk archive store and the retention policy, and runs the tests that moved to their own namespace (`Tests.ColdCache`); `-refresh` keeps `WhiteListFlatFileRefresher.cs` and `Tests.Refresh`; the refresh result's types are in the main shard, with their test in the test project's root, so their equality and constructor mutants don't run in `-refresh`, which took 8m54s in CI before them. In the last run as one shard every refresher mutant had a killer in the refresher tests and every other mutant one in the moved tests, so neither filter drops a killer.
* 2026-12-27 · #490 · The main flat-file shard took 8.7 to 9.5 minutes in CI (#542, #543, #545), near the 10-minute limit, so `WhiteListFlatFileHash.cs` with `WhiteListFlatFileHashReader.cs` get a shard of their own (`-hash`, filter `Tests.Hash.` and `Tests.Reader.`), the third by-file cut after #477 and #478 (their 59 and 52 mutants include 7 that hang until Stryker's timeout). The main shard's filter also drops the test folders none of its mutants need (`Hash/`, `Reader/`, `MultiBuffer/`, `Sha512/`, `Polyfills/`; `Verifier/` stays, only its tests kill `Common/WhiteListFlatFileOperations.cs`). Locally the main shard ran 9.5 minutes before and 4 after, the new one 3; the flat-file package has twelve shards.
* 2026-12-28 · #480 · The RandomAccess read method put `PositionedFile.cs` and `RandomAccessDayLookup.cs` into the `-mapped-lookups` shard, which then took 15m43s in CI (12 minutes of mutation testing). They get a shard of their own (`-random-access`, filter `Tests.Stores.RandomAccessDayLookupTest.`, `PositionedFileTest.` and `WhiteListFlatFileDiskStoreRandomAccessTest.`), and `-mapped-lookups` runs only the four test classes of its files (`BlockChecksTest`, `FileDayLookupTest`, `MappedDayLookupTest`, `MappedViewTest`) instead of every `Stores/` test: each of its mutants had about 85 covering tests, mostly the disk store's and the contract tests. Three groups of its mutants had killers only there (the shared opening checks, `MappedDayLookup.Search` with several hashes of one key), so they got tests of their own. Locally on Linux (the CI image) `-random-access` took 4m58s and `-mapped-lookups` 2m40s; the flat-file package has sixteen shards.
* 2026-12-28 · #555 · The `-binary` shard took 11m14s on the weekly run 52266875981 and 13m05s on #480's run 52314720757, past the 10-minute limit, so the binary day file's validator (`Binary/BinaryDayValidator.cs`) and writer (`Binary/BinaryDayWriter.cs`) get a shard each by the by-file rule (`-binary-validator`, `-binary-writer`; 74 and 57 of the folder's 349 tested mutants in #480's run). Their tests, and for the writer the JSON decoder's, take the longest of the tests these shards run (timed locally), and in #480's report they also covered most of the other files' mutants, so a shard holding either file with the rest of `Binary/` would run them again for each of those mutants. Each of the three shards runs only the test classes that kill its mutants instead of `Binary/`, `Checks/`, `Json/` and `Verifier/`, chosen from #480's report; `DayMasksTest` gained the text overload's cases, which only the checks' and the verifier's tests killed before. `-day-directory` (10m31s on #480's run) runs only `WhiteListFlatFileDiskStoreTest`, with the contract tests it inherits, and `DayDirectoryTest`, where every detected mutant of its file had a killer, or a covering test for a Timeout. The flat-file package has eighteen shards (the count above had also missed #480's `-random-access`).
* 2026-12-29 · #487 · The pipelined decode put three files into the `-archive` shard, whose CI job then hit the workflow's 20-minute timeout (run 52552015736: 274 mutants, still testing after 16 minutes, where the 177 before #487 took 89 seconds in run 52496459692). By the by-file rule `Archive/ArchiveDecoder.Pipelined.cs` gets a shard of its own (`-archive-pipeline`, filter `Tests.Archive.ArchiveDecoderTest.`), and `Archive/ChunkPipeline.cs` with `Archive/PipelineReadStream.cs`, the stream that reads only it, another (`-chunk-pipeline`, filter `Tests.Archive.ChunkPipelineTest.` and `PipelineReadStreamTest.`): their 15 Timeouts in #487's scoped runs (mutants that stop the producer or the consumer, so the test waits until Stryker's limit) make a shard holding all three likely to exceed the budget. In those runs every covering test of the pipelined decode's mutants was an `ArchiveDecoderTest`, and every detected mutant of the other two files had a killer in those two test classes, or a covering test there for a Timeout, so neither filter drops a killer. `-archive` keeps the folder's other files and its filter; the flat-file package has twenty shards.
* 2026-12-30 · #573 · The `-day-directory` shard took 6m40s to 10m26s on its twelve CI runs of 29 and 30.12.2026, once over the limit (run 52623127586 of #360), with `DayDirectory.cs` alone in it. The by-file rule now covers a class split into partial files: its opening path (`OpenAsync`, `Leave`, `OpenDayAsync`, `MapAsync`, `Unregister` and the nested `DayOpening`), which held three of the file's seven Timeouts and its three RuntimeErrors in run 52625135446, moves unchanged into `Stores/DayDirectory.Opening.cs`, with a shard of its own (`-day-opening`, the same test filter as `-day-directory`). `DayDirectoryTest` gains tests that fail at once when a call keeps the lock of the writes or maps a day again: under the MTP runner, which doesn't stop at the first failed test (stryker-net #3655), they turn those Timeouts into kills but save time only for a mutant whose other covering tests don't hang. Scoped runs on Windows left no Timeout in either file and took 7m43s for `DayDirectory.cs` and 5m08s for `DayDirectory.Opening.cs`. The flat-file package has twenty-one shards.
* 2026-12-30 · #503 · The weekly and manual runs add a Windows leg for the flat-file shards (the `windows-shards` and `shard-windows` jobs of `mutation.yml`): #502's mutant survived only on Windows, and only a contributor's local run found it. The leg is not a required check, and a failure is reported as a failed weekly Linux shard is. Every mutant must be detected on both systems, by a test both run; never by a disable comment, which acts on both (`/stryker`, `testing.md`). The first manual run, 52768892042, found three survivors and a NoCoverage mutant in `PositionedFile.ReadExactly`'s end-of-file path, because the tests that shrink an open file skipped on Windows, which refuses a writer to a file opened for reads; `PositionedFile.Open` now takes the open function, and the test opens the file sharing writes, so it runs on both. That run's Windows jobs took 4m45s (`-di`) to 16m03s (`-json`; `-refresh` 15m21s), seven of the 22 over 10 minutes. The maintainer exempted the leg from the 10-minute budget on 30.12.2026, since no PR waits on it, so its jobs need no split or issue for their time and only time out after 30 minutes, not 20 as on Linux: about twice the longest, the margin the Linux jobs' 20 leaves over their limit. The Linux shards keep the budget (#604 covers `-json` and `-refresh` there).
