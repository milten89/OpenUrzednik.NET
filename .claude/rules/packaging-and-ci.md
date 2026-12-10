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
- **Scripts and workflow steps with logic have edge-case tests** in `tests/Scripts/edge-tests.sh` (`scripts.yml` runs them on PRs that change a workflow, `dependabot.yml`, `zizmor.yml`, `.github/scripts`, `.claude/hooks`, the `/prepare-release` scripts, `tests/Mutation` or the files the `package_guard.py` cases copy). A new or changed step or script adds its cases there, in the same PR: the normal case, then empty or missing input, unusual names, re-runs, failing tools. Run it on Linux or WSL 2 (CONTRIBUTING, "Testing scripts and workflow steps"). A known, accepted failure goes into `KNOWN_FAILURES` with its reason, never to make a run pass.
- zizmor audits `.github/` (workflows and `dependabot.yml`) in the `scripts` job (Code Scanning category `zizmor`, and the job fails on a finding; locally `check.py --full`). Its config is `.github/zizmor.yml`: an ignore is for a finding that can't be fixed or whose fix the maintainer declined, and names its `file:line` and the reason. The version is pinned once, `ZIZMOR_VERSION` in `scripts.yml` (`check.py` reads it); bump it by hand.
- `.github/scripts/agent_config_check.py` is vendored (its first line names the source commit): update it only by replacing the whole file with a newer copy. Its findings are fixed, or accepted in `.github/agent-config-allowlist.toml` with a reason (CONTRIBUTING, "Working with AI agents").
- A release or hotfix PR into `main`, or a backport PR into a support branch `release/N.x`, must add `docs/release-notes/v<version>.md` (`/release-notes`): the `build (net10.0)` job checks it on the PR, and `nuget-release.yml` checks it again before publishing.
