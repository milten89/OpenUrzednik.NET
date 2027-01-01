# GitHub repository configuration

The intended configuration of `milten89/OpenUrzednik.NET` on GitHub. The decision behind it is [ADR-0008](adr/0008-branching-versioning-and-release.md). Settings that live outside the repository are listed here so they can be checked and recreated. If you change a setting on GitHub, update this file in the same PR.

Check the live state with `gh`:

```bash
gh api repos/milten89/OpenUrzednik.NET --jq '{default_branch,allow_squash_merge,allow_merge_commit,allow_rebase_merge,delete_branch_on_merge,security_and_analysis}'
gh api repos/milten89/OpenUrzednik.NET/rulesets/20632755
gh api repos/milten89/OpenUrzednik.NET/environments
```

## General

| Setting | Value |
|---|---|
| Default branch | `develop` |
| Merge methods | merge commits only (squash and rebase disabled) |
| Default merge commit message | GitHub's default ("Merge pull request #N from …") |
| Automatically delete head branches | on |
| Actions: default `GITHUB_TOKEN` permissions | read |
| Actions: allow GitHub Actions to approve PRs | off |

## Ruleset `protected-branches` (id 20632755)

Targets `refs/heads/main`, `refs/heads/develop` and the support branches `refs/heads/release/*.x` ([`RELEASE-PROCESS.md`](RELEASE-PROCESS.md#support-for-the-previous-major-version)). Enforcement: active.

| Rule | Configuration |
|---|---|
| Restrict deletions | on |
| Block force pushes | on |
| Require a pull request | 0 approvals, CODEOWNERS review, dismiss stale approvals, resolve all conversations, allowed merge method: merge |
| Required status checks (strict, up to date; not enforced when a branch is created, `do_not_enforce_on_create`, so a support branch can be made from a release tag) | `build (net10.0)`, `test (net472)`, `aot (net10.0)`, `format`, `dependency-review`, `release-label` |
| Code scanning | CodeQL: alerts threshold `errors`, security alerts `high_or_higher` |
| Bypass | Repository role **Admin**, mode **pull requests only** (the maintainer can merge their own PRs, but cannot push directly) |

> ⚠️ Required status checks are matched by **job name**; `RequiredChecksTest` (`tests/OpenUrzednik.Architecture.Tests`) reads the "Required status checks" rows of this file and fails when no workflow job has one of the names, so keep the rows in sync with the rulesets. Job names are defined in `.github/workflows/build.yml` (`build (<tfm>)`, from the matrix, `test (net472)` and `aot (net10.0)`), `format.yml` (`format`), `dependency-review.yml` (`dependency-review`) and `release-label.yml` (`release-label`). Renaming a job or changing the TFM matrix (e.g. adding netstandard2.0 or dropping a .NET target) requires updating this ruleset, or every PR is blocked:
>
> ```bash
> gh api repos/milten89/OpenUrzednik.NET/rulesets/20632755 > ruleset.json   # edit required_status_checks, then:
> gh api -X PUT repos/milten89/OpenUrzednik.NET/rulesets/20632755 --input ruleset.json
> ```

Every required check, and CodeQL, runs on PRs into `develop`, `main` and `release/*.x`, so release PRs (`release/X.Y` → `main`) and backports into a support branch can satisfy every required check.

Not used:
* **Restrict updates:** it made every merge an admin bypass, because only bypass actors could update the branches. The pull request rule already blocks direct pushes.
* **Code quality rule:** GitHub Code Quality isn't available for this repository (`gh api repos/milten89/OpenUrzednik.NET/code-quality/setup` returns 404), so the rule never blocked anything. CodeQL runs the `security-and-quality` query suite instead, with the query filters in `.github/codeql/codeql-config.yml` ([ADR-0030](adr/0030-build-time-code-quality-gate.md)), and the code scanning rule enforces its results.
* **Require linear history:** it forbids merge commits, which every PR uses ([ADR-0008](adr/0008-branching-versioning-and-release.md)).
* **Require signed commits:** tried on 2026-10-04 and removed the same day: with it, PRs whose branch commits weren't signed couldn't be merged.

## Ruleset `release-mutation`

Targets `refs/heads/main` and `refs/heads/release/*.x`: the branches releases are published from. It requires one status check, `mutation` (the last job of `.github/workflows/mutation.yml`, which fails unless every mutation shard passed), on every release, hotfix and backport PR ([ADR-0028](adr/0028-mutation-testing-in-shards-of-at-most-10-minutes.md)). It is a separate ruleset because `protected-branches` also targets `main`, where the check must wait for 1.1.0 (below).

| Setting | Value |
|---|---|
| Enforcement | active |
| Required status checks (strict, up to date; `do_not_enforce_on_create`, as in `protected-branches`) | `mutation` (GitHub Actions) |
| Bypass | Repository role **Admin**, mode **pull requests only**, as in `protected-branches` |

Created on 2026-12-06 (id 28893790), while the 1.1.0 release PR was open, so that PR already waited for `mutation`. A hotfix branched from `v1.0.0` has no `mutation.yml`, so its PR into `main` never gets the check and merges only with the admin bypass; fixes go to the latest minor anyway ([ADR-0013](adr/0013-version-support-policy.md)). A support branch `release/N.x` made from a later tag has the workflow, so its backport PRs get the check. Check it with `gh api repos/milten89/OpenUrzednik.NET/rulesets` (the id is listed there). The workflow also runs every Monday on `develop` and on demand (`workflow_dispatch`); those runs aren't required checks.

## Ruleset `develop-mutation`

Targets `refs/heads/develop`. It requires `mutation` on every PR into `develop` ([ADR-0028](adr/0028-mutation-testing-in-shards-of-at-most-10-minutes.md)). There the workflow runs only the shards the PR's changes affect (`tests/Mutation/run.py --changed-since`); a shard runner with none skips its setup and passes, so the check always reports and a PR that touches no shard's code waits only seconds. It is separate from `protected-branches`, which also targets `main`, and from `release-mutation`, which can't exist before 1.1.0.

| Setting | Value |
|---|---|
| Enforcement | active |
| Required status checks (strict, up to date) | `mutation` (GitHub Actions) |
| Bypass | Repository role **Admin**, mode **pull requests only**, as in `protected-branches` |

Create it once the PR that adds `develop` to the workflow's `pull_request` branches ([#280](https://github.com/milten89/OpenUrzednik.NET/issues/280)) is merged: a PR opened before that has no `mutation` run, and needs an update from `develop` to get one.

## Environments

| Environment | Deployment branches | Protection |
|---|---|---|
| `nuget-pre-release` | `develop` | none (a merge to `develop` that changes a package input publishes previews) |
| `nuget-release` | `main`, `release/*.x` | required reviewer: `milten89` |

Both use NuGet trusted publishing (OIDC via `NuGet/login`). The secret `NUGET_USER` holds the nuget.org user name.

> ⚠️ The nuget.org policies below match the **workflow file name** and the **environment name**. Renaming `nuget-pre-release.yml`, `nuget-release.yml` or either environment breaks publishing until the policy is updated on nuget.org.

## nuget.org trusted publishing

Set on nuget.org → account menu → **Trusted Publishing**. All packages are owned by the nuget.org account `milten89`.

| Policy | Workflow | Environment | Packages | Scope |
|---|---|---|---|---|
| OpenUrzednik.net pre-release | `nuget-pre-release.yml` | `nuget-pre-release` | `OpenUrzednik.*` | push new packages and package versions |
| OpenUrzednik.net release | `nuget-release.yml` | `nuget-release` | `OpenUrzednik.*` | push new packages and package versions |

Both trust publisher GitHub Actions, repository owner `milten89` (id 9992006) and repository `OpenUrzednik.NET` (id 1304343799). Neither may unlist or relist versions; unlisting is done by hand with a short-lived API key.

## nuget.org ID prefix reservation

The package ID prefix `OpenUrzednik.*` is reserved for the account `milten89` (requested in [#106](https://github.com/milten89/OpenUrzednik.NET/issues/106), granted on 2026-11-03 by nuget.org's confirmation email). Only that account can push a new package whose ID starts with `OpenUrzednik.`, and nuget.org shows a verified mark next to each such package. A new package therefore needs no extra request, but it must be pushed from `milten89`, which the trusted-publishing policies above do. See [Package ID prefix reservation](https://learn.microsoft.com/nuget/nuget-org/id-prefix-reservation).

To check it, look for the verified mark on a package page, or ask the search API (its URL is the `SearchQueryService` entry in `https://api.nuget.org/v3/index.json`): `?q=owner:milten89&prerelease=true&semVerLevel=2.0.0` lists every listed package with `verified: true`.

## Security

| Setting | Value |
|---|---|
| Private vulnerability reporting | on (linked from `SECURITY.md` and the issue chooser) |
| Dependabot alerts | on |
| Dependabot security updates | on, grouped; a PR that pins a vulnerable transitive package per project is closed and the fix made by hand (`.github/dependabot.yml`, `.claude/rules/dependencies.md`, #421) |
| Dependabot version updates | `.github/dependabot.yml` (weekly, NuGet + GitHub Actions, target `develop`); version updates of `*.Abstractions` are ignored (ADR-0024); a vulnerability in one always shows as a Dependabot alert |
| Secret scanning | on |
| Push protection | on |
| Secret scanning: non-provider patterns, validity checks | not available (`disabled` in `security_and_analysis`): the settings page of a personal account's public repository doesn't offer them; they need GitHub Secret Protection on an organization |
| Code scanning | CodeQL Advanced workflow (`.github/workflows/codeql.yml`), query suite `security-and-quality` with the query filters in `.github/codeql/codeql-config.yml`, and on `develop` a step (`advanced-security/dismiss-alerts`) that dismisses the alerts suppressed in source with `// codeql[…]`; zizmor's audit of the workflows and `dependabot.yml` from the `scripts` job (`.github/workflows/scripts.yml`, category `zizmor`; the job also fails on a finding) |
| Dependency review | `.github/workflows/dependency-review.yml`: fails a PR that adds a package with a known vulnerability of moderate severity or higher |

Workflow hardening: all third-party actions are pinned to a commit SHA, with the version in a trailing comment (Dependabot updates both). Dependabot proposes a version only once it is 14 days old (`cooldown` in `.github/dependabot.yml`; security updates aren't delayed). Workflows declare least-privilege `permissions`, and every checkout sets `persist-credentials: false` (the release job creates its tag through the API). Publishing workflows queue instead of cancelling.

## Labels

Release notes (`.github/release.yml`) group PRs by the **release labels**; every PR has at least one, which the `release-label` workflow (`.github/workflows/release-label.yml`) checks. It reads the labels from `.github/release.yml`, so a new release label goes only there. It reads the PR's current labels with `gh api repos/<owner>/<repo>/pulls/<n>` when the job runs, never the event's own list: `opened` and `labeled` arrive together, and the second run waits for the first instead of cancelling it (#417); each run reads the labels the PR has when it runs (#376). A re-run after adding a label passes. Release labels go on PRs only, chosen for what the PR changed; an issue's kind is its [issue type](#issue-types). The same job fails a PR labelled `bug` that changes nothing under `tests/` and has no `No regression test: <why>` line in its body (#406, #407); it also runs when the body is edited.

| Label | Color | Use |
|---|---|---|
| `breaking-change` | `#B60205` | Release label: public API or behaviour break, needs a major version |
| `enhancement` | `#a2eeef` | Release label: new feature (GitHub default) |
| `bug` | `#d73a4a` | Release label: something doesn't work (GitHub default) |
| `documentation` | `#0075ca` | Release label: docs only (GitHub default) |
| `dependencies` | `#0366D6` | Release label: dependency updates (Dependabot) |
| `ci` | `#5319E7` | Release label: CI workflows and tooling (Dependabot's Actions updates) |
| `skip-changelog` | `#EEEEEE` | Release label: exclude the PR from release notes |
| `maintainer-only` | `#D93F0B` | Only the maintainer can do it; agents don't start, change or close it |
| `area:core` | `#1D76DB` | Affects `OpenUrzednik.Core` |
| `area:http` | `#1D76DB` | Affects the shared HTTP layer (`src/Http`) or `OpenUrzednik.Transport.Http` |
| `area:release` | `#1D76DB` | Versioning, packaging, NuGet publishing, release notes |
| `area:repo` | `#1D76DB` | GitHub settings, community files, agent instructions |
| `area:telemetry` | `#1D76DB` | Telemetry contract, `OpenUrzednik.Diagnostics`, `OpenUrzednik.Extensions.Logging` |
| `provider:nbp` | `#FBCA04` | Affects `OpenUrzednik.Nbp` |
| `provider:white-list` | `#FBCA04` | Affects `OpenUrzednik.MF.WhiteList` (and its variants) |
| `provider:flat-file` | `#FBCA04` | Affects `OpenUrzednik.MF.WhiteList.FlatFile` |
| `provider-proposal` | `#C5DEF5` | Proposal for a new provider (issue form) |
| `question` | `#d876e3` | A question rather than a change (GitHub default); the question form applies it |

GitHub's other default labels (`good first issue`, `help wanted`, `duplicate`, `invalid`, `wontfix`) were deleted on 2026-12-07: a duplicate or a rejected issue is closed as "not planned" with a comment instead.

Every provider, and every variant package of one ([ADR-0016](adr/0016-next-providers-and-package-naming.md)), has a `provider:<name>` label (`<name>` in kebab case, color `#FBCA04`, "Affects `<package>`"), created when it is proposed (`/triage`), or by `/new-provider` if that was skipped. It goes on the proposal and on every issue and PR connected with it; a variant's items carry the base provider's label too.

## Issue types

Every issue has an issue type, set by the form or at triage; PRs have none. The types belong to the account `milten89` (Settings → Issue types), so they apply to all its repositories.

| Type | Use |
|---|---|
| `Bug` | Something doesn't work (GitHub's default type); the bug form sets it |
| `Feature` | New functionality or a change to it (GitHub's default type); the feature and provider proposal forms set it |
| `Task` | Any other work: docs, CI, dependencies, refactoring, repository settings (GitHub's default type) |
| `Epic` | A parent issue grouping a body of work ([Epics](#epics)); a custom type of the account, created in the web UI (Settings → Issue types; the API needs the `user` scope) |
| `Spike` | Time-boxed research: a benchmark, or "what's the best way to implement X"; the spike form sets it. It ends in findings, not merged code: a comment with the results (BenchmarkDotNet numbers in the issue), a recommendation, and an ADR or follow-up issues when the answer is a decision; then it closes. Code written for a spike isn't merged as is. A custom type of the account, like `Epic` |

```bash
uv run .github/scripts/project.py triage <n> --type Bug            # set or change the type
gh issue edit <n> -R milten89/OpenUrzednik.NET --type Bug          # the maintainer's, for a maintainer-only or closed issue project.py refuses; not an agent's way round a refusal
gh issue list -R milten89/OpenUrzednik.NET --search "type:Epic"    # find issues of a type
```

A trivial fix (about 5–10 changed lines, no public API, no ADR, not a hotfix or a security fix) may go straight into a PR without an issue; its PR body describes the problem. Agents use this only for fixes the maintainer asks for (`/start-issue`).

## Milestones

A release is a milestone named after its version (`1.0.0`). Its description says what the release is for, and the order or rules its issues follow when there are any (`2.0.0`). It holds only the issues that must be closed before that release PR opens, all of them Priority Urgent or High; nice-to-haves stay outside. A bug with Priority Urgent or High goes into the next release's milestone. The release PR opens only when the milestone has no open issues:

```bash
gh api repos/milten89/OpenUrzednik.NET/milestones --jq '.[] | select(.title == "1.0.0") | .open_issues'
```

## Epics

An issue has at most one milestone, which says when it ships. What it belongs to is its **parent issue**: a body of work (a provider's package, a feature area) is an issue of type `Epic`, whose sub-issues are the work, in the order its body gives. A release is not an epic: its milestone groups its issues, and the milestone's description holds any order or rules ([Milestones](#milestones)). An epic closes when all its sub-issues are done; it can span several milestones and has the milestone of its last part, if any. The project shows GitHub's "Parent issue" and "Sub-issues progress" fields (built-in fields, made visible in a view through the web UI: + → the field). Sub-issues are attached in the web UI or through the API:

```bash
uv run .github/scripts/project.py triage <n> --parent <epic>      # replaces another parent the issue has
# the maintainer's, for a maintainer-only or closed issue project.py refuses (not an agent's way round a refusal):
gh api graphql -f query='mutation($p:ID!,$c:ID!){addSubIssue(input:{issueId:$p,subIssueId:$c}){issue{number}}}' \
  -f p="$(gh issue view <epic> -R milten89/OpenUrzednik.NET --json id --jq .id)" \
  -f c="$(gh issue view <n> -R milten89/OpenUrzednik.NET --json id --jq .id)"
```

## Project

Work is tracked in the public project [OpenUrzednik.NET](https://github.com/users/milten89/projects/2) (user project 2 of `milten89`, linked to the repository). The rules for agents are in the `/start-issue` skill (`.claude/skills/start-issue/SKILL.md`). Fields, items and view filters can be set through the API; view grouping, sorting and the built-in workflows only in the web UI, so they are recorded here to make the project recreatable.

```bash
gh project view 2 --owner milten89
gh project field-list 2 --owner milten89
gh api graphql -f query='query{user(login:"milten89"){projectV2(number:2){views(first:20){nodes{name layout filter groupByFields(first:5){nodes{... on ProjectV2FieldCommon{name}}} verticalGroupByFields(first:5){nodes{... on ProjectV2FieldCommon{name}}} sortByFields(first:5){nodes{direction field{... on ProjectV2FieldCommon{name}}}}}} workflows(first:20){nodes{name enabled}}}}}'
```

Reading or changing the project needs the `project` scope on the `gh` token (`gh auth refresh -s project`). Agents read and set an issue's status, project and issue fields with `.github/scripts/project.py` (`ready`, `list`, `show`, `start`, `status`, `triage`, `new`, `note`; `/start-issue` and `/triage`), which looks every id up by name, refuses a `maintainer-only` or closed issue, a status that closes the issue (`Done`, `Not planned`, `Duplicate`), and `In progress` or `In review` while 3 other issues hold a slot (`/start-issue`), and prints the writes with `--dry-run`.

### Fields

Status is GitHub's **issue status** ([docs](https://docs.github.com/en/issues/tracking-your-work-with-issues/learning-about-issues/about-issue-statuses), a public preview): stored on the issue, with fixed names. The project's own Status field has an option for each of them and is synced with it ([Workflows](#workflows)), so a card moved on the board changes the issue and the other way round. `project.py` reads and sets only the issue's status, and every command first checks that GitHub still has all its names (`STATUSES` in the script); the last lines of `project.py list` name the issues whose board shows another one. Issue search finds it (`is:open status:todo`).

The project's own field is Seq. Priority, Effort and Target date are **issue fields** ([docs](https://docs.github.com/en/issues/tracking-your-work-with-issues/using-issues/managing-issue-fields)): defined on the account `milten89` (Settings → Planning → Issue fields), stored on the issue, visibility public, and added to the project as columns. Issue search finds them (`is:open field.priority:high`, `field.effort:l`); `gh project item-list` doesn't return them, so `project.py` reads and sets them through GraphQL (the repository's `issueFields` and the `setIssueFieldValue` mutation).

| Field | Kind | Type | Values |
|---|---|---|---|
| Status | issue status, synced with the project's field | single select | `Draft` (new; not sorted yet), `Backlog` (accepted; blocked or not next), `Todo` (approved to start by the maintainer; no open blockers), `In progress` (branch or draft PR open, or waiting on an outside party), `In review` (its PR is ready for review; it waits for the maintainer once it is also green, without conflicts and without open alerts), and for a closed issue `Done` (merged or completed), `Not planned` or `Duplicate` |
| Priority | issue field | single select | `Urgent` (harm now or a calendar deadline), `High` (needed for the next release), `Medium` (should do; may slip), `Low` (later, or after the release). Views sort by the options' order, not by name |
| Seq | project | number | Execution order of the work, leaving room to insert (new items take free numbers between their neighbours) |
| Effort | issue field | single select | Maintainer effort to review or do it: `XS` (< 15 min), `S` (< 30 min), `M` (about 1 h), `L` (several hours) |
| Target date | issue field | date | Only for calendar deadlines |

The ids, for reference (`project.py` looks them up by name): project `PVT_kwHOAJh3Rs4BnebI`, Status field `PVTSSF_lAHOAJh3Rs4BnebIzhmC35A`. The issue statuses' REST ids (`gh api repos/milten89/OpenUrzednik.NET/planning-statuses`): `Draft` 0, `Backlog` 2, `Todo` 3, `In progress` 4, `In review` 8, `Done` 5, `Not planned` 6, `Duplicate` 7. Issue fields: Priority `IFSS_kgDOAwp7qg` (`Urgent` `IFSSO_kgDOBVM4Yw`, `High` `IFSSO_kgDOBVM4ZA`, `Medium` `IFSSO_kgDOBVM4ZQ`, `Low` `IFSSO_kgDOBVM4Zg`), Effort `IFSS_kgDOAwp7qw` (`XS` `IFSSO_kgDOBVM4Zw`, `S` `IFSSO_kgDOBVM4aA`, `M` `IFSSO_kgDOBVM4aQ`, `L` `IFSSO_kgDOBVM4ag`), Target date `IFD_kgDOAwp7sA`.

Dependencies between issues use GitHub's native "blocked by" relationships, not a field. The release an issue belongs to is its milestone, and the body of work its parent issue ([Epics](#epics)); the fields `Phase` and `Plan` of the 1.0 plan were removed after 1.1.0 (#384), and Priority, Size and Due moved to the issue fields Priority, Effort and Target date (#394).

### Views

Sorts are ascending unless marked ↓; for a single-select field, ascending follows the options' order (Priority: `Urgent` first; Effort: `XS` first).

| # | View | Layout | Filter | Group / columns | Sort |
|---|---|---|---|---|---|
| 1 | Next | Table | `is:issue is:open status:Todo,"In progress","In review"` | Status | Priority, Seq |
| 2 | Board | Board | `is:issue is:open` | columns: Status | Priority, Seq |
| 3 | Maintainer | Table | `is:open label:maintainer-only` | Status | Target date, Effort |
| 4 | Review queue | Table | `is:pr is:open` | — | Updated |
| 5 | Release 2.0 | Table | `is:issue milestone:2.0.0` | — | Seq |
| 6 | Deadlines | Table | `is:open has:"target date"` | — | Target date |
| 7 | Triage | Table | `is:issue is:open status:Draft` | — | Created ↓ |

The release view shows the next release's milestone, done issues included; after a release, rename it and change its filter to the next milestone.

### Workflows

Set in the web UI (project → ⋯ → Workflows). The Free plan allows one auto-add workflow.

| Workflow | Setting |
|---|---|
| Sync with issue status (under "Statuses") | On |
| Auto-add to project | Repository `milten89/OpenUrzednik.NET`, filter `is:issue,pr is:open` |
| Item added to project | Issues → Status `Draft` |
| Item reopened | Issues → Status `Backlog` |
| Item closed | Issues and pull requests → Status `Done` |
| Pull request merged | Status `Done` |
| Pull request linked to issue | The issue → Status `In progress` |
| Auto-close issue | Status changed to `Done` → close the issue (the sync closes it too, also for `Not planned`) |
| Auto-archive items | `is:pr is:closed updated:<@today-2w` |
| Auto-add sub-issues to project | On (default) |
| Code changes requested, Code review approved | Off |

With the sync on, the workflows that set an issue's Status set the option that matches the issue's own status instead of the one in the table, which applies to pull requests and when no option matches ([docs](https://docs.github.com/en/issues/tracking-your-work-with-issues/learning-about-issues/about-issue-statuses#syncing-statuses-with-projects)). Turning the sync on changes no item by itself: each one follows at the next change of its status.

GitHub changes an open issue's status itself, without `project.py`'s check that one of the 3 slots is free (`/start-issue`): a linked draft PR moves it to `In progress`, a linked PR that is ready for review to `In review`, and back to `In progress` when the last such PR becomes a draft again, is closed without a merge or is unlinked. It looks at neither the checks nor conflicts. Assigning a person moves an issue from `Backlog` to `Todo`. Closing one sets `Done`, `Not planned` or `Duplicate` by the reason, and reopening it sets `Backlog`.

Two more statuses come from this repository: `.github/workflows/issue-status.yml` makes a new issue a `Draft` ([Intake](#intake)), and `project.py new` creates its issues as `Draft`.

### Intake

Every new issue starts as `Draft`. GitHub gives it `Backlog`, and the project can't give it another status while the sync is on, so the workflow `.github/workflows/issue-status.yml` (on `issues: opened`) sets `Draft`; an issue opened with another status than `Backlog` (`project.py new`, or one chosen in the web form) keeps it. When the workflow fails, the issue stays in `Backlog`: set it to `Draft` by hand. Issues arrive in the project through auto-add. PRs, Dependabot's included, are added without a Status and show in the Review queue view. Security reports never arrive (they stay private, see `SECURITY.md`). The maintainer, or an agent with the `/triage` skill and the maintainer's approval of its proposal, sets the issue type, labels, status and fields, puts an Urgent or High bug into the next milestone, and moves provider proposals to `Backlog` with Priority Low. Only the maintainer decides that an issue moves to `Todo`; assigning a person to it, which moves it there from `Backlog`, counts as that decision, and agents assign nobody. An agent sets `Todo` without asking in two cases, where the maintainer has decided already: an issue opened for work the maintainer asked for (`/triage`), and an issue whose benchmark is prepared and waits for a free machine, which goes back to `Todo` (`/start-issue`).
