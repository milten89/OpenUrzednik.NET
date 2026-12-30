---
paths:
  - ".github/**"
  - ".claude/hooks/**"
  - "tests/Scripts/**"
  - "tests/Mutation/**"
  - ".claude/skills/prepare-release/scripts/**"
  - "version.json"
  - "OpenUrzednik.Packages.slnf"
  - "OpenUrzednik.slnx"
  - "src/**/*.csproj"
  - "assets/branding/**"
---

# Packaging and CI

- The NuGet workflows build and pack `OpenUrzednik.Packages.slnf` (the `src/` projects only).
  - **A new `src/` project must be added to it**, or it isn't published (a new provider: work through `/new-provider`, which lists this and the other places); until its first release it sets an empty `PackageValidationBaselineVersion` (there is no baseline to download), and the back-merge after that release removes it. `.github/scripts/package_guard.py` (`build (net10.0)`; locally `uv run .github/scripts/package_guard.py`) checks the baseline, the empty overrides, the suppressions, the package-validation properties and the strong-name key, and also the dependency versions and `nuget.config` (`dependencies.md`) and the package READMEs' links (`docs.md`).
  - Every package gets the version of the root `version.json` (lockstep, ADR-0008); don't add a `version.json` to a project.
  - A new package input outside `src/` goes into both `pathFilters` in `version.json` (as `dir`) and the `paths` of `nuget-pre-release.yml` (as `dir/**`); `ProjectListsTest` checks that they match.
- **Public API files:** every `src/` package has `PublicAPI.Shipped.txt` and `PublicAPI.Unshipped.txt` with a `#nullable enable` first line (a missing file fails the build, CS2001), and `PublicAPI/net/` when the .NET builds have members netstandard2.0 lacks (`#if NET`). A new or changed public member goes into `PublicAPI.Unshipped.txt` (the IDE's RS0016 fix writes the line; a removal is a `*REMOVED*<line>` entry there, never an edit of Shipped). Only `/prepare-release` edits `PublicAPI.Shipped.txt` (`ship_public_api.py`, then the back-merge takes `main`'s file); a package that isn't packable yet (`IsPackable=false`) keeps its entries in Unshipped until a release ships it; `package_guard.py` fails a stable `version.json` with unshipped entries. RS0026/RS0027 are off in `src/.editorconfig` because they count the `CancellationToken` default; `OptionalParametersTest` checks the same rule without it.
- Package icons follow `assets/branding/BRANDING.md`: a provider package sets `OpenUrzednikPackageIcon` in its csproj, and its PNG joins both publish lists above.
- CI job names are the required status checks of the rulesets, listed in `docs/GITHUB-SETUP.md`: `RequiredChecksTest` fails when no job produces one, so a rename comes with the ruleset update and its row (say so in the PR). The `mutation` job runs on every PR into `develop` (only the shards the PR affects), `main` and `release/*.x`: every release, hotfix and backport PR waits for it.
- **Test job timeouts** (#586): `build (net10.0)` and `test (net472)` have `timeout-minutes: 30`; in 30 successful runs of `build.yml` (28 to 30.12.2026) the jobs took at most 4.3 and 6.1 min, their test steps 1.1 and 1.9 min. Their test runs pass `--hangdump --hangdump-timeout 10m --hangdump-type Heap` (Microsoft.Testing.Extensions.HangDump, referenced by every test project in `tests/Directory.Build.props`): when no test of a test app finishes for 10 minutes, it writes a heap dump of the test host into `TestResults/`, prints the tests in progress and kills the host, so the step fails and the job uploads the dumps as `hang-dump-<tfm>` (14 days; also when the job is cancelled, as one that hits its timeout is). The `property` job of `mutation.yml` passes the same options under its `timeout-minutes: 20` (its only run before #586, on 28.12.2026, took 64 s) and uploads `hang-dump-property`, and `check.py` passes them to its local test runs, with the dumps in `artifacts/check/test-results/`. Keep the hang-dump timeout well below the job timeout: the dump and its upload run in the time between them.
- **Scripts and workflow steps with logic have edge-case tests** in `tests/Scripts/edge-tests.sh` (`scripts.yml` runs them on PRs that change a workflow, `dependabot.yml`, `zizmor.yml`, `.github/scripts`, `.claude/hooks`, the agent files and `.claude/settings.json` (the hooks' wiring), the `/prepare-release` scripts, `tests/Mutation` or the files the `package_guard.py` cases copy). A new or changed step or script adds its cases there, in the same PR: the normal case, then empty or missing input, unusual names, re-runs, failing tools. Run it on Linux or WSL 2 (CONTRIBUTING, "Testing scripts and workflow steps"). A known, accepted failure goes into `KNOWN_FAILURES` with its reason, never to make a run pass.
- zizmor audits `.github/` (workflows and `dependabot.yml`) in the `scripts` job (Code Scanning category `zizmor`, and the job fails on a finding; locally `check.py --full`). Its config is `.github/zizmor.yml`: an ignore is for a finding that can't be fixed or whose fix the maintainer declined, and names its `file:line` and the reason. The version is pinned once, `ZIZMOR_VERSION` in `scripts.yml` (`check.py` reads it); bump it by hand.
- `.github/scripts/agent_config_check.py` is vendored (its first line names the source commit): update it only by replacing the whole file with a newer copy. Its findings are fixed, or accepted in `.github/agent-config-allowlist.toml` with a reason (CONTRIBUTING, "Working with AI agents").
- A release or hotfix PR into `main`, or a backport PR into a support branch `release/N.x`, must add `docs/release-notes/v<version>.md` (`/release-notes`): the `build (net10.0)` job checks it on the PR, and `nuget-release.yml` checks it again before publishing.

## Script commands

Moved from CLAUDE.md (#565); the build, test, format, pack, CodeQL and `check.py` commands stay there.

```bash
dotnet test tests/OpenUrzednik.IntegrationTests --explicit on   # also hits the real NBP API
dotnet tool restore                                             # once: Stryker.NET (local tool)
uv run tests/Mutation/run.py nbp                                # mutation tests of one shard (--all, --list); reports in artifacts/mutation
uv run tests/Mutation/run.py --changed-since origin/develop --all   # only the shards the branch's committed changes affect, as on a PR into develop
uv run tests/Mutation/scoped.py --changed-since origin/develop  # the mutation-tester's scoped run: only the changed src/ files, one run at a time on the machine
uv run .github/scripts/package_guard.py                         # suppressions, package-validation properties, signing, baseline (CI runs it)
uv run .github/scripts/analyzer_globalconfig.py                 # regenerate .globalconfig after an analyzer update (--check: CI, check.py)
uv run .github/scripts/agent_config_check.py --root . --profile project --strict   # CLAUDE.md, rules, skills, agents, settings (CI runs it)
bash tests/Scripts/edge-tests.sh                                # edge cases of the scripts and workflow steps (Linux or WSL 2; CI runs it)
EDGE_TESTS_ONLY=NT bash tests/Scripts/edge-tests.sh            # only the sections of the scripts you changed (letters in the file's header)
uv run .github/scripts/check.py --status                        # the state of the current or last run: step, shard, ETA (logs in artifacts/check/logs)
uv run .github/scripts/pr_status.py <n> [--wait]                # a PR's checks, why the failed ones failed, and its open CodeQL/zizmor alerts; exit 4 at once on a conflict with the base
uv run .github/scripts/project.py ready                         # project and issue fields by name: ready, list, show, start, status, triage, new, note (/start-issue, /triage)
dotnet run -c Release --project benchmarks/OpenUrzednik.Benchmarks -f net10.0 -- verify   # benchmarks: prepare, verify, run, scenario; run needs the .NET 11 SDK (benchmarks/README.md)
```

## Local checks and hooks

- **`check.py` output** (`.github/scripts/check.py`): a start line with the ETA, a result line per step and a line every two minutes while a step runs; each step's full output is in `artifacts/check/logs/<step>.log`, `--status` prints the state of the current or last run, `--verbose` streams everything, and `--quiet` prints only the failed steps (with the end of their logs) and the summary, for a run an agent reads. A change to that output comes with its edge cases (`tests/Scripts/edge-tests.sh`, section N).
- **Claude Code hooks** (`.claude/hooks/checks.py`, wired in `.claude/settings.json`; the cases are section P of the edge tests): ending a turn with changed build inputs runs `check.py --fast`, opening a PR runs the default tier, `dotnet format` without `--verify-no-changes` is denied, and an edit of the agent configuration, a workflow, a csproj or `version.json` runs the matching checks. A tree that already passed isn't checked again (`check.py` records each pass). Other agents and people: `uv run .github/scripts/install-hooks.py` adds a pre-push hook that runs `--fast`.
- **The done-gate of the `implementer` and the `mutation-tester`** (`SubagentStop` with the matcher `implementer|mutation-tester`, and `PreToolUse` on `SubagentHandback`, the tool an auto-mode subagent delivers its report through before SubagentStop fires; a deny sends it back, up to three times): when build inputs differ from the merge base with `origin/develop`, it runs `check.py --fast --quiet` and, for `.cs` changes, `codeql_local.py` (once per tree) in the worktree the agent edited (SubagentStop finds it from `agent_transcript_path`; the handback gate, whose input has only `agent_id`, from the worktrees `post-edit` recorded for that id; no edit found means no check, never the cwd), and sends the agent back with the failure. It ends after three blocks per agent, or when the same failing tree comes back, and Claude Code applies its own cap. It never touches another agent type or the main session's `Stop` hook.
- **The read-only agents' Bash guard** (`read-only-bash`, in the frontmatter of the `reviewer` and the `designer` only; `reviewer-bash`, its old name, still works): both agents are read-only, so Bash passes only read-only git commands (also after `git -C <path>`, so it can read a worktree's branch; quotes and other shell syntax are denied, and so is any long option that writes a file or runs a program, even abbreviated), `gh issue view <n> --comments` and a `curl -s` GET of a `dotnet/` file at a commit or of a `code.claude.com/docs` or `learn.microsoft.com` page. It fails closed when it runs: input it can't read is denied, its command exits 2 (a block) when `uv` or the script can't run, and it has `onFailure: block`. It doesn't run everywhere: "Until you trust the folder, the subagent still runs, but Claude Code skips its frontmatter hooks" and "a `-p` session doesn't count as trusted" ([sub-agents](https://code.claude.com/docs/en/sub-agents)), so in an untrusted folder or a `-p` session their Bash is unrestricted. We run interactive sessions in a trusted folder, and a settings.json layer would add 0.2 to 0.36 s to every Bash call of every session.
