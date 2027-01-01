---
name: start-issue
description: Pick and start the next OpenUrzednik.NET issue - list the Ready issues without maintainer-only by Priority, then Seq, check that no open issue blocks it, and set its project Status to In progress; also the rules for which project and issue fields an agent may change, and the PR rules that follow (one issue per PR, Closes line, release label). Use when asked to start an issue or an epic, pick the next work, when a merged PR means the next Ready issue starts, and when opening the PR or a follow-up issue.
argument-hint: "[issue number]"
---

# Start an issue

Work is tracked in this repository's issues and in the public project [OpenUrzednik.NET](https://github.com/users/milten89/projects/2); its fields, views and workflows are described in [`docs/GITHUB-SETUP.md`](../../../docs/GITHUB-SETUP.md#project). The issue body is the specification of the work.

- Take open issues with Status `Ready` and without the `maintainer-only` label, by Priority, then Seq. Only the maintainer decides that an issue moves to `Ready` (an issue opened for work the maintainer asked for counts as decided; see `/triage`).
- Before you start, check that no open issue blocks it: `project.py ready` and `project.py show <n>` list the blockers, and `project.py start <n>` refuses an issue with an open one, or whose Status isn't `Ready` (commands below). A refusal is the maintainer's to lift.
- When you start, set the issue's Status to `In progress`. That is the only field you change: never set `Done`, Seq, the issue fields (Priority, Effort, Target date), or the issue's type, milestone, parent issue and labels unless asked.
- One issue per PR. The PR body starts with `Closes #<n>`. The exception is a trivial fix the maintainer asks for (about 5–10 changed lines; no public API, no ADR, not a hotfix or a security fix): it may go without an issue, and the PR body describes the problem instead. A problem you find on your own still gets an issue (below).
- When you open the PR, give it at least one release label from `.github/release.yml` (`gh pr create --label <label>`) for what the PR changed, normally the one the `reviewer` agent proposes; the `release-label` check fails a PR without one. Issues carry no release label: their kind is the issue type (`Bug`, `Feature`, `Task`, `Spike`, `Epic`; [`docs/GITHUB-SETUP.md`](../../../docs/GITHUB-SETUP.md#issue-types)).
- Never start, change or close a `maintainer-only` issue.
- You may open follow-up issues for problems outside the current issue. The project adds them with Status `Triage`, and they are sorted with `/triage`, after the maintainer approves. An issue opened for work the maintainer asked for is triaged at once (`/triage`, last section).
- Release and hotfix PRs target `main` (backports a support branch `release/N.x`), where `Closes` doesn't close the issue. The maintainer moves those issues to `Done`.

Project fields need the `project` scope (`gh auth refresh -s project`). Priority, Effort and Target date are **issue fields** (on the issue, not in the project; [`docs/GITHUB-SETUP.md`](../../../docs/GITHUB-SETUP.md#fields)), which `gh project item-list` doesn't return. `.github/scripts/project.py` reads and sets both kinds and looks every id up by name; it refuses to change a `maintainer-only` issue, and `--dry-run` prints the mutations instead of running them:

```bash
uv run .github/scripts/project.py ready       # Ready issues without maintainer-only, by Priority, then Seq, with their open blockers
uv run .github/scripts/project.py show <n>    # the issue's type, Priority, Effort, Seq, Status, labels, milestone, parent, blockers
uv run .github/scripts/project.py show <n> --json   # the same as JSON, with the author, body and every comment: read the issue with it
uv run .github/scripts/project.py start <n>   # Status In progress; refused unless Ready and unblocked
```

Contributors without write access skip the project commands: see [`CONTRIBUTING.md`](../../../CONTRIBUTING.md#contributors-without-write-access).
