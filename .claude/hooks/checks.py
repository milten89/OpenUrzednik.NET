# /// script
# requires-python = ">=3.12"
# ///
"""Claude Code hooks that run the repository's checks when they matter, so they don't depend on the agent remembering (#407).

  stop        Stop: when the build inputs (src/, tests/, samples/, root build files) differ from HEAD, run
              `check.py --fast --skip-if-passed`; on failure, block the stop with the summary so the agent fixes it.
              A second stop on the same failing tree (stop_hook_active) doesn't block again: it reports and lets the turn end.
  pre-bash    PreToolUse on Bash: deny `dotnet format` without --verify-no-changes (CLAUDE.md), and run the default tier of
              check.py (--skip-if-passed) before `gh pr create`, denying the PR on failure.
  post-edit   PostToolUse on Edit/Write: agent configuration (CLAUDE.md, AGENTS.md, .claude/) runs agent_config_check.py;
              CI and project lists (workflows, version.json, csproj, solution files, shards.json, docs/GITHUB-SETUP.md) run
              ProjectListsTest and RequiredChecksTest. A failure is reported to the agent; the edit stays.

Wired in .claude/settings.json. The checks run in the repository the event is about: the command's working directory (stop;
pre-bash, after any `cd <path>` before `gh pr create`) or the edited file's (post-edit), so a worktree is checked in its own tree. CLAUDE_PROJECT_DIR is the fallback
only when that isn't inside a git work tree; a work tree without check.py (an older ref) gets no check and a message saying so.
The hook blocks only through its JSON output with exit code 0 (`decision: block`, or a PreToolUse `deny`); every other exit
is non-blocking, and settings.json turns a failing launcher (uv, a missing script) into exit 1, so the hook never blocks the
agent on its own failure. The edge cases are in tests/Scripts/edge-tests.sh (section P).
"""

from __future__ import annotations

import json
import os
import re
import shlex
import shutil
import subprocess
import sys
from pathlib import Path

FALLBACK_ROOT = Path(os.environ.get("CLAUDE_PROJECT_DIR") or Path(__file__).resolve().parents[2])

# Build inputs: a change here makes the fast tier worth running at the end of a turn.
BUILD_INPUTS = ["src", "tests", "samples", "benchmarks", "Directory.Build.props", "Directory.Build.targets", "Directory.Packages.props",
                "global.json", "nuget.config", ".editorconfig", "OpenUrzednik.slnx", "OpenUrzednik.Packages.slnf", "version.json",
                ":(exclude)tests/Scripts", ":(exclude)tests/Mutation", ":(exclude)benchmarks/*.md", ":(exclude)benchmarks/*.py"]  # the script tests, the mutation runner and the benchmarks' docs and scripts aren't built
CONFIG_FILES = re.compile(r"^(CLAUDE\.md|AGENTS\.md|\.claude/(?!worktrees/).+|\.github/agent-config-allowlist\.toml)$")
LIST_FILES = re.compile(r"^(\.github/workflows/[^/]+\.ya?ml|version\.json|.+\.csproj|OpenUrzednik\.slnx|OpenUrzednik\.Packages\.slnf"
                        r"|tests/Mutation/shards\.json|docs/GITHUB-SETUP\.md)$")
# A command at the start of a shell command segment (line start, or after ; & | ( or a backtick), so text that only mentions
# it (an argument, a heredoc line, a quoted string) doesn't count.
SEGMENT = r"(?:^|[;&|(`])\s*"
DOTNET_FORMAT = re.compile(SEGMENT + r"dotnet\s+format\b", re.MULTILINE)
GH_PR_CREATE = re.compile(SEGMENT + r"gh\s+pr\s+create\b", re.MULTILINE)
TAIL = 40
# A compiler or analyzer diagnostic line of MSBuild: "<path>(<line>,<col>): error|warning <ID>: <text> [<project>]".
DIAGNOSTIC = re.compile(r"^\s*(?P<path>.+?)\((?P<pos>\d+,\d+)\): (?P<kind>error|warning) (?P<id>[A-Z]+\d*): (?P<text>.*?)(?: \[[^\]]*\])?$")
REPO_PATH = re.compile(r"^.*?[\\/](?=(?:src|tests|samples|benchmarks)[\\/])")
MAX_DIAGNOSTICS = 15
DIAGNOSTIC_TEXT = 140


def repo_root(start: str | None) -> Path:
    """The git work tree that contains `start` (a directory or file); CLAUDE_PROJECT_DIR only when there's no `start` or it
    isn't inside a work tree. A work tree without check.py (a ref older than #403) stays the root: see has_checks (#428)."""
    if start:
        folder = Path(start)
        folder = folder if folder.is_dir() else folder.parent
        if folder.is_dir():
            top = git(folder, "rev-parse", "--show-toplevel")
            if top.returncode == 0 and top.stdout.strip():
                return Path(top.stdout.strip())
    return FALLBACK_ROOT


def has_checks(root: Path) -> bool:
    return (root / ".github" / "scripts" / "check.py").is_file()


def no_checks(root: Path, what: str) -> int:
    """Checking another tree would say nothing about this one, so nothing runs; the agent is told why."""
    print(json.dumps({"systemMessage": f"{root} has no .github/scripts/check.py (another repository, or a ref older than the script), so {what} "
                                       "didn't run; check this tree by hand."}))
    return 0


def git(root: Path, *args: str) -> subprocess.CompletedProcess[str]:
    """Runs git in `root`. Without git on PATH (OSError) it returns a failed result instead of raising: the callers then fall
    back or check nothing, and the hook never prints a traceback (#432)."""
    try:
        return subprocess.run(["git", *args], capture_output=True, text=True, cwd=root)
    except OSError as error:
        return subprocess.CompletedProcess(["git", *args], 127, "", str(error))


CD = re.compile(r"^\s*(?:cd|pushd)(?:\s+(?P<path>.+?))?\s*$")


def command_dir(command: str, end: int, cwd: str | None) -> str | None:
    """The directory a command is in at offset `end`: the event's cwd, moved by each `cd <path>` (or `pushd`) segment before
    it (#432). A `cd` inside a subshell that ends before `end` doesn't count; one inside the subshell `end` is in does. Gives
    up, returning the cwd, on a pipeline or command substitution before `end`, a path that isn't a directory, and a `cd` this
    can't parse (`cd -`, `cd $VAR`, `cd ~user` without that user)."""
    before = command[:end]
    if "`" in before or "$(" in before or re.search(r"(?<!\|)\|(?!\|)", before):
        return cwd  # a cd in a pipeline or command substitution runs in a subshell of its own
    while (inner := re.sub(r"\([^()]*\)", "", before)) != before:
        before = inner  # a closed subshell's cd doesn't reach this command
    before = before[before.rfind("(") + 1:]  # inside an open subshell, only its own commands count
    folder = Path(cwd) if cwd else None
    for segment in re.split(r"[;&|\n]+", before):
        match = CD.match(segment)
        if not match:
            continue
        try:
            words = shlex.split(match.group("path") or "~")
        except ValueError:
            return cwd
        words = [word for word in words if word not in ("-P", "-L")]
        if words and re.match(r"^\d*>", words[-1]):
            words = words[:-1]  # cd dir >/dev/null
        elif len(words) > 1 and re.match(r"^\d*>$", words[-2]):
            words = words[:-2]  # pushd dir > /dev/null
        if len(words) != 1 or words[0] == "-" or "$" in words[0]:
            return cwd
        target = words[0]
        msys = re.match(r"^/([a-zA-Z])(/|$)(.*)", target)
        if os.name == "nt" and msys:  # a Git Bash path such as /c/.projects
            target = f"{msys.group(1)}:/{msys.group(3)}"
        try:
            path = Path(target).expanduser()
        except RuntimeError:  # ~user with no such user
            return cwd
        if not path.is_absolute():
            if folder is None:
                return cwd
            path = folder / path
        if not path.is_dir():
            return cwd
        folder = path
    return str(folder) if folder else cwd


def run(root: Path, command: list[str]) -> subprocess.CompletedProcess[str]:
    return subprocess.run(command, capture_output=True, text=True, encoding="utf-8", errors="replace", cwd=root)


def check_py(root: Path, *args: str) -> list[str]:
    return [sys.executable, "-I", str(root / ".github" / "scripts" / "check.py"), *args]


def tail(text: str) -> str:
    """The failure in short: each build diagnostic once (repository path, text cut), then check.py's summary table. MSBuild
    prints every diagnostic twice, with a long text and the project path; output with neither keeps its last TAIL lines."""
    lines = text.strip().splitlines()
    diagnostics: list[str] = []
    for line in lines:
        match = DIAGNOSTIC.match(line)
        if not match:
            continue
        message = match["text"]
        if len(message) > DIAGNOSTIC_TEXT:
            message = message[:DIAGNOSTIC_TEXT] + "…"
        short = f"{REPO_PATH.sub('', match['path'])}({match['pos']}): {match['kind']} {match['id']}: {message}"
        if short not in diagnostics:
            diagnostics.append(short)
    summary = next((i for i in range(len(lines) - 1, -1, -1) if lines[i].startswith("=== Summary")), None)
    if not diagnostics and summary is None:
        return "\n".join(lines[-TAIL:])
    shown = diagnostics[:MAX_DIAGNOSTICS]
    if len(diagnostics) > MAX_DIAGNOSTICS:
        shown.append(f"… and {len(diagnostics) - MAX_DIAGNOSTICS} more")
    return "\n".join(shown + ([""] + lines[summary:] if summary is not None else []))


def block(reason: str) -> int:
    print(json.dumps({"decision": "block", "reason": reason}))
    return 0


def deny(reason: str) -> int:
    print(json.dumps({"hookSpecificOutput": {"hookEventName": "PreToolUse", "permissionDecision": "deny",
                                             "permissionDecisionReason": reason}}))
    return 0


def stop(event: dict) -> int:
    root = repo_root(event.get("cwd"))
    changed = git(root, "status", "--porcelain", "--", *BUILD_INPUTS)
    if changed.returncode != 0 or not changed.stdout.strip():
        return 0  # no build input differs from HEAD (or no git): nothing to check
    if not has_checks(root):
        return no_checks(root, "the end-of-turn check (check.py --fast)")
    result = run(root, check_py(root, "--fast", "--skip-if-passed"))
    if result.returncode == 0:
        return 0
    tree = run(root, check_py(root, "--tree-hash")).stdout.strip()
    marker = git(root, "rev-parse", "--git-path", "openurzednik-check/stop-failed")
    marker_path = root / marker.stdout.strip() if marker.returncode == 0 else None
    previous = marker_path.read_text(encoding="utf-8").strip() if marker_path and marker_path.is_file() else ""
    # The same tree failed at the last stop, or the tree can't be told apart: report it and let the turn end instead of
    # blocking in a loop.
    if event.get("stop_hook_active") and (not tree or tree == previous):
        print(json.dumps({"systemMessage": "check.py --fast still fails for this tree; the turn ends unfixed:\n" + tail(result.stdout)}))
        return 0
    if marker_path and tree:
        marker_path.parent.mkdir(parents=True, exist_ok=True)
        marker_path.write_text(tree + "\n", encoding="utf-8")
    return block("`check.py --fast` fails on the changed files (CLAUDE.md, Done checklist). Fix it before you finish:\n" + tail(result.stdout))


def pre_bash(event: dict) -> int:
    command = str((event.get("tool_input") or {}).get("command") or "")
    if DOTNET_FORMAT.search(command) and "--verify-no-changes" not in command:
        return deny("Run `dotnet format` only with `--verify-no-changes`, on a tree that builds (CLAUDE.md, Commands): "
                    "its fix mode has broken code before. Fix what it reports by hand.")
    if pr := GH_PR_CREATE.search(command):
        root = repo_root(command_dir(command, pr.end(), event.get("cwd")))  # the end: the separator before it counts too
        if not has_checks(root):
            return no_checks(root, "the pre-PR check (check.py default tier)")
        result = run(root, check_py(root, "--skip-if-passed"))
        if result.returncode != 0:
            return deny("`check.py` (default tier) fails, so the PR isn't opened (CLAUDE.md, Done checklist):\n" + tail(result.stdout))
    return 0


def post_edit(event: dict) -> int:
    path = str((event.get("tool_input") or {}).get("file_path") or "")
    if not path:
        return 0
    root = repo_root(path)
    try:
        relative = Path(path).resolve().relative_to(root.resolve()).as_posix()
    except ValueError:
        return 0  # a file outside the repository
    if (CONFIG_FILES.match(relative) or LIST_FILES.match(relative)) and not has_checks(root):
        return no_checks(root, f"the checks after editing {relative}")
    if CONFIG_FILES.match(relative):
        launcher = ["uv", "run", "--quiet"] if shutil.which("uv") else [sys.executable, "-I"]
        script = root / ".github" / "scripts" / "agent_config_check.py"
        result = run(root, [*launcher, str(script), "--root", str(root), "--profile", "project", "--strict"])
        if result.returncode != 0:
            return block(f"agent_config_check.py fails after editing {relative}:\n" + tail(result.stdout + result.stderr))
    elif LIST_FILES.match(relative) and shutil.which("dotnet"):
        result = run(root, ["dotnet", "test", "tests/OpenUrzednik.Architecture.Tests", "-f", "net10.0",
                            "--filter-class", "*ProjectListsTest", "--filter-class", "*RequiredChecksTest"])
        if result.returncode != 0:
            return block(f"ProjectListsTest or RequiredChecksTest fails after editing {relative}:\n" + tail(result.stdout))
    return 0


def main(argv: list[str]) -> int:
    handlers = {"stop": stop, "pre-bash": pre_bash, "post-edit": post_edit}
    if len(argv) != 1 or argv[0] not in handlers:
        print(f"usage: checks.py {{{'|'.join(handlers)}}} < hook-input.json", file=sys.stderr)
        return 1  # a wiring mistake never blocks the agent
    try:
        event = json.loads(sys.stdin.read() or "{}")
    except json.JSONDecodeError:
        return 0
    return handlers[argv[0]](event if isinstance(event, dict) else {})


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
