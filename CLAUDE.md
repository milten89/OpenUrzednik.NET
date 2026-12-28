# CLAUDE.md

Instructions for AI coding agents working in this repository. Also read [`docs/adr/`](docs/adr/README.md): accepted and released ADRs are binding, and this file summarizes them.

The rest of each area's rules are in [`.claude/rules/`](.claude/rules/). Claude Code loads a rule file when you work with a file its `paths:` match; other agents find the file for each path in [`AGENTS.md`](AGENTS.md). The lines kept here are the ones you need before you open any file.

## Project

OpenUrzednik.NET is a set of unofficial .NET client libraries for Polish public APIs, published to NuGet as separate packages.

- `src/OpenUrzednik.Core`: results, errors, telemetry abstractions. The providers are `src/OpenUrzednik.Nbp` (the reference provider) and `src/OpenUrzednik.MF.WhiteList`, each with a `.DependencyInjection` package; `src/OpenUrzednik.MF.WhiteList.FlatFile` (the daily flat file, 7z through SharpCompress, ADR-0027) is not packable yet. `src/Http`, `src/Identifiers`, `src/Privacy`, `src/Dates` and `src/Compatibility` are shared internal source, not packages.
- Tests are in `tests/` (layout in [`testing.md`](.claude/rules/testing.md)). `samples/` holds runnable examples against the real NBP API, built in CI and not packed.
- `benchmarks/OpenUrzednik.Benchmarks` measures the flat file's storage, lookup and pipeline (BenchmarkDotNet, #362; [`benchmarks/README.md`](benchmarks/README.md)): built in CI, never run there or packed; the only project allowed `BenchmarkDotNet` and `Microsoft.Data.Sqlite`, and besides the flat-file package the only one allowed `System.IO.Hashing`.

Work is tracked in GitHub issues and the project [OpenUrzednik.NET](https://github.com/users/milten89/projects/2). Pick work from there unless told otherwise: `/start-issue`.

## Commands

```bash
dotnet build OpenUrzednik.slnx
dotnet test OpenUrzednik.slnx                    # all TFMs; locally only installed runtimes work
dotnet test OpenUrzednik.slnx -f net10.0         # fastest local loop
dotnet test tests/OpenUrzednik.Nbp.Tests --filter-class "*NbpGoldPriceClientTest"
dotnet format whitespace OpenUrzednik.slnx --verify-no-changes   # with `dotnet format style`: CI fails if either reports changes
uv run .github/scripts/codeql_local.py                          # CI's CodeQL analysis locally (~4 min); fails on an unsuppressed result; run it when the diff touches .cs files
dotnet pack OpenUrzednik.Packages.slnf -c Release    # runs package validation, as CI does
dotnet test tests/OpenUrzednik.IntegrationTests --explicit on   # also hits the real NBP API
dotnet tool restore                                             # once: Stryker.NET (local tool)
uv run tests/Mutation/run.py nbp                                # mutation tests of one shard (--all, --list); reports in artifacts/mutation
uv run tests/Mutation/run.py --changed-since origin/develop --all   # only the shards the branch's committed changes affect, as on a PR into develop
uv run .github/scripts/package_guard.py                         # suppressions, package-validation properties, signing, baseline (CI runs it)
uv run .github/scripts/analyzer_globalconfig.py                 # regenerate .globalconfig after an analyzer update (--check: CI, check.py)
uv run .github/scripts/agent_config_check.py --root . --profile project --strict   # CLAUDE.md, rules, skills, agents, settings (CI runs it)
bash tests/Scripts/edge-tests.sh                                # edge cases of the scripts and workflow steps (Linux or WSL 2; CI runs it)
EDGE_TESTS_ONLY=NT bash tests/Scripts/edge-tests.sh            # only the sections of the scripts you changed (letters in the file's header)
uv run .github/scripts/check.py [--fast|--full] [--quiet] [--list]   # the local checks in one command, with a pass/fail summary (tiers below)
uv run .github/scripts/check.py --status                        # the state of the current or last run: step, shard, ETA (logs in artifacts/check/logs)
uv run .github/scripts/pr_status.py <n> [--wait]                # a PR's checks, why the failed ones failed, and its open CodeQL/zizmor alerts
dotnet run -c Release --project benchmarks/OpenUrzednik.Benchmarks -f net10.0 -- verify   # benchmarks: prepare, verify, run, scenario; run needs the .NET 11 SDK (benchmarks/README.md)
```

Tests run on Microsoft.Testing.Platform (`global.json`), so filters are xUnit's (`--filter-class`, `--filter-method`, `--filter-trait`), not VSTest's `--filter`. Filter one project: on the whole solution, projects with no matching test make the run exit with code 8 (add `--ignore-exit-code 8`).

Run `dotnet format` only with `--verify-no-changes`, and only on a tree that builds (the format hook's `dotnet format whitespace --folder` pass on each edited `.cs` file is the exception: it needs no build and changes only whitespace): its fix mode inserted casts into code that didn't compile, and wrote merge-conflict markers into multi-target projects whose targets disagreed about unnecessary usings.
To remove unused usings, run `dotnet build --no-incremental`, collect the IDE0005 warnings per target framework, and delete only the lines flagged on every target.

## Code conventions

C# `latest`, nullable enabled, file-scoped namespaces, `_camelCase` private fields. `.editorconfig` is authoritative.

## Done checklist

Before you say a task is done, run `uv run .github/scripts/check.py --quiet` and report its summary. It builds with `TreatWarningsAsErrors` (every warning fails, as in CI; the NuGet audit warnings stay warnings), runs the net10.0 tests, `dotnet format whitespace` and `dotnet format style` with `--verify-no-changes`, `package_guard.py`, `analyzer_globalconfig.py --check`, the agent-config checker and the pack (package validation fails it when the builds of a package differ). `--quiet` prints only the failed steps and the summary; each step's log is in `artifacts/check/logs/<step>.log` and `check.py --status` shows the progress. Run it in the background.
- `--fast` (build, tests and format on net10.0) is the inner loop.
- `--full` adds net472 (Windows), the Native AOT smoke app, the edge tests (Linux or WSL 2), zizmor's workflow audit (needs `uvx`), CodeQL (ADR-0030) and the mutation shards the branch's committed changes affect. Run it only when the maintainer asks: CI runs all of it after the push, the mutation shards in parallel in about 10 minutes, where a laptop needs over an hour.
- Beyond the tier, run the smallest set the diff needs and leave the rest to CI: the changed project's tests, `codeql_local.py` when the diff touches `.cs` files (a CodeQL alert that only CI found has failed a PR), and the edge-test sections of what you changed (`EDGE_TESTS_ONLY=<letters>`, Linux or WSL 2) when the diff touches a script, a hook, a workflow step with logic or `check.py`'s steps (a stale case fails CI). The `implementer` agent's done-gate runs the first two for it.
- A step the machine can't run (another OS, a runtime that isn't installed) shows as SKIP: say so in the report, CI runs it.
- Claude Code runs the checks through hooks and a pre-push hook is available to other agents and people ([`packaging-and-ci.md`](.claude/rules/packaging-and-ci.md), "Local checks and hooks"); `dotnet format` without `--verify-no-changes` is denied.

A public API change adds its lines to `PublicAPI.Unshipped.txt` (RS0016/RS0017 fail the build otherwise; details in [`compatibility.md`](.claude/rules/compatibility.md) and [`packaging-and-ci.md`](.claude/rules/packaging-and-ci.md)).

## Hard rules

Each line is a summary; the rule file it links holds the details.

- Public async APIs return `Task<OpenUrzednikResult<T>>`; failures during normal execution are returned, not thrown. Never write `catch (Exception)` or a bare `catch` ([`errors.md`](.claude/rules/errors.md), ADR-0031).
- Core and provider packages take no package dependencies on .NET targets (the exceptions: SharpCompress and `System.IO.Hashing` in the flat-file package, and a flat-file store package's dependency approved in its own ADR). Never add a `PackageReference` to a `src/` project without an ADR or explicit approval, and never extend an allow-list to make a build pass. If a change raises an abstraction above its minimum, or SharpCompress's netstandard2.0 dependencies above 8.0.0, stop and ask the maintainer ([`dependencies.md`](.claude/rules/dependencies.md), ADR-0024).
- Shared internal code is shared source (`src/<Area>` + `.props`), never reached through `InternalsVisibleTo` and never made public for that reason ([`code-conventions.md`](.claude/rules/code-conventions.md), ADR-0019, ADR-0031).
- Use Core's `IOpenUrzednikLogger`, `IOpenUrzednikTraceSource`, `IOpenUrzednikSpan` and `IOpenUrzednikMetrics`; no `ILogger`, `ActivitySource` or `Meter` in Core or provider packages. The telemetry interfaces are frozen ([`telemetry.md`](.claude/rules/telemetry.md), ADR-0025).
- Libraries target `netstandard2.0;net10.0`; tests add `net472` ([`target-frameworks.md`](.claude/rules/target-frameworks.md), ADR-0005).
- REST/JSON provider HTTP goes through `RestRequestExecutor`, with source-generated `JsonTypeInfo<T>` ([`http.md`](.claude/rules/http.md), ADR-0019).
- Public classes not designed for inheritance are `sealed`; no breaking change within a major; never add a compatibility suppression beyond what ADR-0029 allows ([`compatibility.md`](.claude/rules/compatibility.md)).
- `CancellationToken cancellationToken = default` is the last parameter of every async method; one public method per operation ([`client-api.md`](.claude/rules/client-api.md), ADR-0026).
- Banned APIs (RS0030: `BannedSymbols.Repository.txt` in every project, `Path.Combine` among them, so join paths with `Path.Join`; `src/BannedSymbols.txt` in library code; `BannedSymbols.Time.txt` in `src/` and `tests/`: clocks, timers, delays and timeout waits that bypass `TimeProvider`) fail the build; never add a symbol exemption to make a build pass ([`code-conventions.md`](.claude/rules/code-conventions.md)).
- Every analyzer warning fails the build; fix it, or suppress it at the place with its reason (`[SuppressMessage(…, Justification = "…")]`, `#pragma warning disable ID // reason` + restore, `// codeql[<id>] reason` above a CodeQL-only result); never turn a rule off for a project or folder ([`code-conventions.md`](.claude/rules/code-conventions.md), ADR-0030).
- Tests against the real API use `[ManualFact]`/`[ManualTheory]` and never run in default CI (checked by `TestConventionsTest`; [`testing.md`](.claude/rules/testing.md)).
- Look APIs up instead of relying on memory: .NET and other Microsoft APIs on Microsoft Learn (the `microsoft-learn` server in `.mcp.json`, or learn.microsoft.com), including the "Applies to" list for netstandard2.0 and .NET Framework; library APIs with Context7 (the `context7` server) for the version in `Directory.Packages.props`; a provider's API with `/verify-api`.

## Performance

Strongly prefer the faster code over the more convenient one in library code (`src/`), on every path that runs per request, per log entry or per item ([`performance.md`](.claude/rules/performance.md)).

## Workflow

- Branch from `develop` (`feature/…`, `fix/…`, `docs/…`, `chore/…`). PRs target `develop` and are merged with a merge commit (squash is disabled). Releases go from a `release/X.Y` branch, made from `develop`, into `main` ([ADR-0008](docs/adr/0008-branching-versioning-and-release.md)).
- Prepare a release only with `/prepare-release` (it never publishes: the maintainer merges the PR into `main` and approves the `nuget-release` deployment); after the publish, `/prepare-release after` checks it and opens the back-merge.
- Bug fixes in released code ([ADR-0013](docs/adr/0013-version-support-policy.md)) go into `develop` unless the maintainer wrote "hotfix" in the issue; hotfixes, backports into a support branch `release/N.x` and security fixes follow [`docs/RELEASE-PROCESS.md`](docs/RELEASE-PROCESS.md). A vulnerability never goes into a public issue or PR first: report it privately ([`SECURITY.md`](SECURITY.md)).
- Commit or push only when asked. One issue per PR; the PR body starts with `Closes #<n>`. Never start, change or close a `maintainer-only` issue, and change no project or issue field except Status (`/start-issue`). Open the PR with at least one release label from `.github/release.yml`, normally the one the `reviewer` agent proposes. A problem outside the current issue gets a follow-up issue, which stays in `Triage`.
- Stage explicit paths (`git add <paths>`), never `git add -A`, `git add .` or `git commit -a`: a checkout can hold local files that aren't part of the change.
- Change only what the issue needs: no drive-by refactors, renames or reformatting. Related consistency updates (docs, skills, the Project section, `README.pl.md`, cross-references) belong in the same PR; list the optional ones in the PR for the maintainer to decide.
- If a change contradicts an ADR, stop and use `/adr` instead of working around it. A decision that shapes the architecture or is hard to reverse (public API shape, the error or telemetry contract, dependencies, target frameworks, the release and support flow) gets an ADR in the same PR, also when it was settled in chat ([`adr.md`](.claude/rules/adr.md), ADR-0022).
- A bug fix adds a test or check that prevents the whole bug class, or the PR body says why not in a line `No regression test: <why>` (the `release-label` check fails a `bug` PR with neither).
- Delegate implementation work to the `implementer` agent (one issue, a named base branch, its own worktree; it commits locally and reports; Sonnet; a design-heavy issue first gets a design note from an Opus agent, which the implementer then implements), not to a general-purpose agent, and run the `reviewer` agent on the diff before opening a PR (again, fresh and on the whole branch, after fixing a blocking finding, until none is left). Merge `develop` into the base before an implementer starts, and don't run two on the same area at once: serialise PRs that touch the same options types, `PublicAPI.*.txt`, ADR-0027 flat-file code or `tests/Mutation/shards.json`. The brief, the design note, mutation survivors, benchmark runs and the reviewer's timing are in `/delegate`.
- After opening a PR, run `uv run .github/scripts/pr_status.py <n> --wait` in the background and fix the failed checks and open code-scanning alerts it prints in the same PR (`/delegate`).
- Contributors without write access: [`CONTRIBUTING.md`](CONTRIBUTING.md#contributors-without-write-access).

## Where to look

- Area rules: [`.claude/rules/`](.claude/rules/) (path map in [`AGENTS.md`](AGENTS.md)). Packaging, package icons and required CI job names: [`packaging-and-ci.md`](.claude/rules/packaging-and-ci.md). Documentation language and prose style: [`docs.md`](.claude/rules/docs.md).
- Decisions: [`docs/adr/`](docs/adr/README.md). Release, hotfix and support flow: [`docs/RELEASE-PROCESS.md`](docs/RELEASE-PROCESS.md). GitHub settings, project fields and issue types: [`docs/GITHUB-SETUP.md`](docs/GITHUB-SETUP.md).
- Procedures: the skills in `.claude/skills/` (each describes when to use it). Delegating an issue: `/delegate`; code review: the `reviewer` agent; delegated implementation: the `implementer` agent; benchmark runs: the `benchmarker` agent.
