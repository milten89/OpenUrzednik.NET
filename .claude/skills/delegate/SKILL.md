---
name: delegate
description: Hand an OpenUrzednik.NET issue through the agent pipeline to a reviewed PR - when two issues may run at once, the designer's note for a design-heavy issue, the implementer's brief and model, what its done-gate checks, the reviewer runs, the mutation-tester and watching the PR's checks. Use when delegating implementation, when a PR's CI reports a mutation survivor, or before you run the reviewer or the mutation-tester.
---

# Delegate an issue

You (the main session) brief, review and publish; the agents do the work, each with its own agent file, model and effort. Don't use a general-purpose agent for any step.

## The pipeline

| Step | Agent | Model, effort | When |
|---|---|---|---|
| 1 | `designer` | Opus, `xhigh` | design-heavy issues only: writes the design note |
| 2 | `implementer` | Opus, `high` (the dated rule below) | every issue: builds and proves the change in its own worktree, commits locally |
| 3 | `reviewer` | Opus, `xhigh` | after `check.py` passes; repeated until no blocking finding is left |
| 4 | `mutation-tester` | Sonnet, `high` | after the last review, when the branch changes `src/` files a mutation shard covers |
| 5 | the PR, then `pr_status.py --wait` | | |
| 6 | `benchmarker` | Opus, `high` | when the issue needs numbers, while nothing else builds or tests |

Model and effort come from each agent's frontmatter. Since 15.12.2026, 95 merged PRs carried 44 survivor-fix and 28 review-fix commits, and both Sonnet implementer PRs (#569, #570) failed the mutation shard on CI: rework costs a PR more lead time than the tokens of a stronger model (#571).

## Before you spawn

- `git fetch origin`, and base the work on a `develop` that contains every merged PR: merge `origin/develop` into a stale base branch first, so the implementer never solves conflicts that a merge you could have done already settled.
- **Serialise PRs that touch the same area**: start the second one only after the first is merged into `develop` (then repeat the step above). The areas where two PRs conflict by construction: a package's options types, a package's `PublicAPI.Shipped.txt`/`PublicAPI.Unshipped.txt`, the flat-file code of ADR-0027, `tests/Mutation/shards.json`, `version.json`, `Directory.Packages.props`, `docs/adr/` (numbers), `.claude/` and `CLAUDE.md`. Issues in different areas may run side by side, each in its own worktree.

## The brief

Name the issue, the base branch, the worktree folder (outside the repository, under your scratchpad), what is in and out of scope, the decisions the maintainer already made, and the attribution lines for the commits. The implementer reads the issue itself; don't paste it.

The implementer's model: **Opus, effort `high`, until the flat-file epic #385 closes; then Sonnet, `high`** (change its frontmatter in that PR). After the switch, set `model: opus` in the brief (the Agent tool's `model` parameter) for performance or concurrency work, anything a new or changed ADR governs, and code in a strict mutation shard. Compare the first 5 Sonnet PRs with the Opus PRs before them on rework rounds (survivor fixes, blocking review findings), and revert the switch if they are worse.

`maxTurns` caps an implementer run at 200 turns; a run that hits it returns partial output, and you resume it with the same agent.

## Design first, for a design-heavy issue

A well-specified issue goes straight to the implementer. A design-heavy one (a new package, a hosted service, a public API shape, a concurrency design such as a pipelined refresh, anything an ADR will govern) first gets a design note from the **`designer` agent**. Examples: #360, #361 and #487 need the note; #484, #485, #491 and #541 are well specified and don't.

Its brief names the issue, the base (`origin/develop`, or a worktree path) and the decisions the maintainer already made; the agent file holds the rest (what it reads, the note's sections, at most 500 words). It is read-only: its Bash goes through the same guard as the reviewer's. Post the note on the issue as a comment (save it to a file under your scratchpad, then `uv run .github/scripts/project.py note <n> --file <file>`), give its open decisions to the maintainer, and start the implementer only when they are settled, with the note in its brief.

## What the implementer checks

It runs `check.py --quiet`, the net472 tests, `codeql_local.py` for `.cs` changes and the affected edge-test sections for script changes, and a done-gate hook (on `SubagentHandback`, the tool an auto-mode agent reports through, and on `SubagentStop`) re-runs `check.py --fast` and the local CodeQL as it finishes. Its report follows the template in its agent file: status, commits, changes, checks, open questions. Read the open questions and the SKIPs first.

## Review and PR

- Run the `reviewer` agent **once per PR round**, on the committed diff, after `check.py` (the default tier) has passed, and give it the worktree path and the branch (the reviewer's cwd is the main checkout, so it reads the branch with `git -C <path> …`): it reviews decisions against the ADRs and rules, not style, and it is read-only.
  - **The reviewer's brief is blind.** It gives the branch, the worktree path, the issue number (its spec and acceptance criteria help the review), the scope (correctness, the ADRs and rules; skip style) and the report template. It withholds the author's claims, rationale, a summary of the change and any "focus on" hints: they anchor the reviewer, and removing them works better than telling the reviewer to distrust them. The reviewer reads the issue and the diff itself. Evidence: arXiv:2603.18740 (ICSE 2027: author framing cut LLM defect detection by 16 to 93 %); arXiv:2511.07017 (issue text helps reviews).
  - A review with any **blocking or critical** finding is followed, after the fixes, by a **fresh** reviewer on the **whole branch** again (`origin/develop...HEAD`), with the same blind brief: not the earlier reviewer resumed, not only the fix diff, and without the earlier findings (a reviewer anchors on what it found and can miss something worse). You check separately, with a diff or grep, that each earlier finding was fixed. Repeat until a review has no blocking finding. A review with only should-fix findings needs no second round.
- After the last review with no blocking finding, and before the PR, run the **`mutation-tester`** when the branch changes `src/` files a shard of `tests/Mutation/shards.json` covers (`git diff --name-only origin/develop...<branch> -- 'src/*.cs'` lists a file; skip it when only tests, docs or scripts changed, and if no shard mutates the files, its `scoped.py --changed-since` runs nothing and says so). Its brief names the issue, the implementer's branch, the base, a worktree folder under your scratchpad and the attribution lines. It works on `<branch>-mutants`, made from the implementer's branch, runs a scoped Stryker run of the changed files (`tests/Mutation/scoped.py`) and kills what survives with tests. When it reports, check its diff (`git diff <branch>...<branch>-mutants`), bring its commits onto the implementer's branch (`git -C <implementer worktree> merge --ff-only <branch>-mutants`), then remove its worktree and branch.
  - **Review rule**: a commit that adds only tests needs no new review; you check its diff. A commit that adds a `// Stryker disable` comment, or changes `src/` in any other way, gets a fresh full reviewer, as after a blocking finding: ADR-0028's Confirmation has the reviewer check each disable comment's reason.
  - Only one scoped Stryker run runs on the machine at a time: `scoped.py` waits for the lock in the git common directory, which every worktree shares. The run doesn't count against the limit of implementers; it is a build and test load like any other, so not while the benchmarker measures.
  - This isn't the `mutation-runner` agent that #558 removed: that one re-ran CI's shards read-only and added no information. This one runs before CI and writes the tests. Local mutation testing stays limited to this scoped step; `check.py --full` and the full shards stay on CI.
- A mutation survivor that a PR's CI still reports goes to the `mutation-tester` (not the implementer), with the report's file, line and mutation, on the same terms.
- Benchmark runs (an optimisation's numbers, a spike's measurements) go to the `benchmarker` agent, only while nothing else builds or tests on the machine.
- After opening the PR, run `uv run .github/scripts/pr_status.py <n> --wait` in the background: it waits for the checks, then prints the failed ones with the log lines that say why and the open code-scanning alerts of the PR's merge ref (the `Analyze (…)` jobs pass even when they find something; the alerts include zizmor's, category `zizmor`, from the `scripts` job). Fix them in the same PR. A PR that conflicts with its base gets no checks, so the script says so at once and exits 4: merge the base into the branch and push. Extend that script instead of writing `gh` queries of your own.
