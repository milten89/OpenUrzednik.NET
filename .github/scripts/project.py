# /// script
# requires-python = ">=3.12"
# ///
"""Read and set an issue's status, project and issue fields in one command each, instead of inline `gh api graphql` (#581).

Usage (from anywhere in the repository; needs gh, signed in with the `project` scope: `gh auth refresh -s project`):
    uv run .github/scripts/project.py show <n>              # type, Priority, Effort, Seq, Status, labels, milestone, parent, blockers
    uv run .github/scripts/project.py show <n> --json       # the same as one JSON object, with the author, body and every comment
    uv run .github/scripts/project.py ready                 # Todo issues without maintainer-only, by Priority, then Seq; open blockers
    uv run .github/scripts/project.py list [--status S]... [--all]   # open issues by Seq; with Draft or no --status also those
                                                            # without a Status or outside the project, and with Draft those in Backlog
                                                            # without a Priority; --all keeps maintainer-only
    uv run .github/scripts/project.py start <n>             # Status In progress; refused unless Todo, unblocked and a slot is free
    uv run .github/scripts/project.py status <n> <Status>   # Draft, Backlog, Todo, In progress or In review
    uv run .github/scripts/project.py triage <n> [--type T] [--priority P] [--effort E] [--target-date YYYY-MM-DD] [--seq 631.3]
                                             [--label L]... [--remove-label L]... [--parent <n>] [--milestone <title>] [--status S]
    uv run .github/scripts/project.py new --title <t> --body-file <f> [the triage options]   # creates the issue, triages it, prints its URL
    uv run .github/scripts/project.py note <n> --file <f>   # posts the file as a comment (a design note)
Options, after the command: --repo <owner/name> (default: the repository gh sees from here), --project <owner>/<number>
(default: milten89/2); for the commands that write: --dry-run (print each write and its values, write nothing), --settle <seconds> (5).

Status is GitHub's issue status, which is on the issue, not in the project: it is read from the issue and written to it, and the
project's own Status field is only read, to find a board that shows another value. The names are STATUSES below; every command first
checks that the repository has them all, so a status GitHub renamed (they are a public preview) is an error, never an empty list. Every
other id is looked up by name: the project and its Seq field, the repository's issue types, issue fields (Priority, Effort, Target
date), labels and open milestones, so a name is matched case-insensitively against what GitHub has, and an unknown one is a usage error
that lists the names there are. Only the values given are set, and a value the issue already has is left alone (a re-run of triage,
start or status writes nothing). An issue that isn't in the project is added first (when the auto-add workflow added it after the read,
AddItem fails as "already exists", and the workflow's item is used). After the writes the script reads the issue back and checks each
value; a project workflow may still set the Status after an issue was added, so a value that didn't hold is set again after --settle
seconds (at most VERIFY_ROUNDS times), and a newly added or created issue is read once more after --settle seconds even when everything
held. `new` checks every name and the parent before it creates the issue, and creates it as Draft, whatever --status it then gets: an
issue opened as Backlog is one the issue-status workflow (.github/workflows/issue-status.yml) makes a Draft.
Refused, before anything is written: an issue labelled maintainer-only (every command that writes), a closed issue (triage, start,
status), a Status that closes the issue (Done, Not planned, Duplicate: a merged PR's Closes line closes the issue, and the maintainer
closes one by hand), and `start` of an issue whose Status isn't Todo or that an open issue blocks (when the maintainer decides it starts
anyway, `status <n> "In progress"` is their override; the limit below still applies to it).
At most MAX_IN_PROGRESS issues hold a slot: an issue In progress or In review holds one until an open PR that closes it isn't a draft,
doesn't conflict with its base (not known yet, GitHub's UNKNOWN, counts as a conflict), has every check in and passed (or skipped;
pr_status.py's Checks.green) and has no open code-scanning alert, CodeQL's or zizmor's (pr_status.py's read_alerts; alerts that can't
be read count as open), which is when the PR is ready for the maintainer. A conflict or an alert that comes later takes the slot again.
GitHub links only a PR into the default branch by its `Closes` line, so the issue of a PR into main or release/N.x keeps its slot until
the maintainer changes its Status or links the PR to it by hand. With every slot taken, `start` refuses, and so does any other command
that would set In progress or In review (`status`, `triage`, `new`), also on a dry run; the refusal lists the issues that hold a slot
and why. An issue that is In progress or In review already isn't checked again. GitHub itself moves the issue of a linked PR to In
progress or In review without this check: then more than MAX_IN_PROGRESS hold a slot, further starts are refused, and nothing is moved
back. Every open issue of the repository counts, and every issue in the project, other repositories' too, except those labelled
maintainer-only (the maintainer's own tasks). When the issues, the items or a PR can't be read, nothing is set (exit 3); when a PR's
checks or alerts can't be read, its issue counts. Lifting the limit is the maintainer's: no option does it.
`ready` and `list` read every open issue of the repository page by page and filter them themselves (the Status, maintainer-only), so
GitHub's search can't drop an issue. `list` also reads every item of the project. Its last lines name the closed issues whose board
shows an open Status, and the open ones whose board shows another Status than the issue, when either value is one of the Statuses asked
for. With Draft asked for, `list` also names the open issues in Backlog without a Priority, marked so: every sorted issue but an epic
has one, so these are new issues the issue-status workflow didn't make a Draft. Labels and open milestones are read past their first
100 too.
`show --json` is for agents: it prints only the JSON, after everything is read, so a failure leaves stdout empty. Every key is always
there (null, "", [] or {} when the issue has no such value; an author is null when the account is deleted), `date` is when the issue or
the comment was created, and `otherFields` holds the issue fields other than Priority and Effort, by name.
Exit codes: 0 done, 1 refused or a value didn't hold, 2 a usage error (also an unknown name, a status GitHub no longer has, or an
unreadable file), 3 gh failed.
"""

from __future__ import annotations

import argparse
import datetime
import importlib.util
import json
import math
import re
import sys
import time
from collections.abc import Callable
from dataclasses import dataclass, field
from pathlib import Path
from types import ModuleType
from typing import Any

HERE = Path(__file__).resolve().parent
DEFAULT_PROJECT = "milten89/2"
MAINTAINER_ONLY = "maintainer-only"
STATUS_FIELD = "Status"
SEQ_FIELD = "Seq"
PRIORITY_FIELD = "Priority"
EFFORT_FIELD = "Effort"
EPIC = "Epic"  # the issue type that may have no Priority
# GitHub's issue statuses (a public preview), in its order: the only place that has the names.
DRAFT, BACKLOG, TODO, IN_PROGRESS, IN_REVIEW = "Draft", "Backlog", "Todo", "In progress", "In review"
DONE, NOT_PLANNED, DUPLICATE = "Done", "Not planned", "Duplicate"
STARTED = (IN_PROGRESS, IN_REVIEW)  # the statuses that hold a slot
CLOSING = (DONE, NOT_PLANNED, DUPLICATE)  # setting one closes the issue
STATUSES = (DRAFT, BACKLOG, TODO, *STARTED, *CLOSING)
MAX_IN_PROGRESS = 3  # the maintainer's limit (#640)
TARGET_DATE_FIELD = "Target date"
DATE = re.compile(r"^\d{4}-\d{2}-\d{2}$")
VERIFY_ROUNDS = 3
SEQ_TOLERANCE = 1e-9
NEW_ISSUE_ID = "<id of the new issue>"
NEW_ITEM_ID = "<id of the new project item>"
NEW_ISSUE_NUMBER = "<number of the new issue>"
# AddItem's error when the issue is in the project already: the auto-add workflow added it after project.py read the issue.
ALREADY_IN_PROJECT = "Content already exists in this project"


def load(name: str, path: Path) -> ModuleType:
    """A repository script as a module (registered first: dataclasses look their module up in sys.modules)."""
    spec = importlib.util.spec_from_file_location(name, path)
    assert spec is not None and spec.loader is not None
    module = importlib.util.module_from_spec(spec)
    sys.modules[name] = module
    spec.loader.exec_module(module)
    return module


pr_status = load("pr_status", HERE / "pr_status.py")
GhError = pr_status.GhError


class Refused(Exception):
    pass


class UsageError(Exception):
    pass


# ---------- GraphQL ----------

OPERATION = re.compile(r"^\s*(?:query|mutation)\s+(\w+)")
PATCH = "PATCH "  # a REST request in a Change, which else holds a mutation

STATUSES_QUERY = """query Statuses($owner: String!, $name: String!) { repository(owner: $owner, name: $name) {
  planningStatuses(first: 100) { nodes { id name } } } }"""

# An issue's items in its projects, with the project's Status and Seq (Project.item picks this project's).
PROJECT_ITEMS = """projectItems(first: 20) { nodes { id project { number owner { ... on User { login } ... on Organization { login } } }
      fieldValues(first: 30) { nodes {
        ... on ProjectV2ItemFieldSingleSelectValue { name field { ... on ProjectV2FieldCommon { name } } }
        ... on ProjectV2ItemFieldNumberValue { number field { ... on ProjectV2FieldCommon { name } } } } } } }"""

ISSUE_QUERY = """query Issue($owner: String!, $name: String!, $number: Int!) { repository(owner: $owner, name: $name) {
  issue(number: $number) { id number title url state status { name } author { login } createdAt body
    issueType { name } labels(first: 100) { nodes { name } } milestone { title }
    parent { number title state } blockedBy(first: 50) { nodes { number title state } }
    issueFieldValues(first: 20) { nodes {
      ... on IssueFieldSingleSelectValue { name field { ... on IssueFieldSingleSelect { name } } }
      ... on IssueFieldDateValue { value field { ... on IssueFieldDate { name } } } } }
    """ + PROJECT_ITEMS + """ } } }"""

# GitHub returns the comments oldest first.
COMMENTS_QUERY = """query Comments($owner: String!, $name: String!, $number: Int!, $after: String) { repository(owner: $owner, name: $name) {
  issue(number: $number) { comments(first: 100, after: $after) { pageInfo { hasNextPage endCursor }
    nodes { author { login } createdAt body } } } } }"""

ISSUE_ID_QUERY = """query IssueId($owner: String!, $name: String!, $number: Int!) { repository(owner: $owner, name: $name) {
  issue(number: $number) { id number } } }"""

REPO_QUERY = """query Repo($owner: String!, $name: String!) { repository(owner: $owner, name: $name) { id
  issueTypes(first: 50) { nodes { id name } }
  issueFields(first: 50) { nodes { __typename ... on IssueFieldSingleSelect { id name options { id name } } ... on IssueFieldDate { id name } } }
  labels(first: 100) { pageInfo { hasNextPage endCursor } nodes { id name } }
  milestones(first: 100, states: OPEN) { pageInfo { hasNextPage endCursor } nodes { id title } } } }"""

# The pages after Repo's first page of labels and of open milestones, when a repository has more than 100.
LABELS_QUERY = """query Labels($owner: String!, $name: String!, $after: String) { repository(owner: $owner, name: $name) {
  labels(first: 100, after: $after) { pageInfo { hasNextPage endCursor } nodes { id name } } } }"""

MILESTONES_QUERY = """query Milestones($owner: String!, $name: String!, $after: String) { repository(owner: $owner, name: $name) {
  milestones(first: 100, after: $after, states: OPEN) { pageInfo { hasNextPage endCursor } nodes { id title } } } }"""

PROJECT_QUERY = """query Project($login: String!, $number: Int!) { repositoryOwner(login: $login) { ... on ProjectV2Owner {
  projectV2(number: $number) { id fields(first: 50) { nodes {
    ... on ProjectV2FieldCommon { id name dataType } } } } } } }"""

# Every item, unfiltered (no `query:`): the limit and `list` filter on their side, so no search syntax or limit can leave an item out.
# The item's own Status is the board's; the issue's is in its content.
ITEMS_QUERY = """query Items($login: String!, $number: Int!, $after: String) { repositoryOwner(login: $login) { ... on ProjectV2Owner {
  projectV2(number: $number) { items(first: 100, after: $after) {
    pageInfo { hasNextPage endCursor }
    nodes { content { ... on Issue { number title state status { name } repository { nameWithOwner } labels(first: 100) { nodes { name } } } }
      fieldValues(first: 30) { nodes {
        ... on ProjectV2ItemFieldSingleSelectValue { name field { ... on ProjectV2FieldCommon { name } } } } } } } } } } }"""

# The PRs whose merge closes the issue. GitHub links only a PR into the default branch by its `Closes` line.
CLOSING_PRS_QUERY = """query ClosingPrs($owner: String!, $name: String!, $number: Int!, $after: String) { repository(owner: $owner, name: $name) {
  issue(number: $number) { closedByPullRequestsReferences(first: 50, after: $after, includeClosedPrs: false) {
    pageInfo { hasNextPage endCursor } nodes { number state isDraft repository { nameWithOwner } } } } } }"""

OPEN_ISSUES_QUERY = """query OpenIssues($owner: String!, $name: String!, $after: String) { repository(owner: $owner, name: $name) {
  issues(first: 100, after: $after, states: OPEN) {
    pageInfo { hasNextPage endCursor }
    nodes { number title state status { name } repository { nameWithOwner } labels(first: 100) { nodes { name } }
      issueType { name } milestone { title } parent { number } blockedBy(first: 50) { nodes { number state } }
      issueFieldValues(first: 20) { nodes {
        ... on IssueFieldSingleSelectValue { name field { ... on IssueFieldSingleSelect { name } } } } }
      """ + PROJECT_ITEMS + """ } } } }"""

ADD_ITEM = """mutation AddItem($projectId: ID!, $contentId: ID!) {
  addProjectV2ItemById(input: { projectId: $projectId, contentId: $contentId }) { item { id } } }"""

SET_PROJECT_FIELD = """mutation SetProjectField($projectId: ID!, $itemId: ID!, $fieldId: ID!, $value: ProjectV2FieldValue!) {
  updateProjectV2ItemFieldValue(input: { projectId: $projectId, itemId: $itemId, fieldId: $fieldId, value: $value }) {
    projectV2Item { id } } }"""

SET_ISSUE_FIELD = """mutation SetIssueField($issueId: ID!, $fieldId: ID!, $optionId: ID!) {
  setIssueFieldValue(input: { issueId: $issueId, issueFields: [{ fieldId: $fieldId, singleSelectOptionId: $optionId }] }) {
    clientMutationId } }"""

# setIssueFieldValue's dateValue is a String (IssueFieldCreateOrUpdateInput), not the Date scalar of a project field's value.
SET_ISSUE_DATE = """mutation SetIssueDate($issueId: ID!, $fieldId: ID!, $date: String!) {
  setIssueFieldValue(input: { issueId: $issueId, issueFields: [{ fieldId: $fieldId, dateValue: $date }] }) { clientMutationId } }"""

SET_TYPE = """mutation SetType($issueId: ID!, $issueTypeId: ID!) {
  updateIssue(input: { id: $issueId, issueTypeId: $issueTypeId }) { issue { number } } }"""

SET_MILESTONE = """mutation SetMilestone($issueId: ID!, $milestoneId: ID!) {
  updateIssue(input: { id: $issueId, milestoneId: $milestoneId }) { issue { number } } }"""

ADD_LABELS = """mutation AddLabels($issueId: ID!, $labelIds: [ID!]!) {
  addLabelsToLabelable(input: { labelableId: $issueId, labelIds: $labelIds }) { clientMutationId } }"""

REMOVE_LABELS = """mutation RemoveLabels($issueId: ID!, $labelIds: [ID!]!) {
  removeLabelsFromLabelable(input: { labelableId: $issueId, labelIds: $labelIds }) { clientMutationId } }"""

SET_PARENT = """mutation SetParent($parentId: ID!, $issueId: ID!, $replaceParent: Boolean!) {
  addSubIssue(input: { issueId: $parentId, subIssueId: $issueId, replaceParent: $replaceParent }) { issue { number } } }"""

CREATE_ISSUE = """mutation CreateIssue($repositoryId: ID!, $title: String!, $body: String!, $statusId: ID!) {
  createIssue(input: { repositoryId: $repositoryId, title: $title, body: $body, statusId: $statusId }) { issue { number url } } }"""

ADD_COMMENT = """mutation AddComment($subjectId: ID!, $body: String!) {
  addComment(input: { subjectId: $subjectId, body: $body }) { commentEdge { node { url } } } }"""


def graphql(query: str, variables: dict[str, Any]) -> dict[str, Any]:
    """Runs one query or mutation (the request as JSON on gh's stdin, so every variable keeps its type) and returns its data.
    In a query, a NOT_FOUND error (an issue number that doesn't exist) leaves its field null for the caller; any other error, and
    any error of a mutation (NOT_FOUND there means an id that no longer resolves, and nothing was written), raises."""
    match = OPERATION.match(query)
    name = match[1] if match else "graphql"
    completed = pr_status.run_gh("api", "graphql", "--input", "-", stdin=json.dumps({"query": query, "variables": variables}))
    try:
        payload = json.loads(completed.stdout)
    except json.JSONDecodeError:
        payload = None
    if not isinstance(payload, dict):
        raise GhError(f"{name}: gh api graphql failed ({completed.returncode}): {completed.stderr.strip() or completed.stdout[:200]}")
    mutation = query.lstrip().startswith("mutation")
    errors = [e for e in payload.get("errors") or [] if mutation or e.get("type") != "NOT_FOUND"]
    if errors or (completed.returncode != 0 and not payload.get("errors")):
        messages = "; ".join(str(e.get("message")) for e in errors) or completed.stderr.strip()
        raise GhError(f"{name}: gh api graphql failed ({completed.returncode}): {messages}")
    return payload.get("data") or {}


def patch(request: str, body: dict[str, Any]) -> dict[str, Any]:
    """Runs one REST `PATCH <endpoint>` with the body as JSON on gh's stdin."""
    completed = pr_status.run_gh("api", "--method", "PATCH", request.removeprefix(PATCH), "--input", "-", stdin=json.dumps(body))
    if completed.returncode != 0:
        raise GhError(f"{request}: gh api failed ({completed.returncode}): {completed.stderr.strip()}")
    return json.loads(completed.stdout)


def repository(data: dict[str, Any], repo: Repo) -> dict[str, Any]:
    node = data.get("repository")
    if not node:
        raise UsageError(f"no repository {repo.full} (or gh can't see it)")
    return node


def pages(query: str, variables: dict[str, Any], connection: Callable[[dict[str, Any]], dict[str, Any]],
          first: dict[str, Any] | None = None) -> list[dict[str, Any]]:
    """Every node of a connection, page after page, each read after the last one's cursor; `first` is a first page another
    query already read, so only the pages after it are asked for."""
    page = first if first is not None else connection(graphql(query, {**variables, "after": None}))
    nodes = list(page["nodes"])
    while page["pageInfo"].get("hasNextPage"):
        page = connection(graphql(query, {**variables, "after": page["pageInfo"]["endCursor"]}))
        nodes.extend(page["nodes"])
    return nodes


# ---------- what GitHub has ----------

@dataclass
class Choice:
    """A single-select field (a project field or an issue field) or any other set of named ids."""
    kind: str
    id: str
    options: dict[str, str]  # name -> id, in GitHub's order

    def pick(self, name: str) -> tuple[str, str]:
        """The option's exact name and id for a name given in any case."""
        for option, option_id in self.options.items():
            if option.casefold() == name.casefold():
                return option, option_id
        raise UsageError(f"unknown {self.kind} {name!r}: one of {', '.join(self.options) or '(none)'}")


@dataclass
class Repo:
    owner: str
    name: str
    id: str = ""
    types: Choice | None = None
    fields: dict[str, Choice] = field(default_factory=dict)
    dates: dict[str, str] = field(default_factory=dict)  # date issue fields: name -> id
    labels: Choice | None = None
    milestones: Choice | None = None
    statuses: Choice = field(default_factory=lambda: Choice(STATUS_FIELD, "", {}))

    @property
    def full(self) -> str:
        return f"{self.owner}/{self.name}"

    def load_statuses(self) -> None:
        """Reads the issue statuses' ids. One of STATUSES that GitHub no longer has stops every command, which would else compare with a
        name no issue can have."""
        nodes = (repository(graphql(STATUSES_QUERY, {"owner": self.owner, "name": self.name}), self).get("planningStatuses") or {}).get("nodes") or []
        found = {n["name"]: n["id"] for n in nodes}
        missing = [name for name in STATUSES if name not in found]
        if missing:
            raise UsageError(f"{self.full} has no issue status {', '.join(missing)} (it has {', '.join(found) or 'none'}): GitHub changed its "
                             f"statuses, so STATUSES in project.py must change too")
        self.statuses = Choice(STATUS_FIELD, "", {name: found[name] for name in STATUSES})

    def load(self) -> Repo:
        data = repository(graphql(REPO_QUERY, {"owner": self.owner, "name": self.name}), self)
        self.id = data["id"]
        self.types = Choice("issue type", "", {n["name"]: n["id"] for n in data["issueTypes"]["nodes"]})
        self.fields = {n["name"]: Choice(n["name"], n["id"], {o["name"]: o["id"] for o in n["options"]})
                       for n in data["issueFields"]["nodes"] if n and n.get("__typename") == "IssueFieldSingleSelect"}
        self.dates = {n["name"]: n["id"] for n in data["issueFields"]["nodes"] if n and n.get("__typename") == "IssueFieldDate"}
        variables = {"owner": self.owner, "name": self.name}
        labels = pages(LABELS_QUERY, variables, lambda d: repository(d, self)["labels"], data["labels"])
        milestones = pages(MILESTONES_QUERY, variables, lambda d: repository(d, self)["milestones"], data["milestones"])
        self.labels = Choice("label", "", {n["name"]: n["id"] for n in labels})
        self.milestones = Choice("open milestone", "", {n["title"]: n["id"] for n in milestones})
        return self

    def issue_field(self, name: str) -> Choice:
        if name not in self.fields:
            raise UsageError(f"the repository has no issue field {name!r} (it has {', '.join(self.fields) or 'none'})")
        return self.fields[name]

    def date_field(self, name: str) -> str:
        if name not in self.dates:
            raise UsageError(f"the repository has no date issue field {name!r} (it has {', '.join(self.dates) or 'none'})")
        return self.dates[name]


@dataclass
class Project:
    owner: str
    number: int
    id: str = ""
    seq_id: str = ""

    def load(self) -> Project:
        owner = graphql(PROJECT_QUERY, {"login": self.owner, "number": self.number}).get("repositoryOwner") or {}
        project = owner.get("projectV2")
        if not project:
            raise UsageError(f"no project {self.owner}/{self.number}")
        self.id = project["id"]
        for node in project["fields"]["nodes"]:
            if node.get("name") == SEQ_FIELD and node.get("dataType") == "NUMBER":
                self.seq_id = node["id"]
        if not self.seq_id:
            raise UsageError(f"project {self.owner}/{self.number} has no number {SEQ_FIELD} field")
        return self

    def item(self, content: dict[str, Any]) -> Item | None:
        """The issue's item in this project, from a node with PROJECT_ITEMS; None for an issue outside it."""
        for item in content["projectItems"]["nodes"]:
            owner = ((item.get("project") or {}).get("owner") or {}).get("login") or ""
            if owner.casefold() == self.owner.casefold() and item["project"]["number"] == self.number:
                return Item(item["id"], board_status(item), field_value(item, SEQ_FIELD, "number"))
        return None


@dataclass
class Item:
    """An issue's item in the project."""
    id: str
    status: str | None  # the board's column, not the issue's status
    seq: float | None


def field_value(item: dict[str, Any], name: str, kind: str) -> Any:
    """A project item's value of a field (`kind`: name for a single select, number for a number)."""
    return next((v.get(kind) for v in item["fieldValues"]["nodes"] if v and (v.get("field") or {}).get("name") == name), None)


def board_status(item: dict[str, Any]) -> str | None:
    return field_value(item, STATUS_FIELD, "name")


def issue_status(content: dict[str, Any]) -> str | None:
    """The issue's own status; None for an issue that has none yet (one from before GitHub's statuses)."""
    return (content.get("status") or {}).get("name")


@dataclass
class Issue:
    number: int
    id: str
    title: str = ""
    url: str = ""
    state: str = "OPEN"
    author: str | None = None
    date: str = ""
    body: str = ""
    type: str | None = None
    labels: list[str] = field(default_factory=list)
    milestone: str | None = None
    parent: dict[str, Any] | None = None
    blockers: list[dict[str, Any]] = field(default_factory=list)
    fields: dict[str, str] = field(default_factory=dict)
    item_id: str | None = None
    status: str | None = None
    seq: float | None = None

    @property
    def open_blockers(self) -> list[dict[str, Any]]:
        return [b for b in self.blockers if b.get("state") == "OPEN"]

    def has_label(self, name: str) -> bool:
        return any(label.casefold() == name.casefold() for label in self.labels)


def issue_node(data: dict[str, Any], repo: Repo, number: int) -> dict[str, Any]:
    node = repository(data, repo).get("issue")
    if not node:
        raise UsageError(f"no issue #{number} in {repo.full}")
    return node


def read_issue(repo: Repo, project: Project, number: int) -> Issue:
    node = issue_node(graphql(ISSUE_QUERY, {"owner": repo.owner, "name": repo.name, "number": number}), repo, number)
    issue = Issue(number=node["number"], id=node["id"], title=node["title"], url=node["url"], state=node["state"],
                  author=(node.get("author") or {}).get("login"), date=node["createdAt"], body=node["body"],
                  type=(node.get("issueType") or {}).get("name"), labels=[n["name"] for n in node["labels"]["nodes"]],
                  milestone=(node.get("milestone") or {}).get("title"), parent=node.get("parent"),
                  blockers=list(node["blockedBy"]["nodes"]), status=issue_status(node))
    for value in node["issueFieldValues"]["nodes"]:
        if value and value.get("field"):
            issue.fields[value["field"]["name"]] = value.get("name") or value.get("value") or ""
    item = project.item(node)
    if item:
        issue.item_id, issue.seq = item.id, item.seq
    return issue


def issue_id(repo: Repo, number: int) -> str:
    return issue_node(graphql(ISSUE_ID_QUERY, {"owner": repo.owner, "name": repo.name, "number": number}), repo, number)["id"]


def read_comments(repo: Repo, number: int) -> list[dict[str, Any]]:
    """Every comment of the issue, oldest first."""
    nodes = pages(COMMENTS_QUERY, {"owner": repo.owner, "name": repo.name, "number": number},
                  lambda data: issue_node(data, repo, number)["comments"])
    return [{"author": (n.get("author") or {}).get("login"), "date": n["createdAt"], "body": n["body"]} for n in nodes]


# ---------- output ----------

def seq_text(seq: float | None) -> str:
    if seq is None:
        return "-"
    return str(int(seq)) if float(seq).is_integer() else repr(float(seq))


def issue_ref(item: dict[str, Any] | None) -> str:
    return f"#{item['number']} ({str(item.get('state', '?')).lower()})" if item else "-"


def other_fields(issue: Issue) -> dict[str, str]:
    """The issue fields other than Priority and Effort (Target date): name -> value."""
    return {name: value for name, value in issue.fields.items() if name not in (PRIORITY_FIELD, EFFORT_FIELD)}


def print_issue(issue: Issue) -> None:
    print(f"#{issue.number} {issue.title} ({issue.state.lower()})")
    print(f"  {issue.url}")
    extra = "".join(f" · {name} {value}" for name, value in other_fields(issue).items())
    print(f"  type {issue.type or '-'} · {PRIORITY_FIELD} {issue.fields.get(PRIORITY_FIELD, '-')} · {EFFORT_FIELD} "
          f"{issue.fields.get(EFFORT_FIELD, '-')}{extra} · {SEQ_FIELD} {seq_text(issue.seq)} · {STATUS_FIELD} "
          f"{issue.status or '-'}{'' if issue.item_id else ' (not in the project)'}")
    blockers = ", ".join(issue_ref(b) for b in issue.blockers) or "-"
    print(f"  labels {', '.join(issue.labels) or '-'} · milestone {issue.milestone or '-'} · parent {issue_ref(issue.parent)}"
          f" · blocked by {blockers}")


def issue_json(issue: Issue, comments: list[dict[str, Any]]) -> str:
    """What print_issue prints, and the author, date, body and comments, as one JSON object."""
    return json.dumps({
        "number": issue.number, "title": issue.title, "url": issue.url, "state": issue.state, "author": issue.author, "date": issue.date,
        "type": issue.type, "priority": issue.fields.get(PRIORITY_FIELD), "effort": issue.fields.get(EFFORT_FIELD),
        "otherFields": other_fields(issue), "seq": issue.seq, "status": issue.status, "inProject": issue.item_id is not None,
        "labels": issue.labels, "milestone": issue.milestone, "parent": issue.parent, "blockers": issue.blockers,
        "body": issue.body, "comments": comments}, ensure_ascii=False, indent=2)


def single_selects(content: dict[str, Any]) -> dict[str, str]:
    """The issue's single-select issue fields (Priority, Effort): name -> option."""
    return {v["field"]["name"]: v["name"] for v in content["issueFieldValues"]["nodes"] if v and v.get("field") and v.get("name")}


def outside_note(item: Item | None) -> str:
    return "" if item else " · not in the project"


def list_line(content: dict[str, Any], item: Item | None, note: str = "") -> str:
    fields = single_selects(content)
    parent = (content.get("parent") or {}).get("number")
    return (f"#{content['number']:<5} {seq_text(item.seq if item else None):<9} {issue_status(content) or '-':<12} "
            f"{fields.get(PRIORITY_FIELD) or '-':<8} {fields.get(EFFORT_FIELD) or '-':<6} {content['title']}{outside_note(item)}{note}"
            f" · labels {', '.join(n['name'] for n in content['labels']['nodes']) or '-'}"
            f" · milestone {(content.get('milestone') or {}).get('title') or '-'} · parent {f'#{parent}' if parent else '-'}")


# ---------- changes ----------

@dataclass
class Change:
    what: str                      # "Status Todo", for the output
    query: str                     # a GraphQL mutation, or "PATCH <endpoint>" for REST
    variables: dict[str, Any]      # the mutation's variables, or the REST request's body
    holds: Callable[[Issue], bool]  # whether the issue read back has the value


def status_change(repo: Repo, number: int | str, status: str) -> Change:
    """Sets the issue's status through REST, which takes it by name. GitHub ignores it, without an error,
    in a repository without issue statuses, so the value is read back."""
    return Change(f"{STATUS_FIELD} {status}", f"{PATCH}repos/{repo.full}/issues/{number}", {"status": status}, lambda i: i.status == status)


class Writer:
    def __init__(self, dry_run: bool) -> None:
        self.dry_run = dry_run

    def run(self, change: Change, verb: str = "set") -> dict[str, Any]:
        if self.dry_run:
            match = OPERATION.match(change.query)
            request = f"mutation {match[1]}" if match else change.query
            print(f"would {verb} {change.what}: {request} {json.dumps(change.variables, ensure_ascii=False)}")
            return {}
        data = patch(change.query, change.variables) if change.query.startswith(PATCH) else graphql(change.query, change.variables)
        print(f"{verb} {change.what}")
        return data


def refuse_maintainer_only(issue: Issue) -> None:
    if issue.has_label(MAINTAINER_ONLY):
        raise Refused(f"#{issue.number} is labelled {MAINTAINER_ONLY}: only the maintainer changes it")


def refuse_closed(issue: Issue) -> None:
    if issue.state != "OPEN":
        raise Refused(f"#{issue.number} is {issue.state.lower()}")


def add_item(issue: Issue, repo: Repo, project: Project, writer: Writer) -> str:
    """Adds the issue to the project and returns the new item's id (a placeholder on a dry run). When the auto-add workflow added
    it between the read and the add (#583: `new`'s AddItem lost that race), the item it made is read back and used."""
    change = Change(f"{f'#{issue.number}' if issue.number else 'the new issue'} into project {project.owner}/{project.number}", ADD_ITEM,
                    {"projectId": project.id, "contentId": issue.id}, lambda i: i.item_id is not None)
    try:
        data = writer.run(change, "add")
    except GhError as error:
        if ALREADY_IN_PROJECT not in str(error):
            raise
        item_id = read_issue(repo, project, issue.number).item_id
        if item_id is None:
            raise
        print(f"#{issue.number} is in project {project.owner}/{project.number} already (the auto-add workflow added it)")
        return item_id
    return ((data.get("addProjectV2ItemById") or {}).get("item") or {}).get("id") or NEW_ITEM_ID


def plan(args: argparse.Namespace, issue: Issue, repo: Repo, project: Project) -> tuple[list[Change], list[str]]:
    """The changes the options ask for that the issue doesn't have yet, and a line for each value it already has."""
    changes: list[Change] = []
    kept: list[str] = []

    def add(what: str, already: bool, query: str, variables: dict[str, Any], holds: Callable[[Issue], bool]) -> None:
        if already:
            kept.append(f"{what} already")
        else:
            changes.append(Change(what, query, variables, holds))

    if args.status:
        name = repo.statuses.pick(args.status)[0]
        if name in CLOSING:
            raise Refused(f"agents don't set {STATUS_FIELD} {name}, which closes the issue: a merged PR's `Closes #<n>` line closes it, and the "
                          f"maintainer closes an issue by hand")
        change = status_change(repo, issue.number or NEW_ISSUE_NUMBER, name)
        add(change.what, issue.status == name, change.query, change.variables, change.holds)
    if args.seq is not None:
        seq = args.seq
        add(f"{SEQ_FIELD} {seq_text(seq)}", issue.seq is not None and abs(issue.seq - seq) < SEQ_TOLERANCE, SET_PROJECT_FIELD,
            {"projectId": project.id, "itemId": issue.item_id or NEW_ITEM_ID, "fieldId": project.seq_id, "value": {"number": seq}},
            lambda i, seq=seq: i.seq is not None and abs(i.seq - seq) < SEQ_TOLERANCE)
    for field_name, value in ((PRIORITY_FIELD, args.priority), (EFFORT_FIELD, args.effort)):
        if value:
            choice = repo.issue_field(field_name)
            name, option = choice.pick(value)
            add(f"{field_name} {name}", issue.fields.get(field_name) == name, SET_ISSUE_FIELD,
                {"issueId": issue.id, "fieldId": choice.id, "optionId": option},
                lambda i, f=field_name, name=name: i.fields.get(f) == name)
    if args.target_date:
        field_id = repo.date_field(TARGET_DATE_FIELD)
        add(f"{TARGET_DATE_FIELD} {args.target_date}", (issue.fields.get(TARGET_DATE_FIELD) or "")[:10] == args.target_date,
            SET_ISSUE_DATE, {"issueId": issue.id, "fieldId": field_id, "date": args.target_date},
            lambda i, d=args.target_date: (i.fields.get(TARGET_DATE_FIELD) or "")[:10] == d)
    if args.type:
        assert repo.types is not None
        name, type_id = repo.types.pick(args.type)
        add(f"type {name}", issue.type == name, SET_TYPE, {"issueId": issue.id, "issueTypeId": type_id},
            lambda i, name=name: i.type == name)
    if args.milestone:
        assert repo.milestones is not None
        name, milestone_id = repo.milestones.pick(args.milestone)
        add(f"milestone {name}", issue.milestone == name, SET_MILESTONE, {"issueId": issue.id, "milestoneId": milestone_id},
            lambda i, name=name: i.milestone == name)
    if args.label or args.remove_label:
        assert repo.labels is not None
        both = {label.casefold() for label in args.label} & {label.casefold() for label in args.remove_label}
        if both:
            raise UsageError(f"a label to add and to remove: {', '.join(sorted(both))}")
        added = dict(repo.labels.pick(label) for label in args.label)
        missing = {name: label_id for name, label_id in added.items() if not issue.has_label(name)}
        kept.extend(f"label {name} already" for name in added if name not in missing)
        if missing:
            changes.append(Change(f"label {', '.join(missing)}", ADD_LABELS, {"issueId": issue.id, "labelIds": list(missing.values())},
                                  lambda i, names=tuple(missing): all(i.has_label(n) for n in names)))
        removed = dict(repo.labels.pick(label) for label in args.remove_label)
        present = {name: label_id for name, label_id in removed.items() if issue.has_label(name)}
        kept.extend(f"label {name} absent already" for name in removed if name not in present)
        if present:
            changes.append(Change(f"no label {', '.join(present)}", REMOVE_LABELS,
                                  {"issueId": issue.id, "labelIds": list(present.values())},
                                  lambda i, names=tuple(present): not any(i.has_label(n) for n in names)))
    if args.parent is not None:
        if args.parent == issue.number:
            raise UsageError(f"#{issue.number} can't be its own parent")
        current = (issue.parent or {}).get("number")
        if current == args.parent:
            kept.append(f"parent #{args.parent} already")
        else:
            changes.append(Change(f"parent #{args.parent}" + (f" (was #{current})" if current else ""), SET_PARENT,
                                  {"parentId": issue_id(repo, args.parent), "issueId": issue.id, "replaceParent": current is not None},
                                  lambda i, p=args.parent: (i.parent or {}).get("number") == p))
    return changes, kept


def needs_repo(args: argparse.Namespace) -> bool:
    return bool(args.type or args.priority or args.effort or args.target_date or args.milestone or args.label or args.remove_label)


def apply(args: argparse.Namespace, repo: Repo, project: Project, issue: Issue, writer: Writer, new: bool = False) -> int:
    """Triage: adds the issue to the project when needed, writes the changes, then reads the issue back until they hold."""
    if not new:
        refuse_maintainer_only(issue)
        refuse_closed(issue)
    # Planned before the first write, so an unknown name or parent stops the run with nothing written.
    changes, kept = plan(args, issue, repo, project)
    added = issue.item_id is None
    if added:
        item_id = add_item(issue, repo, project, writer)
        for change in changes:
            if change.variables.get("itemId") == NEW_ITEM_ID:
                change.variables["itemId"] = item_id
    for line in kept:
        print(line)
    for change in changes:
        writer.run(change)
    if writer.dry_run:
        return 0
    if not changes and not added:
        print("nothing to change")
        print_issue(issue)
        return 0

    def read() -> Issue:
        return read_issue(repo, project, issue.number)

    state = read()
    # A new issue may have been added by the auto-add workflow first (added is then False), and a workflow's Status may come late.
    recheck = added or new
    retries = 0
    for round_ in range(VERIFY_ROUNDS + 1):
        failing = [c for c in changes if not c.holds(state)]
        if (not failing and not recheck) or round_ == VERIFY_ROUNDS:
            break
        time.sleep(args.settle)
        for change in failing:
            print(f"{change.what} didn't hold: setting it again")
            writer.run(change)
        retries += bool(failing)
        recheck = False
        state = read()
    print_issue(state)
    failing = [c for c in changes if not c.holds(state)]
    for change in failing:
        print(f"FAILED: {change.what} didn't hold, set again {retries} time(s)", file=sys.stderr)
    return 1 if failing else 0


# ---------- commands ----------

@dataclass
class Context:
    repo: Repo
    project: Project
    writer: Writer

    def project_items(self, data: dict[str, Any]) -> dict[str, Any]:
        """The project's item connection in a page of an item query."""
        project = (data.get("repositoryOwner") or {}).get("projectV2")
        if not project:
            raise UsageError(f"no project {self.project.owner}/{self.project.number}")
        return project["items"]

    def items(self) -> list[dict[str, Any]]:
        """Every item of the project: an issue's content, null for an item the token can't see, {} for a pull request or a draft."""
        return pages(ITEMS_QUERY, {"login": self.project.owner, "number": self.project.number}, self.project_items)

    def open_issues(self) -> list[tuple[dict[str, Any], Item | None]]:
        """Every open issue of the repository with its item in the project (None outside it)."""
        nodes = pages(OPEN_ISSUES_QUERY, {"owner": self.repo.owner, "name": self.repo.name}, lambda data: repository(data, self.repo)["issues"])
        return [(content, self.project.item(content)) for content in nodes if content["state"] == "OPEN"]


def is_maintainer_only(content: dict[str, Any]) -> bool:
    return any(label["name"].casefold() == MAINTAINER_ONLY.casefold() for label in content["labels"]["nodes"])


def slot_reason(content: dict[str, Any]) -> str | None:
    """Why an issue In progress or In review holds a slot, or None when a PR that closes it is ready for the maintainer: open, not a draft, without
    a conflict with its base, green, without an open code-scanning alert."""
    owner, _, name = content["repository"]["nameWithOwner"].partition("/")
    repo, number = Repo(owner, name), content["number"]
    reasons: list[str] = []
    for pr in pages(CLOSING_PRS_QUERY, {"owner": owner, "name": name, "number": number},
                    lambda data: issue_node(data, repo, number)["closedByPullRequestsReferences"]):
        if pr["state"] != "OPEN":
            continue
        if pr["isDraft"]:
            reasons.append(f"PR #{pr['number']} is a draft")
            continue
        where = (str(pr["number"]), pr["repository"]["nameWithOwner"])
        details = pr_status.read_pr(*where)
        if pr_status.conflicts(details):
            reasons.append(f"PR #{pr['number']} conflicts with {details.get('baseRefName') or 'its base'}")
            continue
        if details.get("mergeable") != "MERGEABLE":  # UNKNOWN: GitHub works it out after a push to either branch, when it is asked
            reasons.append(f"GitHub doesn't know yet whether PR #{pr['number']} conflicts with its base (try again in a minute)")
            continue
        checks = pr_status.read_checks(*where)
        if not checks.green:
            reasons.append(f"PR #{pr['number']} isn't green: {checks.progress()}")
            continue
        try:
            alerts = pr_status.read_alerts(*where)
        except GhError as error:
            reasons.append(f"PR #{pr['number']}'s code-scanning alerts can't be read: {error}")
            continue
        if not alerts:
            return None
        reasons.append(f"PR #{pr['number']} has {len(alerts)} open code-scanning alert(s)")
    return "; ".join(reasons) or "no open PR closes it"


def refuse_over_limit(ctx: Context, wanted: str | None, current: str | None = None) -> None:
    """Refuses to set In progress or In review while MAX_IN_PROGRESS issues hold a slot; an issue that already has one of them
    (`current`) has its own slot."""
    if not wanted or ctx.repo.statuses.pick(wanted)[0] not in STARTED or current in STARTED:
        return
    items = ctx.items()
    # null is an item the token can't see: it may be an issue, and only the board says that it was started, so it counts.
    unseen = [node for node in items if node.get("content") is None and board_status(node) in STARTED]
    started: dict[tuple[str, int], dict[str, Any]] = {}  # an issue can be in both lists
    for content in [*(node.get("content") or {} for node in items), *(content for content, _ in ctx.open_issues())]:
        if "number" in content and issue_status(content) in STARTED and not is_maintainer_only(content):
            started[content["repository"]["nameWithOwner"], content["number"]] = content
    if len(started) + len(unseen) < MAX_IN_PROGRESS:
        return
    held = ["  (gh can't see this item)" for _ in unseen]
    for content in started.values():
        reason = slot_reason(content)
        if reason:
            held.append(f"  #{content['number']} ({issue_status(content)}) {content['title']}: {reason}")
    if len(held) >= MAX_IN_PROGRESS:
        raise Refused(f"{len(held)} issues {' or '.join(STARTED)} hold a slot, and the limit is {MAX_IN_PROGRESS}:\n" + "\n".join(held)
                      + "\nA slot is free once an issue's PR is open, not a draft, without conflicts, green and without open "
                      "code-scanning alerts; only the maintainer lifts the limit")


def cmd_show(args: argparse.Namespace, ctx: Context) -> int:
    issue = read_issue(ctx.repo, ctx.project, args.number)
    if args.json:
        print(issue_json(issue, read_comments(ctx.repo, args.number)))
    else:
        print_issue(issue)
    return 0


def cmd_ready(args: argparse.Namespace, ctx: Context) -> int:
    ctx.project.load()  # a project gh can't see is an error, not a list of issues outside it
    ctx.repo.load()
    priorities = list(ctx.repo.issue_field(PRIORITY_FIELD).options)
    rows: list[tuple[int, float, int, str]] = []
    for content, item in ctx.open_issues():
        if issue_status(content) != TODO or is_maintainer_only(content):
            continue
        seq = item.seq if item else None
        priority = single_selects(content).get(PRIORITY_FIELD)
        blocked = [b["number"] for b in content["blockedBy"]["nodes"] if b.get("state") == "OPEN"]
        rank = priorities.index(priority) if priority in priorities else len(priorities)
        line = f"#{content['number']:<5} {priority or '-':<7} {seq_text(seq):<9} {content['title']}{outside_note(item)}"
        if blocked:
            line += "  · blocked by " + ", ".join(f"#{n}" for n in blocked)
        rows.append((rank, math.inf if seq is None else seq, content["number"], line))
    if not rows:
        print(f"no {TODO} issue without {MAINTAINER_ONLY}")
    for row in sorted(rows):
        print(row[3])
    return 0


def cmd_list(args: argparse.Namespace, ctx: Context) -> int:
    statuses = list(dict.fromkeys(ctx.repo.statuses.pick(name)[0] for name in args.status))
    # Issues without a Status, and open ones outside the project, are ones a workflow missed: to triage, as a Draft is.
    untriaged = not statuses or DRAFT in statuses

    def unsorted(content: dict[str, Any]) -> bool:
        """Listed with the Drafts: a sorted issue has a Priority (an epic may have none), so the issue-status workflow didn't make
        this one a Draft."""
        return (DRAFT in statuses and issue_status(content) == BACKLOG and PRIORITY_FIELD not in single_selects(content)
                and (content.get("issueType") or {}).get("name") != EPIC)

    def asked(status: str | None) -> bool:
        return not statuses or status in statuses

    def shown(content: dict[str, Any]) -> bool:
        return args.all or not is_maintainer_only(content)

    rows: list[tuple[float, int, str]] = []
    other: list[tuple[int, str]] = []  # open issues whose board shows another Status
    for content, item in ctx.open_issues():
        if not shown(content):
            continue
        number, status = content["number"], issue_status(content)
        listed = asked(status) or unsorted(content) or (untriaged and (status is None or item is None))
        if listed:
            rows.append((math.inf if item is None or item.seq is None else item.seq, number,
                         list_line(content, item, f" · in {BACKLOG} without a {PRIORITY_FIELD}: not sorted yet" if unsorted(content) else "")))
        if item and (item.status or "").casefold() != (status or "").casefold() and (listed or asked(item.status)):
            other.append((number, f"{status or '-'}, board {item.status or '-'}"))
    # Closed issues whose board still shows an open Status: the project's "Item closed" workflow didn't run for them.
    closed: list[tuple[int, str]] = []
    for node in ctx.items():
        content, board = node.get("content") or {}, board_status(node)
        if (content.get("state", "OPEN") != "OPEN" and content["repository"]["nameWithOwner"].casefold() == ctx.repo.full.casefold()
                and board not in CLOSING and shown(content) and (asked(board) or (untriaged and board is None))):
            closed.append((content["number"], board or "no Status"))
    if not rows:
        print(f"no open issue{f' with {STATUS_FIELD} ' + ' or '.join(statuses) if statuses else ''}"
              f"{'' if args.all else f' without {MAINTAINER_ONLY}'}")
    else:
        print(f"{'#':<6} {SEQ_FIELD:<9} {STATUS_FIELD:<12} {PRIORITY_FIELD:<8} {EFFORT_FIELD:<6} Title")
        for row in sorted(rows):
            print(row[2])
    for what, found in (("closed, but the board shows an open Status (the project's Item closed workflow didn't run)", closed),
                        ("the board shows another Status than the issue", other)):
        if found:
            print(f"{what}: " + ", ".join(f"#{number} ({value})" for number, value in sorted(found)))
    return 0


def cmd_status(args: argparse.Namespace, ctx: Context, status: str | None = None) -> int:
    ctx.project.load()
    issue = read_issue(ctx.repo, ctx.project, args.number)
    if status == IN_PROGRESS:
        refuse_maintainer_only(issue)
        refuse_closed(issue)
        if issue.status not in (TODO, IN_PROGRESS):
            raise Refused(f"#{issue.number} has {STATUS_FIELD} {issue.status or '(none)'}, not {TODO}: only the maintainer decides "
                          f"that it starts")
        if issue.open_blockers:
            raise Refused(f"#{issue.number} is blocked by " + ", ".join(issue_ref(b) for b in issue.open_blockers)
                          + ": start it only when they are closed, or when the maintainer decides it starts anyway")
    refuse_over_limit(ctx, status or args.status, issue.status)
    triage = argparse.Namespace(**{**vars(blank_triage()), "status": status or args.status, "settle": args.settle})
    return apply(triage, ctx.repo, ctx.project, issue, ctx.writer)


def cmd_start(args: argparse.Namespace, ctx: Context) -> int:
    return cmd_status(args, ctx, IN_PROGRESS)


def cmd_triage(args: argparse.Namespace, ctx: Context) -> int:
    ctx.project.load()
    if needs_repo(args):
        ctx.repo.load()
    issue = read_issue(ctx.repo, ctx.project, args.number)
    refuse_over_limit(ctx, args.status, issue.status)
    return apply(args, ctx.repo, ctx.project, issue, ctx.writer)


def read_text(path: str, what: str) -> str:
    try:
        text = Path(path).read_text(encoding="utf-8")
    except OSError as error:
        raise UsageError(f"can't read the {what} {path}: {error.strerror or error}") from error
    if not text.strip():
        raise UsageError(f"the {what} {path} is empty")
    return text


def cmd_new(args: argparse.Namespace, ctx: Context) -> int:
    body = read_text(args.body_file, "body file")
    if not args.title.strip():
        raise UsageError("the title is empty")
    ctx.project.load()
    ctx.repo.load()
    args.status = args.status or DRAFT
    # Every name, the parent and the Status checked before the issue exists: a usage error after CreateIssue would leave an
    # issue behind, and a re-run would open a duplicate.
    plan(args, Issue(number=0, id=NEW_ISSUE_ID), ctx.repo, ctx.project)
    refuse_over_limit(ctx, args.status)
    change = Change(f"issue {args.title!r} in {ctx.repo.full}", CREATE_ISSUE,
                    {"repositoryId": ctx.repo.id, "title": args.title, "body": body, "statusId": ctx.repo.statuses.pick(DRAFT)[1]}, lambda i: True)
    data = ctx.writer.run(change, "create")
    if ctx.writer.dry_run:
        issue = Issue(number=0, id=NEW_ISSUE_ID, status=DRAFT)
        return apply(args, ctx.repo, ctx.project, issue, ctx.writer, new=True)
    created = data["createIssue"]["issue"]
    print(created["url"])
    issue = read_issue(ctx.repo, ctx.project, created["number"])
    return apply(args, ctx.repo, ctx.project, issue, ctx.writer, new=True)


def cmd_note(args: argparse.Namespace, ctx: Context) -> int:
    body = read_text(args.file, "file")
    issue = read_issue(ctx.repo, ctx.project, args.number)
    refuse_maintainer_only(issue)
    data = ctx.writer.run(Change(f"a comment on #{issue.number}", ADD_COMMENT, {"subjectId": issue.id, "body": body},
                                 lambda i: True), "post")
    if data:
        print(data["addComment"]["commentEdge"]["node"]["url"])
    return 0


# ---------- arguments ----------

def issue_number(text: str) -> int:
    if not text.lstrip("#").isdigit():
        raise argparse.ArgumentTypeError(f"an issue number is digits: {text!r}")
    return int(text.lstrip("#"))


def seq_number(text: str) -> float:
    try:
        value = float(text)
    except ValueError:
        raise argparse.ArgumentTypeError(f"a Seq is a number: {text!r}") from None
    if not math.isfinite(value):
        raise argparse.ArgumentTypeError(f"a Seq is a finite number: {text!r}")
    return value


def iso_date(text: str) -> str:
    try:
        if DATE.match(text):
            return datetime.date.fromisoformat(text).isoformat()
    except ValueError:
        pass
    raise argparse.ArgumentTypeError(f"a date is YYYY-MM-DD: {text!r}")


def add_triage_options(parser: argparse.ArgumentParser) -> None:
    parser.add_argument("--type", help="the issue type, one of the repository's (e.g. Task)")
    parser.add_argument("--priority", help="the Priority issue field (e.g. High)")
    parser.add_argument("--effort", help="the Effort issue field (e.g. M)")
    parser.add_argument("--target-date", type=iso_date, help="the Target date issue field, YYYY-MM-DD")
    parser.add_argument("--seq", type=seq_number, help="the project's Seq")
    parser.add_argument("--label", action="append", default=[], help="a label to add (repeatable; it must exist)")
    parser.add_argument("--remove-label", action="append", default=[], help="a label to remove (repeatable)")
    parser.add_argument("--parent", type=issue_number, help="the parent issue (an epic); replaces another parent")
    parser.add_argument("--milestone", help="an open milestone's title")
    parser.add_argument("--status", help=f"the issue's Status: {', '.join(s for s in STATUSES if s not in CLOSING)}")


def blank_triage() -> argparse.Namespace:
    parser = argparse.ArgumentParser()
    add_triage_options(parser)
    return parser.parse_args([])


def parse(argv: list[str]) -> argparse.Namespace:
    common = argparse.ArgumentParser(add_help=False)
    common.add_argument("--repo", help="owner/name (default: the repository gh sees from here)")
    common.add_argument("--project", default=DEFAULT_PROJECT, help=f"owner/number of the project (default: {DEFAULT_PROJECT})")
    writes = argparse.ArgumentParser(add_help=False)
    writes.add_argument("--dry-run", action="store_true", help="print each write with its values and write nothing")
    writes.add_argument("--settle", type=float, default=5.0, help="seconds before a value that didn't hold is set again (5)")
    # The options go after the command: a subparser's defaults would overwrite the same option given before it.
    parser = argparse.ArgumentParser(prog="project.py", description="Read and set an issue's status, project and issue fields.")
    commands = parser.add_subparsers(dest="command", required=True)
    show = commands.add_parser("show", parents=[common], help="print the issue's fields")
    show.add_argument("number", type=issue_number)
    show.add_argument("--json", action="store_true", help="one JSON object, with the author, body and every comment too")
    show.set_defaults(run=cmd_show)
    ready = commands.add_parser("ready", parents=[common], help=f"the {TODO} issues without {MAINTAINER_ONLY}, by Priority, then Seq")
    ready.set_defaults(run=cmd_ready)
    listing = commands.add_parser("list", parents=[common], help="open issues by Seq, filtered by Status (maintainer-only left out)")
    listing.add_argument("--status", action="append", default=[], help=f"a Status to list (repeatable); with {DRAFT} or none, also "
                         f"issues without a Status or outside the project; with {DRAFT}, also those in {BACKLOG} without a {PRIORITY_FIELD}")
    listing.add_argument("--all", action="store_true", help=f"also issues labelled {MAINTAINER_ONLY}")
    listing.set_defaults(run=cmd_list)
    start = commands.add_parser("start", parents=[common, writes], help=f"Status {IN_PROGRESS} (refused unless {TODO}, unblocked "
                                   f"and fewer than {MAX_IN_PROGRESS} issues {' or '.join(STARTED)} hold a slot)")
    start.add_argument("number", type=issue_number)
    start.set_defaults(run=cmd_start)
    status = commands.add_parser("status", parents=[common, writes], help=f"set the Status ({' and '.join(STARTED)} within the same limit as start)")
    status.add_argument("number", type=issue_number)
    status.add_argument("status")
    status.set_defaults(run=cmd_status)
    triage = commands.add_parser("triage", parents=[common, writes], help="set the given fields")
    triage.add_argument("number", type=issue_number)
    add_triage_options(triage)
    triage.set_defaults(run=cmd_triage)
    new = commands.add_parser("new", parents=[common, writes], help="create an issue and triage it")
    new.add_argument("--title", required=True)
    new.add_argument("--body-file", required=True)
    add_triage_options(new)
    new.set_defaults(run=cmd_new)
    note = commands.add_parser("note", parents=[common, writes], help="post a file as a comment")
    note.add_argument("number", type=issue_number)
    note.add_argument("--file", required=True)
    note.set_defaults(run=cmd_note)
    return parser.parse_args(argv)


def main(argv: list[str]) -> int:
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    args = parse(argv)
    owner, _, number = args.project.partition("/")
    if not owner or not number.isdigit():
        print(f"project.py: error: --project is <owner>/<number>, not {args.project!r}", file=sys.stderr)
        return 2
    try:
        full = pr_status.repository(args.repo)
        repo_owner, _, repo_name = full.partition("/")
        if not repo_owner or not repo_name:
            raise UsageError(f"--repo is <owner>/<name>, not {full!r}")
        ctx = Context(Repo(repo_owner, repo_name), Project(owner, int(number)), Writer(getattr(args, "dry_run", False)))
        ctx.repo.load_statuses()
        return args.run(args, ctx)
    except Refused as error:
        print(f"REFUSED: {error}", file=sys.stderr)
        return 1
    except UsageError as error:
        print(f"project.py: error: {error}", file=sys.stderr)
        return 2
    except GhError as error:
        print(error, file=sys.stderr)
        return 3


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
