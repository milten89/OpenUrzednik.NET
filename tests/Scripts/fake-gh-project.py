"""A fake `gh` for the section W edge tests of .github/scripts/project.py: it answers `gh repo view`, `gh pr view`, `gh pr checks`, a PR's open
code-scanning alerts (`gh api --paginate`), the REST request that sets an issue's status (`gh api --method PATCH`, called SetStatus here) and
the GraphQL operations project.py sends (`gh api graphql --input -`, by operation name) from a state file, and applies the changes to it.

An issue's `status` in the state file is GitHub's issue status (`statuses` names them, with their ids), and the board's column follows it,
as with the project's sync on; `board` is a column that differs (null: none).

An issue's `prs` in the state file are the PRs that close it, each {"number", "checks"} and, when it isn't open, ready and free of
conflicts, "state", "draft", "mergeable" or "merge_state" (GitHub's mergeable and mergeStateStatus). `checks` is a bucket per check, the
first one CodeQL's (null: that check isn't registered). ClosingPrs answers them in pages of COMMENT_PAGE, whatever their state. A PR's
`alerts` are the rules of its open code-scanning alerts (none when the key is missing); they are answered only for the PR's merge ref and
state=open, and the switch fail with PrAlerts makes that call fail. `gh pr checks` exits as gh does: 1 without output for no checks, 1 when
one failed, 8 on a pending one.

Files in $WDIR: state.json (the repository, the project and the issues; edge-tests.sh writes it), calls (a line per call:
`<operation> <variables as JSON>`, appended), and the switches: fail (an operation name: that call fails as gh does, exit 1 with a
message on stderr), error (an operation name: that call answers with a GraphQL error that isn't NOT_FOUND, INSUFFICIENT_SCOPES, as
GitHub does for a token without the `project` scope), notfound (an operation name: that call answers NOT_FOUND, as for an id that
no longer resolves), workflow (after an add to the project, the Nth Issue read of that issue finds Status Draft once, as a
workflow may set it; N is the file's content, 1 when it is empty), autoadd (CreateIssue also adds the new issue to the project, as
the auto-add workflow may before project.py does), lateadd (the auto-add workflow adds the issue just before project.py's AddItem,
which then fails as GitHub answers it; with the content "ghost", AddItem fails so but the issue stays outside the project), stuck
(a Status write is accepted but never changes anything, as in a repository without issue statuses). Repo answers the first 100
labels and open milestones; Labels and Milestones the pages after them. Comments answers an issue's comments in pages of
COMMENT_PAGE: a comment in the state file is its body, or an object with its author and body; its date is its index in seconds. An
issue's or a comment's author is me, unless the state file sets it (null: a deleted account).
"""

from __future__ import annotations

import json
import os
import re
import sys
from pathlib import Path

WDIR = Path(os.environ["WDIR"])
STATE = WDIR / "state.json"
COMMENT_PAGE = 2  # the page size of Comments and ClosingPrs here, so more than one page is read
LIST_PAGE = 100  # the page size of Items, OpenIssues, Labels, Milestones and Repo's labels and milestones: GitHub's largest


def out(payload: dict, code: int = 0) -> None:
    print(json.dumps(payload))
    sys.exit(code)


def not_found(what: str, data: dict) -> None:
    out({"data": data, "errors": [{"type": "NOT_FOUND", "message": f"Could not resolve to {what}."}]}, 1)


def switch(name: str) -> str:
    """The switch file's content, its name when it is empty, or "" when it doesn't exist."""
    path = WDIR / name
    return (path.read_text(encoding="utf-8").strip() or name) if path.exists() else ""


def by_id(mapping: dict[str, str], wanted: str) -> str:
    return next(name for name, value in mapping.items() if value == wanted)


def main() -> None:
    args = sys.argv[1:]
    state = json.loads(STATE.read_text(encoding="utf-8"))
    if args[:2] == ["repo", "view"]:
        print(state["repo"])
        return
    if args[:2] in (["pr", "view"], ["pr", "checks"]):
        with (WDIR / "calls").open("a", encoding="utf-8") as calls:
            calls.write(f"Pr{args[1].capitalize()} {args[2]}\n")
        pr = next(pr for issue in state["issues"].values() for pr in issue.get("prs", []) if str(pr["number"]) == args[2])
        if args[1] == "view":
            if switch("fail") == "PrView":
                print("error connecting to api.github.com", file=sys.stderr)
                sys.exit(1)
            print(json.dumps({"number": pr["number"], "state": pr.get("state", "OPEN"), "isDraft": pr.get("draft", False), "baseRefName": "develop",
                              "mergeable": pr.get("mergeable", "MERGEABLE"), "mergeStateStatus": pr.get("merge_state", "BLOCKED")}))
            return
        buckets = pr["checks"]
        if not buckets or switch("fail") == "PrChecks":
            print("no checks reported on the 'x' branch" if not buckets else "error connecting to api.github.com", file=sys.stderr)
            sys.exit(1)
        print(json.dumps([{"name": f"check {n}" if n else "CodeQL", "bucket": bucket} for n, bucket in enumerate(buckets) if bucket]))
        sys.exit(8 if "pending" in buckets else 1 if "fail" in buckets else 0)
    if args[:2] == ["api", "--paginate"]:
        ref = re.fullmatch(rf"repos/{re.escape(state['repo'])}/code-scanning/alerts\?ref=refs/pull/(\d+)/merge&state=open&per_page=100", args[2])
        if ref:
            with (WDIR / "calls").open("a", encoding="utf-8") as calls:
                calls.write(f"PrAlerts {ref[1]}\n")
            if switch("fail") == "PrAlerts":
                print("gh: Resource not accessible (HTTP 403)", file=sys.stderr)
                sys.exit(1)
            pr = next(pr for issue in state["issues"].values() for pr in issue.get("prs", []) if str(pr["number"]) == ref[1])
            for number, rule in enumerate(pr.get("alerts", []), 1):
                print(json.dumps({"number": number, "rule": {"id": rule, "severity": "warning"}, "tool": {"name": "CodeQL"}}))
            return
    if args[:3] == ["api", "--method", "PATCH"] and args[4:] == ["--input", "-"]:
        number = args[3].removeprefix(f"repos/{state['repo']}/issues/")
        body = json.loads(sys.stdin.read())
        with (WDIR / "calls").open("a", encoding="utf-8") as calls:
            calls.write(f"SetStatus {number} {json.dumps(body)}\n")
        if switch("fail") == "SetStatus" or number not in state["issues"] or list(body) != ["status"] or body["status"] not in state["statuses"]:
            print("gh: Validation Failed (HTTP 422)", file=sys.stderr)
            sys.exit(1)
        if not switch("stuck"):
            state["issues"][number]["status"] = body["status"]
            STATE.write_text(json.dumps(state, ensure_ascii=False), encoding="utf-8")
        print(json.dumps({"number": int(number)}))
        return
    if args[:2] != ["api", "graphql"]:
        print(f"unexpected gh {' '.join(args)}", file=sys.stderr)
        sys.exit(9)
    request = json.loads(sys.stdin.read())
    op = re.match(r"\s*(?:query|mutation)\s+(\w+)", request["query"])[1]
    variables = request.get("variables") or {}
    with (WDIR / "calls").open("a", encoding="utf-8") as calls:
        calls.write(f"{op} {json.dumps(variables, ensure_ascii=False, sort_keys=True)}\n")
    if switch("fail") == op:
        print(f"gh: {op} failed on purpose", file=sys.stderr)
        sys.exit(1)
    if switch("notfound") == op:
        print("gh: Could not resolve to a node with the global id of 'gone'", file=sys.stderr)
        out({"data": None, "errors": [{"type": "NOT_FOUND", "message": "Could not resolve to a node with the global id of 'gone'"}]}, 1)
    if switch("error") == op:
        print("gh: Your token has not been granted the required scopes", file=sys.stderr)
        out({"data": {"repository": {"issue": {"number": variables.get("number"), "projectItems": None}}},
             "errors": [{"type": "INSUFFICIENT_SCOPES", "message": "Your token has not been granted the required scopes"}]}, 1)
    issues = state["issues"]
    project = state["project"]

    def workflow(number: str) -> None:
        if switch("workflow"):
            reads = switch("workflow")
            state["pending_workflow"] = {"number": number, "reads": int(reads) if reads.isdigit() else 1}

    def save() -> None:
        STATE.write_text(json.dumps(state, ensure_ascii=False), encoding="utf-8")

    def issue_by_id(issue_id: str) -> dict:
        return issues[issue_id.removeprefix("I")]

    def ref(number: int) -> dict:
        other = issues.get(str(number), {})
        return {"number": number, "title": other.get("title", f"Issue {number}"), "state": other.get("state", "OPEN")}

    def issue_fields(issue: dict) -> dict:
        return {"nodes": [{"value" if name in state["dates"] else "name": value, "field": {"name": name}}
                          for name, value in issue.get("fields", {}).items()]}

    def item_values(issue: dict) -> list:
        """The board's Status and Seq (an empty node first, as a field value of another type gives)."""
        board = issue.get("board", issue.get("status"))
        values = [{}, {"name": board, "field": {"name": "Status"}} if board else {}]
        if issue.get("seq") is not None:
            values.append({"number": issue["seq"], "field": {"name": "Seq"}})
        return values

    def project_items(issue: dict) -> dict:
        """The issue's items: every issue is also in another project of the same owner, whose item project.py must not take for its own."""
        items = [{"id": "PVTI_other", "project": {"number": project["number"] + 7, "owner": {"login": project["owner"]}},
                  "fieldValues": {"nodes": [{"name": "Done", "field": {"name": "Status"}}, {"number": 999, "field": {"name": "Seq"}}]}}]
        if issue.get("item"):
            items.append({"id": issue["item"], "project": {"number": project["number"], "owner": {"login": project["owner"]}},
                          "fieldValues": {"nodes": item_values(issue)}})
        return {"nodes": items}

    def status_of(issue: dict) -> dict | None:
        return {"name": issue["status"]} if issue.get("status") else None

    def listed(number: str, issue: dict) -> dict:
        """The issue as the Items and OpenIssues queries ask for it."""
        return {"number": int(number), "title": issue["title"], "state": issue.get("state", "OPEN"), "status": status_of(issue),
                "projectItems": project_items(issue), "blockedBy": {"nodes": [ref(n) for n in issue.get("blockedBy", [])]},
                "repository": {"nameWithOwner": issue.get("repo", state["repo"])},
                "labels": {"nodes": [{"name": label} for label in issue.get("labels", [])]},
                "issueType": {"name": issue["type"]} if issue.get("type") else None,
                "milestone": {"title": issue["milestone"]} if issue.get("milestone") else None,
                "parent": {"number": issue["parent"]} if issue.get("parent") else None, "issueFieldValues": issue_fields(issue)}

    def page(nodes: list, size: int) -> tuple[list, dict]:
        """The page after the request's cursor (an offset here) and its pageInfo."""
        start = int(variables.get("after") or 0)
        more = start + size < len(nodes)
        return nodes[start:start + size], {"hasNextPage": more, "endCursor": str(start + size) if more else None}

    def labels_page() -> dict:
        chunk, info = page(list(state["labels"].items()), LIST_PAGE)
        return {"pageInfo": info, "nodes": [{"id": i, "name": n} for n, i in chunk]}

    def milestones_page() -> dict:
        chunk, info = page(list(state["milestones"].items()), LIST_PAGE)
        return {"pageInfo": info, "nodes": [{"id": i, "title": n} for n, i in chunk]}

    def author(post: dict) -> dict | None:
        """The author of an issue or a comment: me, unless the state file names another or null (a deleted account)."""
        login = post.get("author", "me")
        return {"login": login} if login else None

    def comments_page(issue: dict) -> dict:
        comments = [c if isinstance(c, dict) else {"body": c} for c in issue.get("comments", [])]
        chunk, info = page([{"author": author(c), "createdAt": f"2027-01-01T00:00:{n:02}Z",
                             "body": c["body"]} for n, c in enumerate(comments)], COMMENT_PAGE)
        return {"pageInfo": info, "nodes": chunk}

    repo_ops = ("Statuses", "Issue", "IssueId", "Comments", "ClosingPrs", "Repo", "OpenIssues", "Labels", "Milestones")
    # The PRs of an issue are asked for in its own repository, which another one's issue in the project names in `repo`.
    asked = issues.get(str(variables.get("number")), {}) if op == "ClosingPrs" else {}
    if op in repo_ops and f"{variables['owner']}/{variables['name']}" != asked.get("repo", state["repo"]):
        not_found("a Repository", {"repository": None})
    if op in ("Project", "Items") and (variables["login"] != project["owner"] or variables["number"] != project["number"]):
        not_found("a ProjectV2", {"repositoryOwner": {"projectV2": None}})

    if op == "Statuses":
        out({"data": {"repository": {"planningStatuses": {"nodes": [{"id": i, "name": n} for n, i in state["statuses"].items()]}}}})
    if op in ("Issue", "IssueId", "Comments", "ClosingPrs"):
        number = str(variables["number"])
        if number not in issues:
            not_found("an Issue", {"repository": {"issue": None}})
        issue = issues[number]
        if op == "IssueId":
            out({"data": {"repository": {"issue": {"id": f"I{number}", "number": int(number)}}}})
        if op == "Comments":
            out({"data": {"repository": {"issue": {"comments": comments_page(issue)}}}})
        if op == "ClosingPrs":
            chunk, info = page(issue.get("prs", []), COMMENT_PAGE)
            out({"data": {"repository": {"issue": {"closedByPullRequestsReferences": {"pageInfo": info, "nodes": [
                {"number": pr["number"], "state": pr.get("state", "OPEN"), "isDraft": pr.get("draft", False),
                 "repository": {"nameWithOwner": issue.get("repo", state["repo"])}} for pr in chunk]}}}}})
        pending = state.get("pending_workflow")
        if pending and pending["number"] == number:
            pending["reads"] -= 1
            if pending["reads"] == 0:
                issue["status"] = "Draft"
                state.pop("pending_workflow")
            save()
        node = {
            "id": f"I{number}", "number": int(number), "title": issue["title"], "url": f"https://github.com/{state['repo']}/issues/{number}",
            "state": issue.get("state", "OPEN"), "status": status_of(issue), "author": author(issue), "createdAt": "2026-12-31T00:00:00Z",
            "body": issue.get("body", ""), "issueType": {"name": issue["type"]} if issue.get("type") else None,
            "labels": {"nodes": [{"name": label} for label in issue.get("labels", [])]},
            "milestone": {"title": issue["milestone"]} if issue.get("milestone") else None,
            "parent": ref(issue["parent"]) if issue.get("parent") else None,
            "blockedBy": {"nodes": [ref(n) for n in issue.get("blockedBy", [])]},
            "issueFieldValues": issue_fields(issue),
            "projectItems": project_items(issue),
        }
        out({"data": {"repository": {"issue": node}}})
    if op == "Repo":
        out({"data": {"repository": {
            "id": state["repo_id"],
            "issueTypes": {"nodes": [{"id": i, "name": n} for n, i in state["types"].items()]},
            "issueFields": {"nodes": [{"__typename": "IssueFieldSingleSelect", "id": f["id"], "name": n,
                                       "options": [{"id": i, "name": o} for o, i in f["options"].items()]} for n, f in state["fields"].items()]
                                     + [{"__typename": "IssueFieldDate", "id": i, "name": n} for n, i in state["dates"].items()]
                                     + [{"__typename": "IssueFieldText"}]},
            "labels": labels_page(),
            "milestones": milestones_page(),
        }}})
    if op == "Labels":
        out({"data": {"repository": {"labels": labels_page()}}})
    if op == "Milestones":
        out({"data": {"repository": {"milestones": milestones_page()}}})
    if op == "Project":
        out({"data": {"repositoryOwner": {"projectV2": {"id": project["id"], "fields": {"nodes": [
            {"id": "F_title", "name": "Title", "dataType": "TITLE"},
            {"id": "F_prio", "name": "Priority", "dataType": "SINGLE_SELECT"},
            {"id": "F_status", "name": "Status", "dataType": "SINGLE_SELECT"},
            {"id": project["seq"], "name": "Seq", "dataType": "NUMBER"},
        ]}}}}})
    if op == "Items":
        # Every item of the project, whatever its state, Status, labels or repository: project.py must filter itself. The first
        # page also has an item the token can't see (content null, with the state's `unseen` as its Status) and a pull request (content {},
        # as `... on Issue` gives, with the state's `pull_request` as its Status, else Draft).
        items = [(n, i) for n, i in issues.items() if i.get("item")]
        chunk, info = page(items, LIST_PAGE)
        nodes = [] if variables.get("after") else [
            {"content": None, "fieldValues": {"nodes": item_values({"status": state.get("unseen")})}},
            {"content": {}, "fieldValues": {"nodes": item_values({"status": state.get("pull_request", "Draft")})}}]
        for number, issue in chunk:
            values = item_values(issue)
            nodes.append({"content": listed(number, issue), "fieldValues": {"nodes": values}})
        out({"data": {"repositoryOwner": {"projectV2": {"items": {"pageInfo": info, "nodes": nodes}}}}})
    if op == "OpenIssues":
        # Every issue of the repository, closed ones too (whatever `states:` says): project.py must check the state itself.
        chunk, info = page([(n, i) for n, i in issues.items() if i.get("repo", state["repo"]) == state["repo"]], LIST_PAGE)
        out({"data": {"repository": {"issues": {"pageInfo": info, "nodes": [listed(n, i) for n, i in chunk]}}}})

    if op == "AddItem":
        number = variables["contentId"].removeprefix("I")
        if switch("lateadd"):
            if switch("lateadd") != "ghost":
                issues[number]["item"] = f"PVTI{number}"
                save()
            print("gh: Content already exists in this project", file=sys.stderr)
            out({"data": {"addProjectV2ItemById": None},
                 "errors": [{"type": "UNPROCESSABLE", "message": "Content already exists in this project"}]}, 1)
        issues[number]["item"] = f"PVTI{number}"
        workflow(number)
        save()
        out({"data": {"addProjectV2ItemById": {"item": {"id": f"PVTI{number}"}}}})
    if op == "SetProjectField":
        issue = next(i for i in issues.values() if i.get("item") == variables["itemId"])
        if variables["fieldId"] != project["seq"]:
            print(f"fake gh: project.py writes only Seq in the project, not {variables['fieldId']}", file=sys.stderr)
            sys.exit(9)
        issue["seq"] = variables["value"]["number"]
        save()
        out({"data": {"updateProjectV2ItemFieldValue": {"projectV2Item": {"id": variables["itemId"]}}}})
    if op == "SetIssueField":
        name = next(n for n, f in state["fields"].items() if f["id"] == variables["fieldId"])
        issue_by_id(variables["issueId"]).setdefault("fields", {})[name] = by_id(state["fields"][name]["options"], variables["optionId"])
        save()
        out({"data": {"setIssueFieldValue": {"clientMutationId": None}}})
    if op == "SetIssueDate":
        name = next(n for n, i in state["dates"].items() if i == variables["fieldId"])
        issue_by_id(variables["issueId"]).setdefault("fields", {})[name] = variables["date"]
        save()
        out({"data": {"setIssueFieldValue": {"clientMutationId": None}}})
    if op == "SetType":
        issue_by_id(variables["issueId"])["type"] = by_id(state["types"], variables["issueTypeId"])
        save()
        out({"data": {"updateIssue": {"issue": {"number": 1}}}})
    if op == "SetMilestone":
        issue_by_id(variables["issueId"])["milestone"] = by_id(state["milestones"], variables["milestoneId"])
        save()
        out({"data": {"updateIssue": {"issue": {"number": 1}}}})
    if op in ("AddLabels", "RemoveLabels"):
        issue = issue_by_id(variables["issueId"])
        names = [by_id(state["labels"], label_id) for label_id in variables["labelIds"]]
        labels = issue.setdefault("labels", [])
        issue["labels"] = labels + [n for n in names if n not in labels] if op == "AddLabels" else [n for n in labels if n not in names]
        save()
        out({"data": {}})
    if op == "SetParent":
        issue = issue_by_id(variables["issueId"])
        if issue.get("parent") and not variables["replaceParent"]:
            out({"data": None, "errors": [{"message": "Sub issue may only have one parent"}]}, 1)
        issue["parent"] = int(variables["parentId"].removeprefix("I"))
        save()
        out({"data": {"addSubIssue": {"issue": {"number": issue["parent"]}}}})
    if op == "CreateIssue":
        number = str(max(int(n) for n in issues) + 1)
        # An issue created without a status is Backlog, as GitHub makes it.
        issues[number] = {"title": variables["title"], "body": variables["body"],
                          "status": by_id(state["statuses"], variables["statusId"]) if "statusId" in variables else "Backlog"}
        if switch("autoadd"):
            issues[number]["item"] = f"PVTI{number}"
            workflow(number)
        save()
        out({"data": {"createIssue": {"issue": {"number": int(number), "url": f"https://github.com/{state['repo']}/issues/{number}"}}}})
    if op == "AddComment":
        issue = issue_by_id(variables["subjectId"])
        issue.setdefault("comments", []).append(variables["body"])
        save()
        out({"data": {"addComment": {"commentEdge": {"node": {"url": f"https://github.com/{state['repo']}/issues/1#c{len(issue['comments'])}"}}}}})
    print(f"fake gh: no answer for {op}", file=sys.stderr)
    sys.exit(9)


if __name__ == "__main__":
    main()
