---
name: delegate
description: Hand an OpenUrzednik.NET issue to the implementer agent and take its work to a reviewed PR - when two issues may run at once, when an Opus design note comes first, the brief, what the implementer's done-gate checks, the reviewer run and watching the PR's checks. Use when delegating implementation, when a PR's CI reports a mutation survivor, or before you run the reviewer.
---

# Delegate an issue

You (the main session) brief, review and publish; the `implementer` agent builds and proves the change in its own worktree and commits locally. Don't use a general-purpose agent for implementation.

## Before you spawn

- `git fetch origin`, and base the work on a `develop` that contains every merged PR: merge `origin/develop` into a stale base branch first, so the implementer never solves conflicts that a merge you could have done already settled.
- **Serialise PRs that touch the same area**: start the second one only after the first is merged into `develop` (then repeat the step above). The areas where two PRs conflict by construction: a package's options types, a package's `PublicAPI.Shipped.txt`/`PublicAPI.Unshipped.txt`, the flat-file code of ADR-0027, `tests/Mutation/shards.json`, `version.json`, `Directory.Packages.props`, `docs/adr/` (numbers), `.claude/` and `CLAUDE.md`. Issues in different areas may run side by side, each in its own worktree.

## The brief

Name the issue, the base branch, the worktree folder (outside the repository, under your scratchpad), what is in and out of scope, the decisions the maintainer already made, and the attribution lines for the commits. The implementer reads the issue itself; don't paste it.

Model and effort come from the agent's frontmatter: **Sonnet, medium**. `maxTurns` caps a run at 200 turns; a run that hits it returns partial output, and you resume it with the same agent.

## Design first, for a design-heavy issue

**Opus designs, Sonnet implements.** A well-specified issue goes straight to the implementer. A design-heavy one (a new package, a hosted service, a public API shape, a concurrency design such as a pipelined refresh, anything an ADR will govern) first gets a short design note, written by an Opus agent and posted as a comment on the issue by you; the implementer then implements that note, which you put in its brief. Examples: #360, #361 and #487 need the note; #484, #485, #491 and #541 are well specified and don't.

The note's author is a **general-purpose agent with `model: opus`** and this fixed brief, not a new `designer` agent: the task is occasional and read-only by its brief, so a second agent file (with its own guard hook, rows in `AGENTS.md` and the checker) would add upkeep for no enforcement the brief doesn't give; make it an agent if it is used often. The brief: *Read the issue with its comments, `CLAUDE.md`, the rule files for the paths it touches and the ADRs of the area; write no code and change no file. Return a note of at most 500 words with: the types and the public API (the `PublicAPI.Unshipped.txt` lines); where each part lives (project, folder, shared source); the error and telemetry behaviour (result types, error codes, telemetry names); the tests to write, with what each proves and the error paths; the risks and open decisions for the maintainer; and the ADR it needs or contradicts, if any.* Post the note on the issue before the implementer starts, and give an open decision to the maintainer first.

## What the implementer checks

It runs `check.py --quiet`, the net472 tests, `codeql_local.py` for `.cs` changes and the affected edge-test sections for script changes, and a done-gate hook (on `SubagentHandback`, the tool an auto-mode agent reports through, and on `SubagentStop`) re-runs `check.py --fast` and the local CodeQL as it finishes. Its report follows the template in its agent file: status, commits, changes, checks, open questions. Read the open questions and the SKIPs first.

## Review and PR

- Run the `reviewer` agent **once per PR round**, on the committed diff, after `check.py` (the default tier) has passed, and give it the worktree path and the branch (the reviewer's cwd is the main checkout, so it reads the branch with `git -C <path> …`): it reviews decisions against the ADRs and rules, not style, and it is read-only.
  - **The reviewer's brief is blind.** It gives the branch, the worktree path, the issue number (its spec and acceptance criteria help the review), the scope (correctness, the ADRs and rules; skip style) and the report template. It withholds the author's claims, rationale, a summary of the change and any "focus on" hints: they anchor the reviewer, and removing them works better than telling the reviewer to distrust them. The reviewer reads the issue and the diff itself. Evidence: arXiv:2603.18740 (ICSE 2027: author framing cut LLM defect detection by 16 to 93 %); arXiv:2511.07017 (issue text helps reviews).
  - A review with any **blocking or critical** finding is followed, after the fixes, by a **fresh** reviewer on the **whole branch** again (`origin/develop...HEAD`), with the same blind brief: not the earlier reviewer resumed, not only the fix diff, and without the earlier findings (a reviewer anchors on what it found and can miss something worse). You check separately, with a diff or grep, that each earlier finding was fixed. Repeat until a review has no blocking finding. A review with only should-fix findings needs no second round.
- A mutation survivor that a PR's CI reports goes back to the implementer, with the report's file, line and mutation.
- Benchmark runs (an optimisation's numbers, a spike's measurements) go to the `benchmarker` agent, only while nothing else builds or tests on the machine.
- After opening the PR, run `uv run .github/scripts/pr_status.py <n> --wait` in the background: it waits for the checks, then prints the failed ones with the log lines that say why and the open code-scanning alerts of the PR's merge ref (the `Analyze (…)` jobs pass even when they find something; the alerts include zizmor's, category `zizmor`, from the `scripts` job). Fix them in the same PR. Extend that script instead of writing `gh` queries of your own.
