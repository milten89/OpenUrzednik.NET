---
name: delegate
description: Hand an OpenUrzednik.NET issue to the implementer agent and take its work to a reviewed PR - when two issues may run at once, the brief and the model to pick, what the implementer's done-gate checks, the reviewer run and watching the PR's checks. Use when delegating implementation, when a PR's CI reports a mutation survivor, or before you run the reviewer.
---

# Delegate an issue

You (the main session) brief, review and publish; the `implementer` agent builds and proves the change in its own worktree and commits locally. Don't use a general-purpose agent for implementation.

## Before you spawn

- `git fetch origin`, and base the work on a `develop` that contains every merged PR: merge `origin/develop` into a stale base branch first, so the implementer never solves conflicts that a merge you could have done already settled.
- **Serialise PRs that touch the same area**: start the second one only after the first is merged into `develop` (then repeat the step above). The areas where two PRs conflict by construction: a package's options types, a package's `PublicAPI.Shipped.txt`/`PublicAPI.Unshipped.txt`, the flat-file code of ADR-0027, `tests/Mutation/shards.json`, `version.json`, `Directory.Packages.props`, `docs/adr/` (numbers), `.claude/` and `CLAUDE.md`. Issues in different areas may run side by side, each in its own worktree.

## The brief

Name the issue, the base branch, the worktree folder (outside the repository, under your scratchpad), what is in and out of scope, the decisions the maintainer already made, and the attribution lines for the commits. The implementer reads the issue itself; don't paste it.

Model and effort come from the agent's frontmatter: **Sonnet, medium**, which suits a well-specified issue. Pass `model: opus` (and `effort: high`) when the issue is design-heavy: a public API shape, a new provider or endpoint family, concurrency, anything an ADR will govern, or strict mutation code. `maxTurns` caps a run at 200 turns; a run that hits it returns partial output, and you resume it with the same agent.

## What the implementer checks

It runs `check.py --quiet`, the net472 tests, `codeql_local.py` for `.cs` changes and the affected edge-test sections for script changes, and a done-gate hook (`SubagentStop`, and `SubagentHandback` where the agent reports through it) re-runs `check.py --fast` and the local CodeQL as it finishes. Its report follows the template in its agent file: status, commits, changes, checks, open questions. Read the open questions and the SKIPs first.

## Review and PR

- Run the `reviewer` agent **once per PR**, on the committed diff, after `check.py` (the default tier) has passed: it reviews decisions against the ADRs and rules, not style, and it is read-only. Run it again only for a change that answers a Blocking finding in a way that adds new code.
- A mutation survivor that a PR's CI reports goes back to the implementer, with the report's file, line and mutation.
- Benchmark runs (an optimisation's numbers, a spike's measurements) go to the `benchmarker` agent, only while nothing else builds or tests on the machine.
- After opening the PR, run `uv run .github/scripts/pr_status.py <n> --wait` in the background: it waits for the checks, then prints the failed ones with the log lines that say why and the open code-scanning alerts of the PR's merge ref (the `Analyze (…)` jobs pass even when they find something; the alerts include zizmor's, category `zizmor`, from the `scripts` job). Fix them in the same PR. Extend that script instead of writing `gh` queries of your own.
