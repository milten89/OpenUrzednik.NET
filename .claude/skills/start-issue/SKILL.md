---
name: start-issue
description: Propose the next OpenUrzednik.NET issue and start it once the maintainer answers - list the Todo issues without maintainer-only by Priority, then Seq, check that no open issue blocks it and that one of the 3 slots is free, and set its Status to In progress; also the rules for which project and issue fields an agent may change, and the PR rules that follow (one issue per PR, Closes line, release label). Use when asked to start an issue or an epic, pick the next work, when a slot is free and the next Todo issue can be proposed, when opening the PR, and when you find a problem outside the issue.
argument-hint: "[issue number]"
---

# Start an issue

Work is tracked in this repository's issues and in the public project [OpenUrzednik.NET](https://github.com/users/milten89/projects/2); its fields, views and workflows are described in [`docs/GITHUB-SETUP.md`](../../../docs/GITHUB-SETUP.md#project). Status is the issue's own status (GitHub's `Draft`, `Backlog`, `Todo`, `In progress`, `In review`), and the board follows it. The issue body is the specification of the work.

- Take open issues with Status `Todo` and without the `maintainer-only` label, by Priority, then Seq.
- **Move an issue to `Todo`, or assign a person to an issue, only after the maintainer has explicitly confirmed it for that issue.** `Todo` means that the maintainer approved the start, and assigning a person makes GitHub move a `Backlog` issue to `Todo`, which counts as the same approval. Two kinds of issues are confirmed already, for the move to `Todo` only, not for assigning a person: an issue opened for work the maintainer asked for (`/triage`), and an issue whose benchmark is prepared and waits for a free machine, which goes back to `Todo` because the maintainer approved it before (below).
- **Ask the maintainer before every start**, also when a slot is free or a PR was just merged: propose the next issue and wait for the answer. The order is Priority, then Seq, also when the issue touches the same files as an open PR; name the conflicts you expect in the proposal (`/delegate`, "Before you spawn").
- **At most 3 issues hold a slot**, `In progress` and `In review` counted together. GitHub moves an issue to `In review` when its PR is ready for review, whatever its checks say, and back to `In progress` when the PR becomes a draft again. An issue frees its slot when its PR is ready for the maintainer: open, not a draft, without conflicts with its base, green, and without an open code-scanning alert (CodeQL or zizmor; alerts that can't be read count as open). A PR that an agent is still fixing is a draft (`/delegate`), so its issue keeps the slot, and a PR that gets a conflict or an alert later takes the slot again. GitHub doesn't link a PR into `main` or `release/N.x` by its `Closes` line, so its issue keeps the slot until the maintainer moves the issue or links the PR to it by hand. `maintainer-only` issues don't count. `project.py start` refuses when every slot is taken and lists the issues that hold one and why, and so does any other `project.py` command that would set `In progress` or `In review`. Never set them another way; only the maintainer lifts the limit. GitHub itself moves the issue of a linked PR without this check: when that makes a fourth one hold a slot, start nothing and move nothing back.
- An issue whose benchmark is prepared and only waits for a free machine goes back to `Todo` (`uv run .github/scripts/project.py status <n> Todo`); starting it again is a start like any other.
- Before you start, check that no open issue blocks it: `project.py ready` and `project.py show <n>` list the blockers, and `project.py start <n>` refuses an issue with an open one, or whose Status isn't `Todo` (commands below). A refusal is the maintainer's to lift.
- When you start, set the issue's Status to `In progress`. That is the only field you change, and GitHub sets `In review` and `Done` from the PR: never set `Done`, `Not planned` or `Duplicate` (each closes the issue), Seq, the issue fields (Priority, Effort, Target date), or the issue's type, milestone, parent issue and labels unless asked.
- One issue per PR. The PR body starts with `Closes #<n>`. The exception is a trivial fix the maintainer asks for (about 5–10 changed lines; no public API, no ADR, not a hotfix or a security fix): it may go without an issue, and the PR body describes the problem instead. A problem you find on your own follows the next rule.
- **A problem outside the issue, found during the implementation or a review**, also one that has nothing to do with the PR's topic:
  - Its fix changes no behaviour (tests, docs, comments, agent instructions, renames; small as `/delegate`'s "Big or small" defines it): fix it in the current PR, in a commit of its own, without an issue.
  - Its fix changes behaviour: ask the maintainer with `AskUserQuestion` whether it goes into this PR or a new issue, and give an estimate of how big the change will be (files and lines).
  - A hotfix or backport PR holds only its fix: a small find goes into the next normal PR into `develop` instead.
  - The PR body lists the fixes outside the issue in a section of their own.
  - A new issue starts as `Draft` and is sorted with `/triage`, after the maintainer approves. An issue opened for work the maintainer asked for is triaged at once (`/triage`, last section).
  - A vulnerability goes into no public issue or PR: report it privately ([`SECURITY.md`](../../../SECURITY.md)).
- When you open the PR, give it at least one release label from `.github/release.yml` (`gh pr create --label <label>`) for what the PR changed, normally the one the `reviewer` agent proposes; the `release-label` check fails a PR without one. Issues carry no release label: their kind is the issue type (`Bug`, `Feature`, `Task`, `Spike`, `Epic`; [`docs/GITHUB-SETUP.md`](../../../docs/GITHUB-SETUP.md#issue-types)).
- Never start, change or close a `maintainer-only` issue.
- Release and hotfix PRs target `main` (backports a support branch `release/N.x`), where `Closes` doesn't close the issue. The maintainer moves those issues to `Done`, which closes them.

`project.py` needs the `project` scope (`gh auth refresh -s project`): Seq is the project's field. Priority, Effort and Target date are **issue fields** (on the issue, not in the project; [`docs/GITHUB-SETUP.md`](../../../docs/GITHUB-SETUP.md#fields)), which `gh project item-list` doesn't return. `.github/scripts/project.py` reads and sets the Status and both kinds of fields and looks every id up by name; it refuses to change a `maintainer-only` issue, and `--dry-run` prints the writes instead of running them:

```bash
uv run .github/scripts/project.py ready       # Todo issues without maintainer-only, by Priority, then Seq, with their open blockers
uv run .github/scripts/project.py show <n>    # the issue's type, Priority, Effort, Seq, Status, labels, milestone, parent, blockers
uv run .github/scripts/project.py show <n> --json   # the same as JSON, with the author, body and every comment: read the issue with it
uv run .github/scripts/project.py start <n>   # Status In progress; refused unless Todo, unblocked and a slot is free (--dry-run checks without starting)
```

Contributors without write access skip the project commands: see [`CONTRIBUTING.md`](../../../CONTRIBUTING.md#contributors-without-write-access).
