---
name: delegate
description: Hand an OpenUrzednik.NET issue through the agent pipeline to a reviewed PR - what to do when an issue touches the same files as an open PR, the designer's note for an issue that isn't defined well enough, the implementer's brief and model, what its done-gate checks, the reviewer's brief, which findings need a clean review and how a better design it proposes is decided, the mutation-tester and the review of its changes and watching the PR's checks. Use when delegating implementation, when a PR's CI reports a mutation survivor, or before you run the reviewer or the mutation-tester.
---

# Delegate an issue

You (the main session) brief, review and publish; the agents do the work, each with its own agent file, model and effort. Don't use a general-purpose agent for any step. Read issue and PR status through `project.py` and `pr_status.py`, and use `gh` only for what they don't print.

## The pipeline

| Step | Agent | Model, effort | When |
|---|---|---|---|
| 1 | `designer` | Opus, `xhigh` | the issue isn't defined well enough to implement: writes the design note |
| 2 | `implementer` | Opus, `high` (the dated rule below) | the issue, or the design note, is clear: builds and proves the change in its own worktree, commits locally |
| 3 | `reviewer` | Opus, `xhigh` | the implementer has finished and `check.py` passes |
| 3a | `designer`, fresh | Opus, `xhigh` | a review (step 3 or 5) proposes a better design: compares it with the current one, and the maintainer decides before step 4 |
| 4 | you, the `implementer` | | fix every blocking finding, and the should-fix findings and nits you decide to fix |
| 5 | `reviewer`, fresh | Opus, `xhigh` | step 4 fixed a blocking finding or a big should-fix: a clean review of the whole branch, then step 4 again |
| 6 | `mutation-tester` | Sonnet, `high` | the last review left no blocking finding and no big should-fix to fix, and the branch changes `src/` files a mutation shard covers |
| 7 | `reviewer`, fresh | Opus, `xhigh` | the mutation-tester committed something: a review of its changes only |
| 8 | the PR as a draft, then `pr_status.py --wait`; ready once green | | step 7 found nothing to fix, or steps 6 and 7 had nothing to do |

The `benchmarker` (Opus, `high`) runs when the issue needs numbers, while nothing else builds or tests.

## Before you spawn

- The issue is `In progress`, started with the maintainer's answer and within the limit of 3 slots (`/start-issue`).
- `git fetch origin`, and base the work on a `develop` that contains every merged PR: merge `origin/develop` into a stale base branch first, so the implementer never solves conflicts that a merge you could have done already settled.
- **An issue that touches the same files as an open PR doesn't wait for it**: issues are proposed by Priority, then Seq. Name the conflicts you expect when you propose it, and merge `origin/develop` into its branch once the other PR is merged. The areas where two PRs conflict by construction: a package's options types, a package's `PublicAPI.Shipped.txt`/`PublicAPI.Unshipped.txt`, the flat-file code of ADR-0027, `tests/Mutation/shards.json`, `version.json`, `Directory.Packages.props`, `docs/adr/` (numbers), `.claude/` and `CLAUDE.md`. Each issue has its own worktree.

## The brief

Name the issue, the base branch, the worktree folder (outside the repository, under your scratchpad), what is in and out of scope, the decisions the maintainer already made, and the attribution lines for the commits. The implementer reads the issue itself; don't paste it.

The implementer's model: **Opus, effort `high`, until the flat-file epic #385 closes; then Sonnet, `high`** (change its frontmatter in that PR). Compare the first 5 Sonnet PRs with the Opus PRs before them on rework rounds (survivor fixes, blocking review findings), and revert the switch if they are worse. Ask the maintainer at the switch which work stays on Opus.

`maxTurns` caps an implementer run at 200 turns; a run that hits it returns partial output, and you resume it with the same agent.

## Design first, when the issue isn't clear enough

Before you start the implementer, check that the issue is defined well enough: the behaviour, the scope and "Done when" are stated, the code it names is still there, and no design decision is open. Such an issue goes straight to the implementer. Any other issue, above all one with a design decision left (a new package, a hosted service, a public API shape, a concurrency design such as a pipelined refresh, anything an ADR will govern) first gets a design note from the **`designer` agent**.

Its brief names the issue, the base (`origin/develop`, or a worktree path) and the decisions the maintainer already made; the agent file holds the rest (what it reads, the note's sections, at most 500 words). It is read-only: its Bash goes through the same guard as the reviewer's. Post the note on the issue as a comment (save it to a file under your scratchpad, then `uv run .github/scripts/project.py note <n> --file <file>`), give its open decisions to the maintainer, and start the implementer only when they are settled, with the note in its brief.

## What the implementer checks

It runs `check.py --quiet`, the net472 tests, `codeql_local.py` for `.cs` changes and the affected edge-test sections for script changes, and a done-gate hook (on `SubagentHandback`, the tool an auto-mode agent reports through, and on `SubagentStop`) re-runs `check.py --fast` and the local CodeQL as it finishes. Its report follows the template in its agent file: status, commits, changes, checks, open questions. Read the open questions and the SKIPs first.

## Review and PR

- Run the `reviewer` agent **once per review round**, on the committed diff, after `check.py` (the default tier) has passed, and give it the worktree path and the branch (the reviewer's cwd is the main checkout, so it reads the branch with `git -C <path> …`): it reviews decisions against the ADRs and rules, not style, and it is read-only.
  - **The reviewer's brief is minimal and blind.** It gives the branch, the worktree path, the issue number, the design (the designer's note and the decisions the maintainer settled, when there are any), the list of changed files (`git diff --stat`), the scope (correctness, the ADRs and rules; skip style) and the report template. It says nothing about the implementation: no summary of the change, no claims or rationale of its author, no "focus on" hints. They anchor the reviewer, who reads the issue and the diff itself.
  - **A better design (step 3a).** When a review proposes one, settle it before you fix any other finding of that review, and before you go on when there is none to fix.
    - A **fresh** `designer` verifies it, never the one that wrote the design note. Its brief asks it to verify a proposal and names the issue, the branch and the worktree path. It describes the current design and every proposal of that review in the same detail, without your opinion.
    - Only the maintainer approves a redesign. Ask with `AskUserQuestion`, with the designer's comparison and recommendation: redesign now, a new issue (`/start-issue`), or reject.
    - **Redesign now**: back to step 1 for a new design note, then steps 2 and 3 with a fresh reviewer. The findings that still apply go into the implementer's brief. When the proposal concerns one part of the design, the new note covers only that part, and the implementer changes only it and what depends on it; the rest of the work stays. The review still covers the whole branch.
    - **A new issue or reject**: record the proposal, the answer and its reason on the issue (`project.py note`), so that a later reviewer, who reads the issue and not your brief, doesn't propose it again. Then go on with step 4.
    - **At most 2 redesigns per issue**, of a part or of the whole. When a third is needed, the design was bad from the start, so "redesign now" becomes "start from scratch" in the question: once the maintainer approves it, discard the current work completely and begin again at step 1, on a new branch.
  - **What to fix (step 4).** Every blocking finding is fixed. For each should-fix finding, and each nit from another source (the reviewer reports none; a comment on the PR may), decide whether to fix it. When you aren't sure, ask the maintainer with `AskUserQuestion`: say what the finding is and explain every option with its consequences. Tell the maintainer which findings you left out and why. The fixes go to the same implementer, and you check with a diff or grep that each one was made.
  - **Big or small.** A should-fix finding is **big** when its fix changes behaviour: what `src/` does, the public API, threading or async code (its test helpers included), the error or telemetry contract, or the logic of a script, hook or workflow. Docs, comments, agent instructions, added tests and renames are **small**.
  - **Problems outside the issue** (the reviewer's Pre-existing list, the finds the implementer reports): `/start-issue` says which are fixed in this PR and which you ask the maintainer about, with a size estimate. The fixes go to the same implementer.
  - **Clean review (step 5).** After the fix of a blocking finding or a big should-fix, a **fresh** reviewer reviews the **whole branch** again (`origin/develop...HEAD`) with the same brief as the first (only the list of changed files is refreshed): not the earlier reviewer resumed, not only the fix diff, and without the earlier findings (a reviewer anchors on what it found and can miss something worse). Repeat until a review leaves no blocking finding and no big should-fix to fix. A should-fix that you or the maintainer decided not to fix doesn't count, also when a later reviewer reports it again; if that reviewer reports it as blocking, it is fixed like any blocking finding. After small fixes only, go on to step 6.
- When the last review left no blocking finding and no big should-fix to fix, and before the PR, run the **`mutation-tester`** when the branch changes `src/` files a shard of `tests/Mutation/shards.json` covers (`git diff --name-only origin/develop...<branch> -- 'src/*.cs'` lists a file; skip it when only tests, docs or scripts changed, and if no shard mutates the files, its `scoped.py --changed-since` runs nothing and says so). Its brief names the issue, the implementer's branch, the base, a worktree folder under your scratchpad and the attribution lines. It works on `<branch>-mutants`, made from the implementer's branch, runs a scoped Stryker run of the changed files (`tests/Mutation/scoped.py`) and kills what survives with tests. When it reports, have its changes reviewed (below) and bring its commits onto the implementer's branch (`git -C <implementer worktree> merge --ff-only <branch>-mutants`), and remove its worktree and branch once the review found nothing to fix.
  - **Review of the mutation changes (step 7)**: every commit of the mutation-tester, tests only or not, gets a fresh reviewer before the PR. Note the commit `<branch>` is at before the mutation-tester starts (`<reviewed>`): every review of this step covers `<reviewed>...<branch>-mutants`, which holds the mutation-tester's commits and any fix to them, also after the branches are brought together. Its brief is the one above with the scope narrowed to that range and the questions: is the application logic unchanged, would each new test fail if the code broke, and is the reason of each `// Stryker disable` comment true (ADR-0028's Confirmation)? If it finds nothing to fix, open the PR. If it does, bring the commits onto the implementer's branch first, so the implementer fixes them in its own worktree, where its done-gate checks the fix. Then resume the same mutation-tester, which fast-forwards `<branch>-mutants` to that branch in its worktree and runs again to check that no mutant is left, and a fresh reviewer reviews the same range again, fixes included.
  - **A bug the mutation-tester finds** (a survivor that shows the code is wrong; it reports it and doesn't fix it) goes to the implementer, after you bring any commits the mutation-tester already made onto the implementer's branch, as above. Its fix changes behaviour, so it gets a clean review of the whole branch (step 5), then the mutation-tester runs again.
  - Only one scoped Stryker run runs on the machine at a time: `scoped.py` waits for the lock in the git common directory, which every worktree shares. The run is a build and test load like any other, so not while the benchmarker measures.
  - Local mutation testing stays limited to this scoped step; `check.py --full` and the full shards stay on CI.
- A mutation survivor that a PR's CI still reports goes to the `mutation-tester` (not the implementer), with the report's file, line and mutation, on the same terms.
- Benchmark runs (an optimisation's numbers, a spike's measurements) go to the `benchmarker` agent, only while nothing else builds or tests on the machine.
- **The PR is a draft while an agent works on it.** Open it with `gh pr create --draft`, and mark it ready (`gh pr ready <n>`) once the reviews above left nothing to fix and `pr_status.py` exits 0. Before an agent fixes anything on a ready PR (a failed check, a survivor, a comment), turn it back into a draft (`gh pr ready <n> --undo`). Its issue holds one of the 3 slots until the PR is ready, green, without conflicts and without an open code-scanning alert (`/start-issue`).
- **A fix after the PR is open** (of a failed check, an alert or a comment) that changes behaviour gets a clean review of the whole branch (step 5) before the PR is marked ready. A fix in docs or tests only doesn't.
- After opening the PR, run `uv run .github/scripts/pr_status.py <n> --wait` in the background: it waits for the checks, then prints the failed ones with the log lines that say why and the open code-scanning alerts of the PR's merge ref (the `Analyze (…)` jobs pass even when they find something; the alerts include zizmor's, category `zizmor`, from the `scripts` job). Fix them in the same PR. A PR that conflicts with its base gets no checks, so the script says so at once and exits 4: merge the base into the branch and push. Extend that script instead of writing `gh` queries of your own.
