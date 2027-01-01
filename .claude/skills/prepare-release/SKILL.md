---
name: prepare-release
description: 'Prepare an OpenUrzednik.NET release (the release/X.Y branch, version, release notes, package checks and the PR into main), or, with "after", verify a published release and open the back-merge into develop. This is the only way releases are prepared. Use whenever the user asks to release, cut a release, prepare version X.Y.Z, ship 1.0, or check a release that just published. It never publishes: the maintainer merges the PR and approves the nuget-release deployment.'
argument-hint: "[version, e.g. 1.1.0] | after [version]"
---

# Prepare a release

A release goes from `develop` through `release/X.Y` into `main`; merging that PR runs `nuget-release.yml`, which publishes every package, tags `v<version>` and creates the GitHub Release ([`docs/RELEASE-PROCESS.md`](../../../docs/RELEASE-PROCESS.md), [ADR-0008](../../../docs/adr/0008-branching-versioning-and-release.md)). This skill does everything up to that PR, and with `after`, everything after the publish. **It never publishes**: never run `dotnet nuget push` (denied), never create the tag or the Release, never merge into `main` or approve a deployment.

Hotfixes and security backports to a support branch `release/N.x` aren't covered: follow the hotfix procedure and "Support for the previous major version" in `docs/RELEASE-PROCESS.md` by hand.

Stop and report at the first failed check, with what failed and what would fix it. Don't work around a check. Repository: `milten89/OpenUrzednik.NET`; examples use bash.

## `/prepare-release [version]`

### 1. Starting point

```bash
git fetch origin --tags
git merge-base --is-ancestor origin/main origin/develop && echo "develop contains main"
gh run list -R milten89/OpenUrzednik.NET --commit "$(git rev-parse origin/develop)" --json workflowName,status,conclusion
gh api "repos/milten89/OpenUrzednik.NET/dependabot/alerts?state=open" --jq length
```

All of these must hold:

- `develop` contains `main`: the last back-merge is done.
- Every workflow run on `origin/develop`'s commit is `completed` with `success` (wait for one still running, such as CodeQL). `build.yml` runs only on PRs (the ruleset requires it before a merge) and inside `nuget-pre-release.yml`, so a merge that changed a package input shows "NuGet - pre-release"; one that changed only docs or CI may show just CodeQL.
- No open Dependabot alerts (`0`).
- The milestone named after the version has no open issues, and no open issue of type `Bug` has Priority Urgent or High:

  ```bash
  gh api repos/milten89/OpenUrzednik.NET/milestones --jq '.[] | select(.title == "<version>") | .open_issues'
  gh issue list -R milten89/OpenUrzednik.NET --state open --search 'type:Bug field.priority:urgent,high' --json number --jq '[.[].number]'
  ```

  The first prints `0` (nothing if the milestone doesn't exist: ask the user whether that's intended), the second `[]`.

### 2. Version

- **The version** is the argument, or `version` in `origin/develop`'s `version.json` without the suffix (`"1.1.0-preview.{height}"` → `1.1.0`). It has three parts and no suffix, and it is at least `1.0.0`. **The first release is the exception** ([`docs/RELEASE-PROCESS.md`](../../../docs/RELEASE-PROCESS.md#versioning)): `develop` carries `0.1.0-preview.{height}`, and the release is `1.0.0`. With no previous release tag, the default is `1.0.0`; any other version stops the skill and goes to the user.
- **Previous release:** `git tag -l "v*" --sort=-v:refname | grep -v -- '-' | head -1` (skips prerelease tags such as `v0.1.0-preview`).
- **Breaking changes:** if there is a previous release, list the merged PRs since then with `breaking-change`:

  ```bash
  gh pr list -R milten89/OpenUrzednik.NET --state merged --base develop --label breaking-change --limit 100 \
    --search "merged:>$(git log -1 --format=%cI <previous tag>)" --json number,title
  ```

  If any are listed, the version must raise the major (`1.4.0` → `2.0.0`). Otherwise stop and ask the user: a breaking change in a minor violates [ADR-0029](../../../docs/adr/0029-compatibility-policy-with-marked-caller-only-interfaces.md).
- **Above nuget.org:** the version must sort above every **listed** version of every package (`PACKAGES` in `scripts/check_nuget.py`: the packable projects and those still unpackable with a release marker):

  ```bash
  python .claude/skills/prepare-release/scripts/check_nuget.py before <version>
  ```

  It reads the registration API and compares in SemVer order (`1.1.0-preview.3` sorts below `1.1.0`). Any listed version that isn't below the release version stops the skill: it usually means an old preview is still listed, and unlisting is the maintainer's job. A package this release ships for the first time (step 3) prints `not on nuget.org`, which passes here; one whose marker names a later release prints `not in <version>` and isn't checked.

### 3. Release branch

```bash
git switch -c release/<major>.<minor> origin/develop
```

- `version.json`: set `"version"` to the release version; change nothing else.
- **Packages this release ships for the first time:** a `src/` project that stays unpackable on `develop` until a release keeps `<IsPackable>false</IsPackable>` and names that release in `<OpenUrzednikPackableFromRelease>` (the flat-file packages until 2.0.0, [#632](https://github.com/milten89/OpenUrzednik.NET/issues/632); `ProjectListsTest` checks the marker). Do this before the public API step: `ship_public_api.py` leaves the entries of an unpackable project unshipped.

  ```bash
  git grep -n "<OpenUrzednikPackableFromRelease>" -- 'src/*.csproj'
  ```

  For each project whose marker names this version, delete the `IsPackable` line, the marker line and the comment above them that names `/prepare-release`; keep its empty `PackageValidationBaselineVersion` and its comment (the back-merge after the release removes them, step 4 of `after`). Also delete the note line of its `README.md` (`> 🆕 **Not published yet:** …`) and `README.pl.md` (`> 🆕 **Jeszcze nieopublikowany:** …`) with the blank line before it. A marker that names a lower version stops the skill (a release that should have shipped it didn't); one that names a higher version stays, and this release's checks leave that package out (`check_packages.py` and `check_nuget.py` skip it). Afterwards `git grep -n "<OpenUrzednikPackableFromRelease><version><" -- src` prints nothing, and `git grep -nE "Not published yet:|Jeszcze nieopublikowany:" -- src` prints no line of these projects. Step 4's pack must then produce their packages and pass package validation.
- **Public API:** `python .claude/skills/prepare-release/scripts/ship_public_api.py` moves every package's `PublicAPI.Unshipped.txt` entries into its `PublicAPI.Shipped.txt` and leaves the unshipped files with their header only; a second run changes nothing. It stops without writing on a problem (an unshipped file without a shipped one, a `*REMOVED*` entry the shipped list lacks): fix it on `develop`. Then `dotnet build OpenUrzednik.Packages.slnf` must report no RS0016 or RS0017.
- Root `README.md` and `README.pl.md` (ADR-0009: the table is an informational part), the package table: `🧪 Preview` → `✅ Stable` for each published package, and `🆕 <major>.<minor>` → `✅ Stable` for each package this release ships for the first time (the state a new package has on `develop`, `/new-provider`); afterwards `git grep -n "🆕 <major>.<minor>" -- README.md README.pl.md` prints nothing. Drop text that only fits a preview ("The public API may still change", "API publiczne może się jeszcze zmienić", a "(preview)" after a client list). The package READMEs aren't edited here, except the note of the packages made packable above: their wording is checked in step 4.
- **ADRs** ([ADR-0022](../../../docs/adr/0022-record-architecture-decisions-frozen-at-release.md)): every ADR with `status: accepted` ships in this release. Set `status: released`, add `released-in: v<version>` under it, and change its row in `docs/adr/README.md` to `released (v<version>)`; change nothing else in the file. A `proposed` ADR on `develop` is a stop: ask the maintainer to accept or reject it first. Afterwards `git grep -lE '^status: (accepted|proposed)' -- 'docs/adr/[0-9]*.md'` must print nothing (numbered records only: `docs/adr/template.md` keeps `status: proposed` for new records, and is never changed here).
- Commit with explicit paths, `git add` and `git commit` as separate commands: `git add version.json README.md README.pl.md` plus the changed `docs/adr/` and `src/**/PublicAPI*.txt` files and the `.csproj`, `README.md` and `README.pl.md` files of the packages made packable above, message `Set the version to <version>`.
- **Release notes:** run `/release-notes <version> <commit>`, where `<commit>` is the full id of `origin/develop` the branch was made from: the branch isn't pushed yet, and the merged PRs are the same. Then commit `docs/release-notes/v<version>.md` (explicit path). `/release-notes` also checks that every PR in the range has a release label.

### 4. Checks on the branch

Run them in order; on Windows, add the net472 test run.

```bash
dotnet build OpenUrzednik.slnx -p:TreatWarningsAsErrors=true
dotnet test OpenUrzednik.slnx -f net10.0
dotnet test OpenUrzednik.slnx -f net472            # Windows only
dotnet format whitespace OpenUrzednik.slnx --verify-no-changes
dotnet format style OpenUrzednik.slnx --verify-no-changes
rm -rf artifacts/release
dotnet pack OpenUrzednik.Packages.slnf -c Release -o artifacts/release \
  -p:ContinuousIntegrationBuild=true -p:PublicRelease=true
python .claude/skills/prepare-release/scripts/check_packages.py artifacts/release <version>
```

- The pack also runs package validation; it must pass with no new suppression. `check_packages.py` checks that the folder holds exactly the packages of `PACKAGES` in `scripts/check_nuget.py`, the ones made packable in step 3 included and those whose marker names a later release left out.
- `check_packages.py` checks every `.nupkg`: the exact version, `releaseNotes` linking `…/releases/tag/v<version>`, the icon, a Description starting with "Unofficial", no preview wording in the packed README (a `Not published yet:` note left from step 3 included), and repository links on `main`. Each line it prints is a problem; fix it on `develop` (a normal PR), not on the release branch, unless the fix is the release's own (version, README table).
- `git diff origin/develop --stat` lists only `version.json`, `README.md`, `README.pl.md`, the notes file, step 3's ADR status and index changes in `docs/adr/`, the `PublicAPI*.txt` files of step 3's public API move, and the `.csproj` and README files of the packages step 3 made packable; `git grep -n "🆕 <major>.<minor>" -- README.md README.pl.md` still prints nothing.

### 5. Confirm, push and open the PR

Show the user, in one message: the version, the previous release, the check results, the diff summary and the notes file. Ask **once** for confirmation. After a clear yes:

```bash
git push -u origin release/<major>.<minor>
gh pr create -R milten89/OpenUrzednik.NET --base main --head release/<major>.<minor> \
  --label skip-changelog --title "Release <version>" --body-file <scratch body file>
```

The body lists, as a checklist for the maintainer: the milestone, the notes file, the check results, the `mutation` check (ADR-0028; a few minutes; required on `main` and `release/*.x` through the `release-mutation` ruleset, `docs/GITHUB-SETUP.md`), and the steps after the merge (merge with a merge commit; approve the `nuget-release` deployment; then `/prepare-release after`). Release PRs don't close issues (`Closes` works only on the default branch): the maintainer moves the milestone's issues to Done.

### 6. Stop

Tell the user the PR link and that the next steps are theirs: wait for the `mutation` check, merge (merge commit) and approve the deployment in Actions. If `mutation` fails, report the failing shards and the undetected mutants from their job summaries, and stop: the release waits for tests that kill them.

## `/prepare-release after [version]`

Run after `nuget-release.yml` finished. The version is the argument, or the one in `origin/main`'s `version.json`.

1. **Published:** `python .claude/skills/prepare-release/scripts/check_nuget.py after <version>` reports the version listed for each package in `PACKAGES`, except one whose marker names a later release (it prints `not in <version>`). The index can lag a few minutes behind the publish: wait and retry before reporting a failure.
2. **Smoke test** in a new folder in the scratchpad (not in the repo), before the back-merge is merged, while `develop` previews still sort below the release:

   ```bash
   dotnet new console -o <scratch>/smoke && cd <scratch>/smoke
   dotnet add package OpenUrzednik.Nbp --prerelease
   dotnet add package OpenUrzednik.MF.WhiteList.DependencyInjection --prerelease
   dotnet add package OpenUrzednik.MF.WhiteList.FlatFile.Hosting --prerelease
   ```

   The resolved versions in the `.csproj` must be the release version (the White List DI package also pulls in `OpenUrzednik.MF.WhiteList`, `OpenUrzednik.Transport.Http` and `OpenUrzednik.Core`, and the flat-file hosting package `OpenUrzednik.MF.WhiteList.FlatFile.DependencyInjection` and `OpenUrzednik.MF.WhiteList.FlatFile`: `dotnet list package --include-transitive` after the build shows them), and `dotnet build` must succeed. Another version means a higher one is still listed or resolvable (for 1.0.0, an old `1.0.N-preview`): report it to the maintainer.
3. **Tag and Release:** `git ls-remote --tags origin v<version>` points at the release PR's merge commit (`gh pr view <n> --json mergeCommit`), and `gh release view v<version> -R milten89/OpenUrzednik.NET` has the notes file as its body.
4. **Back-merge**, exactly as in `docs/RELEASE-PROCESS.md` ("Back-merge after a release or hotfix"), including its public API step (keep `main`'s `PublicAPI.Shipped.txt`, keep in `PublicAPI.Unshipped.txt` only `develop`'s lines that Shipped lacks, and build with no RS0016/RS0017): `merge/v<version>` from `origin/main`, merge `origin/develop` without committing, set `version.json` to the next minor (`"<major>.<minor+1>.0-preview.{height}"`, unless `develop` already carries a higher version), and check `git diff origin/develop -- version.json` shows only that change. Set `PackageValidationBaselineVersion` in `src/Directory.Build.props` to the released version, remove the empty `PackageValidationBaselineVersion` of every package this release published for the first time, together with its comment, check with `uv run .github/scripts/package_guard.py` (CI runs it too), run `dotnet pack OpenUrzednik.Packages.slnf -c Release -p:ApiCompatGenerateSuppressionFile=true` to drop the suppressions the new baseline no longer needs, and check with `git diff -- src` that the suppression files only lost entries (delete one that ends up empty; a new entry is a real break: stop and report it). Then `dotnet pack OpenUrzednik.Packages.slnf -c Release` must pass. Commit, then ask the user once before pushing and opening the PR into `develop` (label `skip-changelog`, merged with a merge commit).

Report each step's result. Failed steps are the maintainer's to decide: never re-publish, delete a tag or edit the Release.
