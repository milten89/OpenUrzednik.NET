# Shards, configs and CI

Part of `/stryker` ([SKILL.md](../SKILL.md)). [ADR-0028](../../../../docs/adr/0028-mutation-testing-in-shards-of-at-most-10-minutes.md) is binding; this file covers the CI triggers, shards, configs and mutator names that apply it. Read it when you edit a Stryker config, a shard, the mutation workflow or a test-only host, or add a provider.

## CI

- `.github/workflows/mutation.yml`, check `mutation`: every shard on PRs into `main` and `release/*.x` (required there once the `release-mutation` ruleset exists, `docs/GITHUB-SETUP.md`), Monday 02:00 UTC on `develop`, and `workflow_dispatch`.
- On a PR into `develop`, each runner first runs `run.py --changed-since <base sha> --list <its shards>` and runs only the shards the PR affects: a change to the shard's workdir, strict files, Stryker config, test projects, or what those projects compile or import from outside their folders (`Compile Include`, `Import Project`). A change to `run.py`, `shards.json`, `mutation.yml`, `.config/dotnet-tools.json`, `global.json`, `Directory.Packages.props` or `tests/Directory.Build.props` runs every shard (`TOOLING`). A dependency the shard neither mutates nor tests (Core under a provider, `TestCommon`, the other `Directory.*` files) doesn't count; the weekly run catches it. A runner with no affected shard skips its setup and passes, so `mutation` always reports and is required on `develop` (ruleset `develop-mutation`).
- Locally, the same selection for the committed changes: `uv run tests/Mutation/run.py --changed-since origin/develop --all`.
- Reports are the `mutation-<runner>` artifacts (30 days).
- Time: each shard job aims at 5 minutes including setup and never takes more than 10 (ADR-0028). Before the split, the weekly run 49342581252 took 21.5 minutes on the `mf-white-list` runner (the flat-file shard alone about 17) and 11.75 on `http`; the other runners took 2 to 3.5.

## Shards and test-only hosts

Each CI shard job (one runner) aims at 5 minutes, setup included, and never takes more than 10 (ADR-0028). A project starts with one shard; small shards share a runner (`adapters` runs `di logging diagnostics`, `identifiers` also runs `identifiers-netstandard` and `dates`, `mf-white-list` also runs `mf-white-list-di`, `core` also runs `transport-http`). A project whose job would exceed 10 minutes is split into shards along its folders, each with its own config and runner: their `mutate` globs don't overlap and their strict globs together cover the old shard's (`ProjectListsTest` checks that each file of a split project, outside `Polyfills/` and `Dto/`, is strict in exactly one of its shards). Today the flat-file package has three (`mf-white-list-flat-file-binary` for `Binary/`, `-json` for `Json/`, `mf-white-list-flat-file` for the rest), and `http` and `http-netstandard` run on separate runners. Splitting changes no selection: a change anywhere in a split project's folder runs all of its shards. Stryker never mutates a test project's own files, so shared source that only tests compile lives in test-only host libraries (`tests/OpenUrzednik.Identifiers.TestHost`, `…Dates.TestHost`, `…Http.TestHost`, `…Http.DependencyInjection.TestHost`) and is mutated in the host's shard; provider and DI shards exclude what they import (`!**/Http/**`, `!**/Identifiers/**`, `!**/Privacy/**`, `!**/Dates/**`). A new provider adds its shards (`/new-provider`).

The netstandard2.0 branches (`#if NET` … `#else`) get their own hosts (ADR-0028): `tests/OpenUrzednik.Identifiers.NetStandardBranch.TestHost` and `…Http.NetStandardBranch.TestHost` compile the same source with `DisableImplicitFrameworkDefines` (no framework symbols: no `NET`, `NETCOREAPP`, `NET10_0_OR_GREATER`, …), and `….NetStandardBranch.Tests` link the existing test files with the same property, so a test's own `#if NET` expectation follows the branch. The shard mutates the whole source again, not only the `#else` branches, so it costs as much as the default shard; `http-netstandard` has its own runner for that reason. A linked test must not use `#if NET` for a runtime difference (e.g. .NET Framework's missing inner `TimeoutException`): its `#else` expectation would run on .NET's runtime here. Their configs differ from the default shard's only in `project` and `test-projects`. Things to know:

- The branches run on .NET's runtime. A branch only .NET Framework reaches needs a test that calls it directly (`HttpContentJsonTest`: `null` content).
- Obsolete .NET APIs that a netstandard2.0 branch uses need `NoWarn` in the host (`CS0618` for `HttpRequestMessage.Properties`).
- Polyfills aren't reached: the real .NET member wins. A provider's whole netstandard2.0 build can be hosted the same way (with the `DateOnly` alias); the NBP spike in #251 found one mutant on a netstandard2.0-only line, so it has no shard.

Test-only hosts set `IsTestProject=false` and get no xUnit/MTP packages; a project referencing Microsoft.Testing.Platform is taken for a test project (sn#3887).

## Configs

Every config (`tests/Mutation/stryker-<shard>.json`) shares: `test-runner: mtp`, `target-framework: net10.0`, `concurrency: 1`, `coverage-analysis: perTest`, `mutation-level: Standard`, `mutate` without `Polyfills/` and `Dto/`, `ignore-methods` `*Log`, `LogUnreadableBody`, `*Exception.ctor` (log calls and exception constructor arguments aren't contract, ADR-0028), reporters html, json, markdown, progress. Keep them aligned; only `project`, `test-projects` and extra exclusions differ, and the shards of a split project narrow `mutate` to their folders (`**/Binary/**/*.cs`) while keeping the shared exclusions.

## Mutator names

For `// Stryker disable once <Mutator> : <reason>`, the names are the enum names (`Stryker.Abstractions/Mutator.cs`): `Statement`, `Arithmetic`, `Block`, `Equality`, `Boolean`, `Logical`, `Assignment`, `Unary`, `Update`, `Checked`, `Linq`, `String`, `Bitwise`, `Initializer`, `Regex`, `NullCoalescing`, `Math`, `StringMethod`, `Conditional`, `CollectionExpression`; several are comma-separated. Examples: `git grep -n "Stryker disable" -- src/Http/Infrastructure/RestRequestExecutor.cs src/OpenUrzednik.Nbp/Common/NbpConnection.cs`.
