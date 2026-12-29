---
name: triage
description: Sort new OpenUrzednik.NET project items (Status Triage) - verify each issue against develop, propose the issue type, Priority, Effort, Seq, labels, milestone and parent issue in one table, and apply it only after the maintainer approves. Use whenever the user asks to triage, sort or groom the Triage column or new issues, decide "what to do with" incoming issues, or right after an agent opens an issue the maintainer asked for.
argument-hint: "[issue number ...]"
---

# Triage new project items

New issues land in the project [OpenUrzednik.NET](https://github.com/users/milten89/projects/2) with Status `Triage` ([`docs/GITHUB-SETUP.md`](../../../docs/GITHUB-SETUP.md#intake)). This skill sorts them: it checks each one against the code, proposes the project fields for all of them in one table, and writes nothing until the maintainer approves that table. CLAUDE.md lets agents change only an issue's Status to `In progress`; the approval in step 4 is what allows the other fields here.

Guardrails, for every step:

- Never triage, change or start an issue labelled `maintainer-only`.
- Never close an issue (as a duplicate, as fixed or otherwise), edit an issue body or post a comment without approval. Propose the text in the table's notes instead.
- Never move an item to `Ready` unless the maintainer says so in the approval: only the maintainer decides what starts.
- PRs aren't triaged: they arrive without a Status and wait in the Review queue view.

With issue numbers as arguments, triage only those issues (whatever their Status) and skip the list query in step 1; otherwise the whole Triage column. An issue that already has a Seq keeps it unless it is wrong (say why in the notes). Repository: `milten89/OpenUrzednik.NET`; examples use bash. In Git Bash, run `git show` with `MSYS_NO_PATHCONV=1`: otherwise it rewrites `origin/develop:<path>` as a Windows path list.

## 1. Collect

```bash
gh project item-list 2 --owner milten89 --format json --limit 200 --jq '.totalCount'
gh project item-list 2 --owner milten89 --format json --limit 200 \
  --jq '[.items[] | select(.content.type == "Issue" and (.status == "Triage" or .status == null) and ((.labels // []) | index("maintainer-only") | not))] | .[] | "#\(.content.number) \(.id) \(.title)"'
```

If `totalCount` reaches the limit, raise `--limit`. An issue without a Status was missed by the auto-add workflow; triage it too. If the list is empty, say so and stop. For an issue given as an argument, `uv run .github/scripts/project.py show <n>` prints its current fields; `(not in the project)` after its Status means step 5's `triage` adds it first.

For each issue, read it in full, including the comments and the issues it links:

```bash
gh issue view <n> -R milten89/OpenUrzednik.NET --json state,title,body,labels,milestone,author,createdAt,comments,blockedBy \
  --jq '{state, title, author: .author.login, createdAt, labels: [.labels[].name], milestone: .milestone.title, blockedBy: [.blockedBy.nodes[] | "#\(.number) \(.state)"], body, comments: [.comments[] | "\(.author.login): \(.body)"]}'
```

Skip closed issues (report them: a closed issue in Triage means a workflow didn't run).

## 2. Verify against `develop`

Work from the latest `origin/develop` (`git fetch origin`; read files with `git show origin/develop:<path>` when the checkout is on another branch). For each claim in the issue, check the code and docs it names:

- **Still true?** A bug may be fixed already, or a snippet may have moved (an earlier run found a broken README snippet that had moved into the packed Core README).
- **Duplicate?** Search open issues: `gh issue list -R milten89/OpenUrzednik.NET --state open --search "<keywords>"`.
- **Blocked?** Note issues it depends on; a blocked issue stays in `Backlog`.
- **Against an ADR?** An issue that contradicts an accepted or released ADR needs `/adr` first; say so in the notes.

## 3. Propose one table

Read the context the fields depend on:

```bash
# Open items in order: Seq, Priority, Status, milestone
gh api graphql -f query='{ user(login: "milten89") { projectV2(number: 2) { items(first: 100, query: "is:issue is:open has:seq") { nodes {
  content { ... on Issue { number title milestone { title } } }
  fieldValues(first: 30) { nodes {
    ... on ProjectV2ItemFieldSingleSelectValue { name field { ... on ProjectV2FieldCommon { name } } }
    ... on ProjectV2ItemFieldNumberValue { number field { ... on ProjectV2FieldCommon { name } } }
    ... on ProjectV2ItemIssueFieldValue { issueFieldValue { ... on IssueFieldSingleSelectValue { name field { ... on IssueFieldSingleSelect { name } } } } } } } } } } } }' \
  --jq '[.data.user.projectV2.items.nodes[] | {c: .content, v: .fieldValues.nodes}
      | {n: .c.number, t: .c.title, m: (.c.milestone.title // "-"),
         seq: ([.v[] | select(.field.name? == "Seq") | .number][0]),
         status: ([.v[] | select(.field.name? == "Status") | .name][0]),
         priority: ([.v[] | .issueFieldValue? | select(.field.name? == "Priority") | .name][0] // "-")}]
    | sort_by(.seq) | .[] | "\(.seq) \(.priority) \(.status) \(.m) #\(.n) \(.t)"'
# The query returns at most 100 items: if it prints 100 lines, page with items(first: 100, after: "<endCursor>") and pageInfo { endCursor }
# Open epics (parent issues) an item may belong to
gh issue list -R milten89/OpenUrzednik.NET --search "type:Epic" --state open --json number,title,milestone --jq '.[] | "#\(.number) \(.milestone.title // "-") \(.title)"'
gh label list -R milten89/OpenUrzednik.NET --limit 100 --json name --jq '.[].name'
gh api repos/milten89/OpenUrzednik.NET/milestones --jq '.[] | "\(.title) open=\(.open_issues)"'
gh issue list -R milten89/OpenUrzednik.NET --milestone <title> --state open --json number,title --jq '.[] | "#\(.number) \(.title)"'
```

Rules (definitions in [`docs/GITHUB-SETUP.md`](../../../docs/GITHUB-SETUP.md#fields)):

- **Priority:** `Urgent` (harm now or a calendar deadline), `High` (needed for the next release), `Medium` (should do; may slip), `Low` (later, or after the release).
- **Milestone:** the next release's milestone only for what that release needs, all of it Urgent or High; an Urgent or High `bug` always goes in. Nice-to-haves get none ([Milestones](../../../docs/GITHUB-SETUP.md#milestones)).
- **Seq:** a free number between the neighbours in the intended order (steps of 10 where there is room; follow-ups take free numbers in between). When no neighbour gives a clear place, take one more than the highest Seq of the item's milestone (or of the items without one) that is still free.
- **Parent issue:** the open epic the work belongs to ([Epics](../../../docs/GITHUB-SETUP.md#epics)), or none. A new body of work of several issues is proposed as a new epic in the notes (title, type `Epic`, sub-issues in order), not created.
- **Effort:** an estimate of the maintainer's effort to review or do it, not the agent's: `XS` (< 15 min), `S` (< 30 min), `M` (about 1 h), `L` (several hours).
- **Type:** `Bug`, `Feature`, `Task` (docs, CI, dependencies, refactoring), `Spike` (time-boxed research: a benchmark, the best way to implement something; it ends in findings, not merged code) or `Epic` ([Issue types](../../../docs/GITHUB-SETUP.md#issue-types)). A form sets `Bug`, `Feature` or `Spike`: correct it if it doesn't fit.
- **Labels:** area labels (`area:*`, `provider:*`), and `maintainer-only` only when the maintainer says so. No release label: the PR gets it, for what it changed. Remove one a form or an older issue carries. Only labels that exist; propose a new one in the notes instead of creating it, except a provider label (next item).
- **Provider proposals:** `Backlog`, Priority `Low`, no milestone.
- **Provider labels:** a proposal of a new provider, or of a variant package of one (ADR-0016), gets its own `provider:<name>` label: `<name>` in kebab case, color `#FBCA04`, description "Affects `<package>`" (a base provider's adds "(and its variants)"); e.g. `provider:white-list`, `provider:flat-file`. If it doesn't exist, the notes propose creating it and list the open and closed issues and PRs connected with the provider (found by its name, checked one by one); step 5 creates it and adds it to the proposal and to the listed items the maintainer approved. A variant's items carry the base provider's label too. The provider's ADR PR adds its row to the Labels table of `docs/GITHUB-SETUP.md`.
- **Target date:** only for a calendar deadline.

Show one table for all items, in the recommended order, then the notes:

| Issue | Type | Priority | Seq | Effort | Labels | Milestone | Parent | Status | Reason |
|---|---|---|---|---|---|---|---|---|---|
| #n title | Task | Low | 437 | XS | `area:core` | — | #385 | Backlog | one line |

Notes list what step 2 found (already fixed, moved, duplicate, blocked by), with proposed comment or closing text where one would help.

## 4. Ask

Ask the maintainer once to approve or change the table. Write nothing before a clear answer. Apply exactly the approved values; if they change something, show the changed rows again only when the change affects other rows (Seq order).

## 5. Apply and report

Status and Seq are project fields; Priority, Effort and Target date are issue fields ([`docs/GITHUB-SETUP.md`](../../../docs/GITHUB-SETUP.md#fields)). `.github/scripts/project.py triage` sets the approved values in one call per issue: it looks every id up by name, adds an issue that isn't in the project, skips a value the issue already has, refuses a `maintainer-only` issue, then reads the issue back and prints it (a value that didn't hold fails it, exit 1). Run it with `--dry-run` first when a row is unusual: that prints the mutations and writes nothing.

```bash
uv run .github/scripts/project.py triage <n> --type Task --priority Low --effort XS --seq 437 --label area:core \
  --remove-label enhancement --parent 385 --status Backlog     # give only the approved values; --milestone <title> only when the table gives one
gh label create provider:<name> -R milten89/OpenUrzednik.NET --color FBCA04 --description "Affects <package>"   # a new provider label only
gh pr edit <n> -R milten89/OpenUrzednik.NET --add-label provider:<name>  # a provider's PRs
# Target date (the script doesn't set it): the field id is in docs/GITHUB-SETUP.md, "Fields"
gh api graphql -f query='mutation($i: ID!, $f: ID!, $d: String!) { setIssueFieldValue(input: { issueId: $i, issueFields: [{ fieldId: $f, dateValue: $d }] }) { clientMutationId } }' \
  -f i="$(gh issue view <n> -R milten89/OpenUrzednik.NET --json id --jq .id)" -f f=<field id> -f d=YYYY-MM-DD
```

`--label` and `--remove-label` repeat, and a label must exist (a provider label is created first). `--parent` replaces a parent the issue already has. Status becomes `Backlog` (or `Ready` where the maintainer said so). Approved comments or closings come last. The script's output is the result read from GitHub; `uv run .github/scripts/project.py show <n>` prints it again.

Report every failed write.

## Issues an agent opens for the maintainer

When the maintainer asks an agent for work that needs a new issue (one issue per PR; a trivial fix the maintainer asks for may skip it, `/start-issue`), the agent opens it and triages it right away with the rules of step 3, without the table and approval: the request is the approval. `uv run .github/scripts/project.py new --title <title> --body-file <file> [the triage options]` creates the issue, triages it and prints its URL in one call. Status is `Ready`, or stays `In progress` if a linked PR already moved it there. The one exception is the milestone: a milestone gates the release, so set one only when the maintainer's request names the release; otherwise leave it out and say so in the report. A provider label the issue needs (step 3, **Provider labels**) is created and applied the same way, without approval: the request is the approval. Issues an agent opens on its own initiative (problems found in passing) stay in `Triage` for this skill.
