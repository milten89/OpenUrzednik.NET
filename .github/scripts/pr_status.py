# /// script
# requires-python = ">=3.12"
# ///
"""Print a pull request's state, its checks and its open code-scanning alerts (CodeQL's and zizmor's) in one report.

Usage (from anywhere in the repository; needs gh, signed in):
    uv run .github/scripts/pr_status.py <number>            # the report now
    uv run .github/scripts/pr_status.py <number> --wait     # a line per change until no check is pending, then the report
Options: --repo <owner/name> (default: the repository gh sees from here), --interval <seconds> between polls with --wait (30).

The report: title, state, mergeable state, review decision, labels, whether the body starts with `Closes #`; the checks by result
(failed and pending ones by name, with links); whether the CodeQL check finished; and, once it has, the open alerts of the PR's
merge ref (`refs/pull/<n>/merge`) with rule, severity, file:line, message and tool. For each failed check that is a GitHub
Actions job, the lines of its log that say why (errors, failed tests, a mutation shard's undetected mutants), so nobody has to
open or grep the log. The `Analyze (…)` jobs pass even when they find
something, so the alerts are the result to read.
A PR that conflicts with its base (mergeable CONFLICTING or merge state DIRTY) gets no checks (GitHub runs no `pull_request` workflow
then, and none here uses `pull_request_target`), so the script says so at once (also on each poll of --wait) and exits 4 instead of
waiting for them (#581).
Exit codes: 0 every check passed or was skipped and no alert is open, 1 a check failed or an alert is open, 2 a check is still
pending, 3 gh failed or a usage error, 4 the PR conflicts with its base.
"""

from __future__ import annotations

import argparse
import json
import re
import subprocess
import sys
import time
from dataclasses import dataclass, field
from typing import Any, NoReturn

CODEQL_CHECK = "CodeQL"
JOB_LINK = re.compile(r"/actions/runs/\d+/job/(\d+)")
ANSI = re.compile(r"\x1b\[[0-9;]*[A-Za-z]")
TIMESTAMP = re.compile(r"^\d{4}-\d\d-\d\dT[\d:.]+Z ")
# The log lines that say why a job failed: compiler and MSBuild errors, failed tests, Stryker's strict survivors, a step's
# non-zero exit and GitHub's ##[error] annotations.
REASON = re.compile(r"##\[error\]|\berror [A-Z]+\d+|: error\b|\bfailed\b|\[FAIL\]|Survived|NoCoverage|undetected mutants|"
                    r"Process completed with exit code|Exception:", re.IGNORECASE)
REASON_LINES = 25


class GhError(Exception):
    pass


def run_gh(*args: str, stdin: str | None = None) -> subprocess.CompletedProcess[str]:
    """Runs gh with the arguments (and `stdin` as its input, e.g. for `gh api graphql --input -`), whatever its exit code."""
    try:
        return subprocess.run(["gh", *args], input=stdin, capture_output=True, text=True, encoding="utf-8", errors="replace",
                              check=False)
    except OSError as error:
        raise GhError(f"gh: {error}") from error


def gh(*args: str, ok_codes: tuple[int, ...] = (0,)) -> str:
    completed = run_gh(*args)
    if completed.returncode not in ok_codes:
        raise GhError(f"gh {' '.join(args[:3])} failed ({completed.returncode}): {completed.stderr.strip()}")
    return completed.stdout


@dataclass
class Checks:
    by_bucket: dict[str, list[dict[str, Any]]] = field(default_factory=dict)

    @classmethod
    def parse(cls, items: list[dict[str, Any]]) -> Checks:
        checks = cls()
        for item in sorted(items, key=lambda c: str(c.get("name"))):
            checks.by_bucket.setdefault(str(item.get("bucket") or "pending"), []).append(item)
        return checks

    def count(self, bucket: str) -> int:
        return len(self.by_bucket.get(bucket, []))

    @property
    def pending(self) -> bool:
        return self.count("pending") > 0

    @property
    def failed(self) -> bool:
        return self.count("fail") + self.count("cancel") > 0

    @property
    def codeql_finished(self) -> bool:
        """The CodeQL check (code scanning's result, which appears after the `Analyze (…)` jobs) is there and done, and so is every
        `Analyze (…)` job."""
        names = [(bucket, str(c.get("name"))) for bucket, items in self.by_bucket.items() for c in items]
        codeql = [bucket for bucket, name in names if name == CODEQL_CHECK or name.startswith("Analyze (")]
        return any(name == CODEQL_CHECK for _, name in names) and "pending" not in codeql

    @property
    def settled(self) -> bool:
        """Nothing is pending and the CodeQL check is in: right after a push, no check may be registered yet."""
        return not self.pending and self.codeql_finished

    @property
    def green(self) -> bool:
        """Every check is in and passed or was skipped, and at least one passed."""
        return self.settled and self.count("pass") > 0 and set(self.by_bucket) <= {"pass", "skipping"}

    def line(self) -> str:
        parts = [f"{self.count(b)} {label}" for b, label in (("pass", "passed"), ("fail", "failed"), ("cancel", "cancelled"),
                                                            ("pending", "pending"), ("skipping", "skipped")) if self.count(b)]
        return ", ".join(parts) or "no checks"

    def progress(self) -> str:
        return f"{self.line()}{'' if self.codeql_finished else ' · CodeQL not finished'}"


@dataclass
class Alert:
    number: int
    rule: str
    severity: str
    location: str
    message: str
    tool: str

    @classmethod
    def parse(cls, item: dict[str, Any]) -> Alert:
        rule = item.get("rule") or {}
        instance = item.get("most_recent_instance") or {}
        where = instance.get("location") or {}
        category = instance.get("category") or ""
        tool = (item.get("tool") or {}).get("name") or "?"
        return cls(
            number=int(item.get("number") or 0),
            rule=str(rule.get("id") or "?"),
            severity=str(rule.get("security_severity_level") or rule.get("severity") or "?"),
            location=f"{where.get('path', '?')}:{where.get('start_line', '?')}",
            message=" ".join(str((instance.get("message") or {}).get("text") or "").split()),
            tool=f"{tool} ({category})" if category else tool,
        )


def repository(given: str | None) -> str:
    return given or gh("repo", "view", "--json", "nameWithOwner", "--jq", ".nameWithOwner").strip()


def read_checks(number: str, repo: str) -> Checks:
    # gh pr checks exits 8 while a check is pending and 1 when one failed, with the JSON printed either way.
    out = gh("pr", "checks", number, "--repo", repo, "--json", "name,bucket,state,workflow,link", ok_codes=(0, 1, 8))
    return Checks.parse(json.loads(out or "[]"))


def read_alerts(number: str, repo: str) -> list[Alert]:
    out = gh("api", "--paginate", f"repos/{repo}/code-scanning/alerts?ref=refs/pull/{number}/merge&state=open&per_page=100",
             "--jq", ".[] | @json")
    return [Alert.parse(json.loads(line)) for line in out.splitlines() if line.strip()]


def failure_lines(log: str) -> list[str]:
    """The lines of a job's log that say why it failed, without timestamps and colours, each once, at most REASON_LINES."""
    seen: dict[str, None] = {}
    for raw in log.splitlines():
        line = TIMESTAMP.sub("", ANSI.sub("", raw)).strip()
        if line and REASON.search(line) and " WRN] " not in line and not line.startswith(("ssh-strict", "shell:", "| Shard")):
            seen.setdefault(line, None)
    lines = list(seen)
    return lines if len(lines) <= REASON_LINES else [*lines[:REASON_LINES], f"... {len(lines) - REASON_LINES} more lines"]


def job_failure(link: str, repo: str) -> list[str]:
    match = JOB_LINK.search(link or "")
    if not match:
        return []
    try:
        log = gh("api", f"repos/{repo}/actions/jobs/{match[1]}/logs", "--allow-escape-sequences")
    except GhError as error:
        return [f"(log not readable: {error})"]
    return failure_lines(log) or ["(no error line found in the log: open the link)"]


def read_pr(number: str, repo: str) -> dict[str, Any]:
    return json.loads(gh("pr", "view", number, "--repo", repo, "--json",
                         "number,title,state,isDraft,mergeable,mergeStateStatus,reviewDecision,labels,body,url,baseRefName"))


def conflicts(pr: dict[str, Any]) -> bool:
    """GitHub runs no workflow on `pull_request` activity while the PR has a merge conflict (GitHub's "Events that trigger
    workflows", `pull_request`)."""
    return pr.get("mergeable") == "CONFLICTING" or pr.get("mergeStateStatus") == "DIRTY"


def print_pr(pr: dict[str, Any]) -> None:
    labels = ", ".join(label["name"] for label in pr.get("labels") or []) or "none"
    closes = (pr.get("body") or "").lstrip().startswith("Closes #")
    print(f"PR #{pr['number']} {pr['title']}")
    print(f"  {pr['url']}")
    print(f"  state {pr['state']}{' (draft)' if pr.get('isDraft') else ''} · mergeable {pr.get('mergeable')} ({pr.get('mergeStateStatus')})"
          f" · review {pr.get('reviewDecision') or 'none'} · labels {labels} · body starts with 'Closes #': {'yes' if closes else 'NO'}")


def conflict_report(pr: dict[str, Any]) -> int:
    print_pr(pr)
    print(f"CONFLICT: the PR conflicts with {pr.get('baseRefName') or 'its base'}, so GitHub runs no checks until it doesn't: merge "
          f"the base into the branch, solve the conflicts and push")
    return 4


def report(number: str, repo: str, checks: Checks) -> int:
    print_pr(read_pr(number, repo))
    print(f"Checks: {checks.line()}")
    for bucket, label in (("fail", "FAIL"), ("cancel", "CANCELLED"), ("pending", "PENDING")):
        for check in checks.by_bucket.get(bucket, []):
            print(f"  {label:<9} {check.get('name')}  {check.get('link') or ''}".rstrip())
            if bucket == "fail":
                for line in job_failure(str(check.get("link") or ""), repo):
                    print(f"      | {line}")
    alerts: list[Alert] = []
    if checks.codeql_finished:
        alerts = read_alerts(number, repo)
        print(f"Code scanning: CodeQL finished · {len(alerts)} open alert(s) on refs/pull/{number}/merge")
        for alert in alerts:
            print(f"  #{alert.number} {alert.rule} ({alert.severity}) {alert.location} [{alert.tool}]")
            print(f"      {alert.message}")
    else:
        print("Code scanning: CodeQL hasn't finished, so the alerts aren't final: run again after it does (or use --wait)")
    if checks.failed or alerts:
        return 1
    return 2 if checks.pending or not checks.codeql_finished else 0


def wait(number: str, repo: str, interval: float) -> Checks | None:
    """Polls until no check is pending, printing a line whenever the counts change; None when the PR conflicts with its base
    (then no check would ever come)."""
    last = ""
    while True:
        if conflicts(read_pr(number, repo)):
            return None
        checks = read_checks(number, repo)
        line = checks.progress()
        if line != last:
            failed = [str(c.get("name")) for c in checks.by_bucket.get("fail", [])]
            print(f"{time.strftime('%H:%M')} {line}" + (f" · failed: {', '.join(failed)}" if failed else ""), flush=True)
            last = line
        if checks.settled:
            return checks
        time.sleep(interval)


class Parser(argparse.ArgumentParser):
    def error(self, message: str) -> NoReturn:
        """A usage error exits 3: argparse's 2 means "pending" here."""
        self.print_usage(sys.stderr)
        self.exit(3, f"{self.prog}: error: {message}\n")


def main(argv: list[str]) -> int:
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    parser = Parser(description="Print a pull request's checks and open code-scanning alerts.")
    parser.add_argument("number", help="the pull request's number")
    parser.add_argument("--repo", help="owner/name (default: the repository gh sees from here)")
    parser.add_argument("--wait", action="store_true", help="poll until no check is pending, then print the report")
    parser.add_argument("--interval", type=float, default=30.0, help="seconds between polls with --wait")
    args = parser.parse_args(argv)
    if not args.number.isdigit():
        parser.error("the pull request's number must be digits")
    try:
        repo = repository(args.repo)
        if not args.wait and conflicts(pr := read_pr(args.number, repo)):
            return conflict_report(pr)
        checks = wait(args.number, repo, args.interval) if args.wait else read_checks(args.number, repo)
        if checks is None:
            return conflict_report(read_pr(args.number, repo))
        return report(args.number, repo, checks)
    except GhError as error:
        print(error, file=sys.stderr)
        return 3


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
