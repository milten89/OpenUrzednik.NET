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
  subagent-stop, subagent-handback   The done-gate of the agents that change code: the implementer (#565) and the
              mutation-tester (#571). An auto-mode subagent delivers its report through the SubagentHandback tool *before*
              SubagentStop fires, so the gate is a PreToolUse hook on SubagentHandback (a deny sends the agent back to work, up to
              three times, per Claude Code's docs); SubagentStop (matcher `implementer|mutation-tester`) covers the other modes.
              Both run in the worktree the agent edited. SubagentStop's input documents `agent_transcript_path` (its Edit and Write calls name the
              worktree); PreToolUse documents only the common `agent_id`, so post-edit records
              agent_id -> worktree for the gated agents' edits, and the handback gate looks the agent up there. No edit found
              means no check, never the cwd (the main checkout). When build inputs differ from the merge base with origin/develop
              (commits included, unlike `stop`): `check.py --fast --skip-if-passed --quiet`, then, for a `.cs` change,
              `codeql_local.py` (while the agent's own CodeQL run holds the worktree's lock, it starts none and sends the agent
              back to wait, #614); the two gates on one tree don't repeat them (the pass records). A failure blocks (SubagentStop) or
              denies (handback) with the summary. It ends after at most MAX_GATE_BLOCKS blocks per agent across both gates, or at
              once when the same failing tree comes back, and then lets the agent report. Other agent types are never touched,
              and the main session's `stop` is unchanged.
  read-only-bash   PreToolUse on Bash, in the frontmatter of the read-only agents only (the reviewer and the designer, #571;
              `reviewer-bash` is its old name, still accepted): read-only git commands (no wildcards, and no option that writes a file or
              starts a program, #651; git still runs what the repository's own config names, such as a textconv in a plain `git diff`;
              the known forms that print a file outside the work tree or an untracked one are denied too, as a guard against mistakes: a
              deliberately built `git diff` can still print one;
              only where the folder git starts in, `-C <path>` or else the cwd, has its own `.git`, so git can't pick up
              the config of a bare repository laid out in the reviewed branch's files, and isn't written as a network path
              (`//server/share`; a share behind a drive letter or a link isn't recognised),
              `uv run .github/scripts/project.py show <n> --json` (the issue, #640; only that command and the relative path, and only
              when the cwd is the root of CLAUDE_PROJECT_DIR's checkout, so the script comes from the checkout this guard comes from,
              not from another worktree; when that checkout is itself on the reviewed branch, both are that branch's), its fallback
              `gh issue view <n>` (from any cwd), and a curl GET of a dotnet/ file at a commit or of a code.claude.com/docs or
              learn.microsoft.com page (no `.` or `..` segment) pass; any other command is denied, so the agent stays read-only with
              Bash. It fails closed when it runs: unreadable input is denied, its command turns a
              failing launcher into exit 2 (a block), and it has onFailure block. It doesn't run when Claude Code skips the agent's
              frontmatter hooks (an untrusted folder, a `-p` session): the agent's Bash is unrestricted there.

Wired in .claude/settings.json, and read-only-bash in the read-only agents' frontmatter. The checks run in the repository the event is about: the command's working directory (stop;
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
from collections import Counter
from pathlib import Path
from urllib.parse import unquote

FALLBACK_ROOT = Path(os.environ.get("CLAUDE_PROJECT_DIR") or Path(__file__).resolve().parents[2])
# Windows starts a program named without a path from the starting process's current folder before PATH: a git.exe in a reviewed branch.
# This variable turns that off for everything this hook starts (#651).
os.environ["NoDefaultCurrentDirectoryInExePath"] = "1"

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
GATE_AGENTS = {"implementer", "mutation-tester"}  # the agents that change code and commit it (#565, #571)
LOCK_HELD = re.compile(r"^SKIP  another check\.py run", re.MULTILINE)  # check.py --skip-if-passed, when a live run holds the lock
CODEQL_SKIP = 3  # codeql_local.py's exit codes: offline or no bundle for this OS (CI's CodeQL job runs) ...
CODEQL_LOCKED = 4  # ... and another live run holds the worktree's CodeQL lock, so it didn't start (#614)
MAX_GATE_BLOCKS = 3  # blocks of one agent before the gate lets it report whatever fails
EDIT_TOOLS = {"Edit", "Write", "MultiEdit", "NotebookEdit"}
# A read-only agent's Bash (the reviewer, the designer): one read-only git command with no shell syntax and no option that writes a file or starts a
# program, or a GET of a dotnet/ file at a commit (a polyfill's source). SHELL_SYNTAX is anything that could chain, redirect or substitute.
# Quotes too: --out''put is --output to git, but not to a text match. Wildcards too: Bash expands them after this check, so `git diff *`
# passes --output=x to git when a file has that name (#651). Also a `~` that Bash expands to the home folder (~/x, a=~/x; not HEAD~1), and
# control characters, which Bash can drop or read in another way than this check.
SHELL_SYNTAX = re.compile(r"""[;&|<>`$()\\{}'"*?\[\]\x00-\x08\x0a-\x1f\x7f]|(?:^|[ \t=:])~""")
# `git -C <path>` (a path without shell syntax or spaces) lets the agent read the branch in a worktree: its cwd is the main checkout.
# The path counts only when it is a work tree's root (at_work_tree_root).
# `branch --show-current` takes nothing after it: --no-show-current cancels it, and -D then deletes a branch.
READ_ONLY_GIT = re.compile(r"^git (?:-C (?P<path>(?!-)\S+) )?"
                           r"(?:(?P<command>diff|log|show|status|merge-base|rev-parse|rev-list|ls-files|ls-tree|cat-file|blame)(?: |$)"
                           r"|(?:branch --show-current|fetch (?:origin|upstream))$)")
# Options that write a file, start a program or print a file outside the work tree or an untracked one. They write: --output. They start: the diff, text conversion, smudge filter or merge driver (--remerge-diff, --diff-merges=remerge)
# the config names, gpg (--show-signature), the manual's viewer or a browser (--help). They print: --no-index (git diff),
# --contents and --ignore-revs-file (git blame; the second quotes the file's lines in its error). --stdin reads revisions and
# paths this check doesn't see. Git accepts any unambiguous prefix of a long option, so a word that is a
# prefix of one of these (--out, --ext) counts too.
DENIED_OPTIONS = ("output", "ext-diff", "textconv", "filters", "remerge-diff", "diff-merges", "show-signature", "help",
                  "no-index", "contents", "ignore-revs-file", "stdin")
BLAME_REVS_FILE = re.compile(r"[ \t]-[A-Za-z]*S")  # git blame -S <file>, also behind other short options (-wS<file>): it prints the file's lines
# git diff takes these for revisions, so one can stand for a blob (a tag of one), or reads the word after them as a revision even when it
# starts with `-` (--end-of-options, --default); the commit check of diff_prints_other_files doesn't see either.
DIFF_REVISION_OPTIONS = ("all", "branches", "tags", "remotes", "glob", "reflog", "indexed-objects", "alternate-refs", "bisect",
                         "end-of-options", "default")
# An absolute path, a drive or a `..` segment. Git for Windows takes any character before the colon for a drive, also two of two UTF-8 bytes.
OUTSIDE = re.compile(r"^(?:/|(?:.|[^\x00-\x7f]{2}):)|(?:^|/)\.\.(?:/|$)")
NETWORK_PATH = re.compile(r"[/\\]{2}")  # //server/share, also //wsl.localhost/<distro>
SIGNATURE_FORMAT = re.compile(r"%[+-]?G")  # a --format placeholder that runs gpg (%G?, %GS), also with git's + or - modifier (%+G?)
# The issue the agent reads itself: its fields, body and comments as JSON. The path is relative on purpose, and it counts only from the
# root of CLAUDE_PROJECT_DIR's checkout (in_project_root): another worktree's script would be the code of the branch under review.
ISSUE_SHOW = re.compile(r"^uv run \.github/scripts/project\.py show [0-9]+ --json(?: --repo \w[\w.-]*/[\w.-]+)?$")
ISSUE_VIEW = re.compile(r"^gh issue view \d+(?: --comments(?: -R [\w.-]+/[\w.-]+)?| -R [\w.-]+/[\w.-]+(?: --comments)?)?$")  # its fallback: needs no `project` scope
CURL = r"curl (?:-s|-sL|-Ls|-s -L|-L -s) "  # no other option: nothing that writes a file or sends data
RUNTIME_FILE = re.compile(r"^" + CURL + r"https://raw\.githubusercontent\.com/dotnet/[\w.-]+/[0-9a-f]{40}/[\w./-]+$")
DOC_PAGE = re.compile(r"^" + CURL + r"https://(?:code\.claude\.com/docs|learn\.microsoft\.com)/[\w./%-]+$")  # the docs CLAUDE.md sends agents to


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


def merge_base(root: Path) -> str | None:
    """The commit the branch left origin/develop at (develop when there's no origin), or None when neither exists."""
    for ref in ("origin/develop", "develop"):
        result = git(root, "merge-base", "HEAD", ref)
        if result.returncode == 0 and result.stdout.strip():
            return result.stdout.strip()
    return None


def changed_since(root: Path, base: str | None, *paths: str) -> bool:
    """True when a file under `paths` differs from `base` in the working tree (commits, edits and new files), or, with no base, from HEAD."""
    diff = git(root, "diff", "--name-only", base or "HEAD", "--", *paths)
    new = git(root, "ls-files", "--others", "--exclude-standard", "--", *paths)
    return bool(diff.stdout.strip() or new.stdout.strip())


def toplevel(path: str) -> Path | None:
    """The git work tree of a file or folder, even one that doesn't exist yet; None outside any."""
    folder = Path(path)
    while not folder.is_dir():
        if folder.parent == folder:
            return None
        folder = folder.parent
    top = git(folder, "rev-parse", "--show-toplevel")
    return Path(top.stdout.strip()) if top.returncode == 0 and top.stdout.strip() else None


def edited_roots(transcript: str) -> Counter[str]:
    """The work trees a subagent edited files in, by number of edits, from its transcript (one JSON object per line; an assistant
    message's tool_use blocks name the Edit and Write calls). Whatever can't be read counts for nothing."""
    counts: Counter[str] = Counter()
    try:
        lines = Path(transcript).read_text(encoding="utf-8", errors="replace").splitlines()
    except OSError:
        return counts
    for line in lines:
        try:
            entry = json.loads(line)
        except json.JSONDecodeError:
            continue
        message = entry.get("message") if isinstance(entry, dict) else None
        content = message.get("content") if isinstance(message, dict) else None
        for block in content if isinstance(content, list) else []:
            if isinstance(block, dict) and block.get("type") == "tool_use" and block.get("name") in EDIT_TOOLS:
                file_path = (block.get("input") or {}).get("file_path") if isinstance(block.get("input"), dict) else None
                top = toplevel(file_path) if isinstance(file_path, str) and file_path else None
                if top is not None:
                    counts[str(top)] += 1
    return counts


def edits_file(agent_id: str) -> Path | None:
    """Where post-edit records the work trees an agent edited in: a file per agent under the checkout CLAUDE_PROJECT_DIR names."""
    folder = git(FALLBACK_ROOT, "rev-parse", "--git-path", "openurzednik-check/agents")
    name = re.sub(r"[^A-Za-z0-9_-]", "_", agent_id)
    return FALLBACK_ROOT / folder.stdout.strip() / f"{name}.json" if folder.returncode == 0 and name else None


def record_edit(event: dict, path: str) -> None:
    """PostToolUse in a gated agent: count the file's work tree for its agent_id (the handback gate's only way to find it)."""
    agent_id = str(event.get("agent_id") or "")
    top = toplevel(path) if path and event.get("agent_type") in GATE_AGENTS else None
    file = edits_file(agent_id) if top is not None and agent_id else None
    if file is None or top is None:
        return
    try:
        counts = json.loads(file.read_text(encoding="utf-8")) if file.is_file() else {}
        counts = counts if isinstance(counts, dict) else {}
        counts[str(top)] = int(counts.get(str(top)) or 0) + 1
        file.parent.mkdir(parents=True, exist_ok=True)
        file.write_text(json.dumps(counts), encoding="utf-8")
    except (OSError, ValueError):
        return  # a gate that can't find the tree checks nothing; it never blocks


def agent_root(event: dict) -> Path | None:
    """The work tree the subagent worked in: where it edited most files; None when no edit is found. A subagent's Bash starts in the
    session's folder every time, so its own worktree can only be told from what it edited (a gated agent works in one): the
    Edit and Write calls of agent_transcript_path (SubagentStop), else the edits post-edit recorded for the agent_id."""
    counts = edited_roots(str(event.get("agent_transcript_path") or ""))
    if not counts and (file := edits_file(str(event.get("agent_id") or ""))) is not None and file.is_file():
        try:
            recorded = json.loads(file.read_text(encoding="utf-8"))
            counts = Counter({str(k): int(v) for k, v in recorded.items()}) if isinstance(recorded, dict) else counts
        except (OSError, ValueError):
            pass
    return Path(counts.most_common(1)[0][0]) if counts else None


def local_codeql(root: Path, tree: str) -> tuple[str | None, bool]:
    """The problem codeql_local.py reports for this tree, or None when it passes, can't run here (exit 3: no network or bundle; CI's
    CodeQL job runs) or already passed for this exact tree; and whether the problem is only that the agent's own run still holds
    the worktree's CodeQL lock (exit 4: the script starts nothing then, so it doesn't overwrite that run's database, #614)."""
    script = root / ".github" / "scripts" / "codeql_local.py"
    marker = git(root, "rev-parse", "--git-path", "openurzednik-check/codeql")
    marker_path = root / marker.stdout.strip() if marker.returncode == 0 else None
    if not script.is_file():
        return None, False
    if tree and marker_path and marker_path.is_file() and marker_path.read_text(encoding="utf-8").strip() == tree:
        return None, False
    result = run(root, [sys.executable, "-I", str(script)])
    if result.returncode == 0:
        if tree and marker_path:
            marker_path.parent.mkdir(parents=True, exist_ok=True)
            marker_path.write_text(tree + "\n", encoding="utf-8")
        return None, False
    if result.returncode == CODEQL_SKIP:
        return None, False
    if result.returncode == CODEQL_LOCKED:
        return ("Your own `codeql_local.py` run is still going in your work tree, so the done-gate didn't start a second one (it "
                "would overwrite its database). Wait for it to finish, fix what it reports, then finish."), True
    return "`codeql_local.py` reports an unsuppressed result (CLAUDE.md, Done checklist; fix it, or `// codeql[<id>] <reason>` above it):\n" + tail(result.stdout), False


def gate_state(root: Path, agent_id: str) -> tuple[Path | None, dict]:
    marker = git(root, "rev-parse", "--git-path", f"openurzednik-check/gate-{re.sub(r'[^A-Za-z0-9_-]', '_', agent_id) or 'agent'}.json")
    path = root / marker.stdout.strip() if marker.returncode == 0 else None
    try:
        state = json.loads(path.read_text(encoding="utf-8")) if path and path.is_file() else {}
    except (OSError, json.JSONDecodeError):
        state = {}
    return path, state if isinstance(state, dict) else {}


def done_gate(event: dict, handback: bool) -> int:
    """The done-gate of a gated agent: `check.py --fast` and, for C# changes, local CodeQL on the work tree it edited."""
    agent = event.get("agent_type")
    if agent not in GATE_AGENTS:
        return 0
    root = agent_root(event)
    if root is None:
        return 0  # no edit found for this agent: the cwd is the main checkout, which it didn't change
    base = merge_base(root)
    if not changed_since(root, base, *BUILD_INPUTS):
        return 0  # nothing the build sees differs from the base: nothing to check
    if not has_checks(root):
        return no_checks(root, f"the {agent}'s done-gate (check.py --fast)")
    problems = []
    waiting = False
    result = run(root, check_py(root, "--fast", "--skip-if-passed", "--quiet"))
    tree = run(root, check_py(root, "--tree-hash")).stdout.strip()
    if result.returncode != 0:
        problems.append("`check.py --fast` fails on your changes (CLAUDE.md, Done checklist):\n" + tail(result.stdout))
    elif LOCK_HELD.search(result.stdout):
        # --skip-if-passed exits 0 without checking when another run holds the work tree's lock: that isn't a pass.
        waiting = True
        problems.append("Another `check.py` run is still going in your work tree, so nothing was checked yet. Wait for it to finish "
                        "(`check.py --status`), fix what it reports, then finish.")
    elif changed_since(root, base, "*.cs"):
        codeql, waiting = local_codeql(root, tree)
        if codeql:
            problems.append(codeql)
    if not problems:
        return 0
    path, state = gate_state(root, str(event.get("agent_id") or ""))
    blocks, seen = int(state.get("blocks") or 0), state.get("trees") or []
    if blocks >= MAX_GATE_BLOCKS or (tree and tree in seen and not waiting):
        # Sent back enough times, or nothing changed since the last failure: end the loop and let the report say what failed.
        print(json.dumps({"systemMessage": f"The {agent}'s done-gate still fails; the agent ends unfixed:\n" + "\n".join(problems)}))
        return 0
    if path:
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(json.dumps({"blocks": blocks + 1, "trees": [*seen, tree] if tree and not waiting else seen}), encoding="utf-8")
    reason = "\n".join(problems) + f"\nFix it, then finish ({blocks + 1} of {MAX_GATE_BLOCKS} attempts)."
    return deny(reason) if handback else block(reason)


def subagent_stop(event: dict) -> int:
    return done_gate(event, handback=False)


def subagent_handback(event: dict) -> int:
    return done_gate(event, handback=True)


def has_option(command: str, options: tuple[str, ...]) -> bool:
    """True when a word of the command is (a prefix of) one of the long options; unparseable counts."""
    try:
        words = shlex.split(command)
    except ValueError:
        return True
    names = [word[2:].split("=", 1)[0] for word in words if word.startswith("--") and len(word) > 2]
    return any(option.startswith(name) for name in names for option in options)


def at_work_tree_root(folder: object) -> bool:
    """True when `folder` is an absolute path with a `.git` of its own, so git started there uses that repository. In any other folder git
    walks up and takes the first one laid out as a bare repository (HEAD, objects/, refs/), with a config that can name programs to run
    (safe.bareRepository in git-config(1)). A branch can bring such a folder but no `.git`: git refuses to track or check out that name.
    A network path is refused before anything opens it: the config there is another computer's, and even looking for `.git` contacts it."""
    return (isinstance(folder, str) and not NETWORK_PATH.match(folder) and Path(folder).is_absolute()
            and os.path.exists(os.path.join(folder, ".git")))


def diff_prints_other_files(arguments: str, root: Path) -> bool:
    """True when `git diff <arguments>` has a known form that prints a file outside the work tree or an untracked one. It is a guard against
    mistakes, not a proof: a deliberately built command can still print such a file (#651). Git does so for two paths when one is outside
    the work tree, or when it rejects the repository (another owner), and for one blob and one path, tracked or not
    (`git diff HEAD:a.txt .env`). So no revision or path may point outside, and git must resolve HEAD and, next to a path or another
    word, each word before `--` to a commit or a range of commits. A word with a colon names a blob or a folder, and it must not reach
    that question: with a tracked file named `a.txt^{commit}`, git resolves `HEAD:a.txt^{commit}`."""
    words = re.split(r"[ \t]+", arguments)  # as Bash splits them: no quotes here
    dashes = words.index("--") if "--" in words else len(words)
    revisions = [word for word in words[:dashes] if word and not word.startswith("-")]
    paths = words[dashes + 1:]
    if has_option(arguments, DIFF_REVISION_OPTIONS) or any(OUTSIDE.search(word) for word in revisions + paths):
        return True
    named = revisions if paths or len(revisions) > 1 else []
    commits = ["HEAD", *(side or "HEAD" for word in named for side in re.split(r"\.\.\.?", word, maxsplit=1))]
    return (any(commit.startswith("-") or ":" in commit for commit in commits)  # rev-parse would take a leading `-` for an option
            or git(root, "rev-parse", *(f"{commit}^{{commit}}" for commit in commits), "--").returncode != 0)


def is_read_only_git(command: str, cwd: object) -> bool:
    match = READ_ONLY_GIT.match(command)
    if match is None or SHELL_SYNTAX.search(command) or SIGNATURE_FORMAT.search(command) or has_option(command, DENIED_OPTIONS):
        return False
    folder = match["path"] or cwd
    if not at_work_tree_root(folder) or (match["command"] == "blame" and BLAME_REVS_FILE.search(command)):
        return False
    return match["command"] != "diff" or not diff_prints_other_files(command[match.end():], Path(folder))


def in_project_root(cwd: object) -> bool:
    """True when `cwd` is the root folder of CLAUDE_PROJECT_DIR's checkout itself (samefile: case, slashes and symlinks don't matter).
    Anything else counts as no: a missing, relative or nonexistent cwd, another worktree, and a subfolder, where the script's relative
    path names another file. Not repo_root, which answers FALLBACK_ROOT for a folder outside any work tree."""
    try:
        return isinstance(cwd, str) and os.path.isabs(cwd) and os.path.samefile(cwd, FALLBACK_ROOT)
    except (OSError, ValueError):
        return False


def has_dot_segment(url: str) -> bool:
    """True when the URL has a `.` or `..` path segment, percent-encoded (also more than once) or not: curl resolves `..`, so the
    request would leave the path the pattern checked."""
    while (decoded := unquote(url)) != url:
        url = decoded
    return any(segment in (".", "..") for segment in re.split(r"[/\\]", url))


def read_only_bash(event: dict) -> int:
    """A read-only agent (the reviewer, the designer): pass one read-only git command, `project.py show <n> --json`, `gh issue view`,
    or a GET of a dotnet/ file or a docs page; deny the rest."""
    command = str((event.get("tool_input") or {}).get("command") or "").strip()
    url_ok = bool(RUNTIME_FILE.match(command) or DOC_PAGE.match(command)) and not has_dot_segment(command)
    show_ok = bool(ISSUE_SHOW.match(command)) and in_project_root(event.get("cwd"))
    if is_read_only_git(command, event.get("cwd")) or url_ok or show_ok or ISSUE_VIEW.match(command):
        print(json.dumps({"hookSpecificOutput": {"hookEventName": "PreToolUse", "permissionDecision": "allow",
                                                 "permissionDecisionReason": "a read-only command"}}))
        return 0
    return deny("This agent is read-only: Bash runs only `git diff|log|show|status|merge-base|rev-parse|rev-list|ls-files|ls-tree|cat-file|blame`, `git branch --show-current` and "
                "`git fetch origin|upstream`, each optionally after `git -C <path>` (<path> is the absolute path of a work tree's root, the folder with `.git`, as C:/... on Windows, not on a network share; without -C your cwd must be such a root; no quotes, wildcards or other shell syntax: for a path pattern, name the folder, as in `git diff -- src`, or use Glob and Grep; no option that writes a file or starts a program, such as --output, --filters, --show-signature, --help or a %G format; and none that prints a file outside the work tree or an untracked one, such as --no-index, --contents, --ignore-revs-file or blame -S, or hides a revision, such as --stdin; in `git diff`, paths are relative and come after `--`, and next to a path or another revision each revision is a commit or a range of commits: `git diff HEAD -- src/A.cs`, `git diff A...B -- src`), `uv run .github/scripts/project.py show <n> --json [--repo <owner>/<name>]` (no other path, and only when your cwd is the root of the session's checkout; anywhere else read the issue with `gh issue view <n>` and `gh issue view <n> --comments`), `gh issue view <n> [--comments]`, and `curl -s` (or `-sL`) of `https://raw.githubusercontent.com/dotnet/<repo>/<40-hex commit>/<path>`, `https://code.claude.com/docs/<page>` or `https://learn.microsoft.com/<page>` (no `.` or `..` segment). "
                "Use Read, Grep and Glob for files; report what needs more.")


def pre_bash(event: dict) -> int:
    command = str((event.get("tool_input") or {}).get("command") or "")
    if DOTNET_FORMAT.search(command) and "--verify-no-changes" not in command:
        return deny("Run `dotnet format` only with `--verify-no-changes`, on a tree that builds (CLAUDE.md, Commands): "
                    "its fix mode can insert casts into code that doesn't compile, and merge-conflict markers into multi-target "
                    "projects. Fix what it reports by hand.")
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
    record_edit(event, path)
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
    handlers = {"stop": stop, "pre-bash": pre_bash, "post-edit": post_edit, "subagent-stop": subagent_stop,
                "subagent-handback": subagent_handback, "read-only-bash": read_only_bash,
                "reviewer-bash": read_only_bash}  # the guard's old name (#571), so an older agent file still gets it
    if len(argv) != 1 or argv[0] not in handlers:
        print(f"usage: checks.py {{{'|'.join(handlers)}}} < hook-input.json", file=sys.stderr)
        return 1  # a wiring mistake never blocks the agent
    try:
        event = json.loads(sys.stdin.read() or "{}")
    except json.JSONDecodeError:
        return read_only_bash({}) if handlers[argv[0]] is read_only_bash else 0  # the guard fails closed: no command to judge is a deny
    return handlers[argv[0]](event if isinstance(event, dict) else {})


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
