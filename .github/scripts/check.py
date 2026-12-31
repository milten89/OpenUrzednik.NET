# /// script
# requires-python = ">=3.12"
# ///
"""Run the local checks in one command, in three tiers, and print a pass/fail summary.

Usage (from anywhere in the repository):
    uv run .github/scripts/check.py --fast    # format, build and unit tests on net10.0: the inner loop
    uv run .github/scripts/check.py           # + package_guard.py, the agent config and package validation (pack): before a PR
    uv run .github/scripts/check.py --full    # + net472 (Windows), the Native AOT smoke app, the edge tests (Linux, macOS),
                                              #   zizmor, CodeQL and the mutation shards the branch's committed changes affect
    uv run .github/scripts/check.py --list    # print the steps of the chosen tier and what each would do, run nothing
Options: --base <ref> is the branch the mutation shards are selected against (default origin/develop); --skip-if-passed
exits at once when this tier (or a higher one) already passed for the same working tree; --quiet prints only the failed
steps (with the end of their logs) and the summary, for a run an agent reads (#565).

A run with no failed step records a hash of the working tree (every tracked and untracked, not ignored file, through a
temporary git index) for its tier, under .git/openurzednik-check/ (per worktree). A run holds that folder's lock, so a
second run in the same tree (a hook while a check is going) doesn't build alongside it: with --skip-if-passed it skips, else
it fails; a lock left by a dead run is taken over. --skip-if-passed compares with it, so the
Claude Code hooks (.claude/hooks/checks.py) and the pre-push hook cost nothing when the same tree already passed. A tree
that changes during the run isn't recorded.

Tiers:
  --fast   build OpenUrzednik.slnx for net10.0 with TreatWarningsAsErrors (every analyzer: CA, IDE, IDISP, Sonar, Meziantou,
           StyleCop), run its tests (the unit and architecture tests; explicit tests against real APIs don't run), then
           dotnet format whitespace and dotnet format style with --verify-no-changes. Every test run (net472 too) takes a hang
           dump as CI does: 10 minutes without a finished test write a heap dump into <output>/test-results (artifacts/check
           unless CHECK_PY_OUTPUT is set) and kill the test host, so the step fails.
           It also runs stale_names.py: no README, doc or XML doc names a public type or member the branch removed from a PublicAPI.*.txt.
  default  everything in --fast, plus package_guard.py, analyzer_globalconfig.py --check (the root .globalconfig lists exactly
           the rules of the pinned opt-in analyzers), the agent-config checker (agent_config_check.py), the pack of
           OpenUrzednik.Packages.slnf (package validation, which builds every target, netstandard2.0 included).
  --full   everything in the default tier, plus the net472 tests (Windows only, built per test project as CI does, with
           the benchmarks built for net472 too; TreatWarningsAsErrors on every build), the Native AOT publish and run of tests/OpenUrzednik.AotSmoke,
           tests/Scripts/edge-tests.sh (Linux or macOS; on Windows run it in WSL 2), zizmor's audit of .github/ as the scripts job runs it (`uvx zizmor==<ZIZMOR_VERSION of
           .github/workflows/scripts.yml> --offline .github/`; SKIP without uvx), CI's CodeQL analysis of the C# code
           (.github/scripts/codeql_local.py: the pinned bundle, cached outside the repository, the shared
           .github/codeql/codeql-config.yml; fails on any result without a `// codeql[<id>] <reason>` suppression, SKIP when
           the network is unreachable; another download failure fails it, and so does its exit 4, another codeql_local.py run
           holding this worktree's CodeQL lock: nothing was checked) and tests/Mutation/run.py --changed-since
           <base> --all (the shards the committed changes affect; with uncommitted changes, the summary says they weren't
           selected).

Output: one line when a step starts ([3/9] <step> · started · ETA · log) and one when it ends (PASS/FAIL/SKIP and its duration;
a failed step adds the last lines of its log), a line every two minutes while a step runs, and the summary at the end. Each step's
full output goes to artifacts/check/logs/<step>.log; --verbose streams it to the terminal instead, as before. --quiet drops the
start lines, the two-minute lines and the PASS and SKIP lines: a failed step still prints its result line and the end of its log,
and the summary is the same (the status file and `--status` are written as in any run). The state of the run
is kept in artifacts/check/status.json (`check.py --status` prints it, also while another run goes on, with the mutation shard in
progress), and each passed step's duration in artifacts/check/durations.json, which the ETA is computed from.

Every step runs even after another one fails, except a step that needs a failed step's output (the tests and the format check
need their build): that one is SKIP, with the reason. A step this OS can't run is SKIP, never PASS, and so are the tests of a
.NET target whose runtime isn't installed (`dotnet --list-runtimes`). CI runs its own jobs; this
script is for local runs only and changes no required check.
Exit codes: 0 no step failed (skipped ones don't count), 1 a step failed, 2 a usage error.
The environment variable CHECK_PY_PLATFORM (win32, linux, darwin) overrides the detected OS, and CHECK_PY_OUTPUT the folder of
the logs, status file and durations; the edge tests use both.
"""

from __future__ import annotations

import argparse
import json
import locale
import os
import re
import shutil
import subprocess
import sys
import tempfile
import threading
import time
from collections import deque
from collections.abc import Callable
from dataclasses import dataclass, field
from pathlib import Path
from typing import Any

ROOT = Path(__file__).resolve().parents[2]
TIERS = ("fast", "default", "full")
# CHECK_PY_OUTPUT moves the logs, the status file and the durations (the edge tests run check.py inside a real run).
CHECK_OUTPUT = Path(os.environ.get("CHECK_PY_OUTPUT") or ROOT / "artifacts" / "check")
STATUS_FILE = CHECK_OUTPUT / "status.json"
DURATIONS_FILE = CHECK_OUTPUT / "durations.json"
MUTATION_STATUS_FILE = ROOT / "artifacts" / "mutation" / "status.json"
HEARTBEAT_SECONDS = 120
# acquire_lock: tries in all; reads of an empty lock file (its pid not written yet) before it counts as dead; the pause between.
LOCK_ATTEMPTS = 20
LOCK_EMPTY_READS = 10
LOCK_RETRY_SECONDS = 0.1
LOCK_GUARD_STALE_SECONDS = 10  # take_over's guard file: older than this, a run died while holding it
FAILED_LOG_LINES = 30
# The one pin of zizmor's version: the scripts job's env (a second copy here would drift).
SCRIPTS_WORKFLOW = ".github/workflows/scripts.yml"
BENCHMARKS_PROJECT = "benchmarks/OpenUrzednik.Benchmarks/OpenUrzednik.Benchmarks.csproj"
# The test runs' hang dump, as in CI (#586, Microsoft.Testing.Extensions.HangDump): after 10 minutes in which no test of a test app
# finishes, a heap dump of its test host goes into <output>/test-results and the host is killed, so the step fails instead of
# hanging for good. The timer restarts with every finished test, and the slowest test app takes 22 s as a whole in a local net10.0
# run (OpenUrzednik.MF.WhiteList.FlatFile.Tests, 30.12.2026) and the net472 test step 1.9 min at most on CI (#586): a slow laptop
# stays far from 10 minutes without a finished test.
HANG_DUMP = ["--results-directory", str(CHECK_OUTPUT / "test-results"), "--hangdump", "--hangdump-timeout", "10m", "--hangdump-type", "Heap"]


@dataclass
class Step:
    name: str
    tier: str
    commands: list[list[str]]
    needs: str | None = None  # a step whose failure makes this one SKIP
    only_on: tuple[str, ...] = ()  # platforms this step runs on; empty = every platform
    skip_reason: str = ""
    warn_if_dirty: bool = False  # note in the summary that uncommitted changes weren't part of the step
    runtime: str = ""  # a Microsoft.NETCore.App major the step's tests run on; SKIP when it isn't installed
    requires: str = ""  # a tool the step can't run without: SKIP when it isn't on PATH
    error: str = ""  # why the step can't be set up: FAIL without running
    skip_code: int | None = None  # an exit code that means "can't run here" (SKIP with skip_reason), not a failure
    stream: bool = False  # the step prints its own progress lines (run.py): show them, not only the log
    status: str = ""
    detail: str = ""
    seconds: float = 0.0
    planned: list[str] = field(default_factory=list)


def platform() -> str:
    value = os.environ.get("CHECK_PY_PLATFORM", sys.platform)
    return "win32" if value.startswith("win") else value


def net472_commands() -> list[list[str]]:
    # As the CI job test (net472): per test project, since a solution build with --framework net472 would force it on the
    # libraries too; TestCommon is a library and AotSmoke targets .NET only.
    skip = {"OpenUrzednik.TestCommon.csproj", "OpenUrzednik.AotSmoke.csproj"}
    projects = sorted(p for p in (ROOT / "tests").rglob("*.csproj") if p.name not in skip and "bin" not in p.parts and "obj" not in p.parts)
    # With TreatWarningsAsErrors, as the other build steps and the CI job (ContinuousIntegrationBuild) do (#460).
    commands = [["dotnet", "build", p.relative_to(ROOT).as_posix(), "--framework", "net472", "-p:TreatWarningsAsErrors=true"] for p in projects]
    # The benchmarks' .NET Framework target (#362) is built, not run, as in the CI job: nothing else compiles it.
    commands.append(["dotnet", "build", BENCHMARKS_PROJECT, "--framework", "net472", "-p:TreatWarningsAsErrors=true"])
    # dotnet test expands the glob itself, after the builds above have produced the modules.
    commands.append(["dotnet", "test", "--test-modules", "tests/*/bin/Debug/net472/OpenUrzednik.*Tests.exe", *HANG_DUMP])
    return commands


def zizmor_step() -> Step:
    """zizmor's audit with the version the scripts job pins (its ZIZMOR_VERSION env value)."""
    try:
        text = (ROOT / SCRIPTS_WORKFLOW).read_text(encoding="utf-8")
    except OSError:
        text = ""
    match = re.search(r"^\s*ZIZMOR_VERSION:\s*[\"']?([0-9][0-9A-Za-z.+-]*)[\"']?\s*(?:#.*)?$", text, re.MULTILINE)
    if not match:
        return Step("zizmor", "full", [], error=f"no ZIZMOR_VERSION pin in {SCRIPTS_WORKFLOW}")
    return Step("zizmor", "full", [["uvx", f"zizmor=={match[1]}", "--offline", ".github/"]], requires="uvx",
                skip_reason="uvx isn't on PATH: install uv (CI runs zizmor in the scripts job)")


def build_steps(base: str) -> list[Step]:
    py = sys.executable
    aot_binary = "artifacts/aot/OpenUrzednik.AotSmoke" + (".exe" if platform() == "win32" else "")
    return [
        Step("build net10.0", "fast", [["dotnet", "build", "OpenUrzednik.slnx", "--framework", "net10.0", "-p:TreatWarningsAsErrors=true"]]),
        Step("test net10.0", "fast", [["dotnet", "test", "OpenUrzednik.slnx", "--framework", "net10.0", "--no-build", *HANG_DUMP]], needs="build net10.0", runtime="10"),
        # Whitespace and code style only: the build above ran every analyzer with TreatWarningsAsErrors (ADR-0030).
        Step("format", "fast", [["dotnet", "format", "whitespace", "OpenUrzednik.slnx", "--verify-no-changes"],
                                ["dotnet", "format", "style", "OpenUrzednik.slnx", "--verify-no-changes"]], needs="build net10.0"),
        # Seconds: git diff of the PublicAPI files against the merge base, then a text search (stale_names.py).
        Step("stale names", "fast", [[py, "-I", ".github/scripts/stale_names.py", "--base", base]], skip_code=3,
             skip_reason=f"no merge base with {base}: fetch it, or pass --base"),
        Step("package_guard", "default", [[py, "-I", ".github/scripts/package_guard.py"]]),
        # The opt-in analyzers' rule list against the pinned versions (ADR-0030); it reads the restored packages, so SKIP
        # (exit 3) when they aren't there.
        Step("analyzer globalconfig", "default", [[py, "-I", ".github/scripts/analyzer_globalconfig.py", "--check"]], skip_code=3,
             skip_reason="the pinned analyzer packages aren't restored (build.yml checks it after its restore)"),
        # The checker needs PyYAML: uv provides it from the script's metadata; without uv, the python3 running this needs it.
        Step("agent config", "default", [[*(["uv", "run"] if shutil.which("uv") else [py, "-I"]), ".github/scripts/agent_config_check.py",
                                          "--root", ".", "--profile", "project", "--strict"]]),
        Step("pack (package validation)", "default", [["dotnet", "pack", "OpenUrzednik.Packages.slnf", "-c", "Release", "-p:TreatWarningsAsErrors=true", "--output", "artifacts/check-packages"]]),
        Step("test net472", "full", net472_commands(), only_on=("win32",), skip_reason=".NET Framework runs on Windows only (CI job test (net472))"),
        Step("aot smoke", "full", [
            ["dotnet", "publish", "tests/OpenUrzednik.AotSmoke/OpenUrzednik.AotSmoke.csproj", "-c", "Release", "--framework", "net10.0", "--output", "artifacts/aot"],
            [aot_binary],
        ]),
        Step("edge tests", "full", [["bash", "tests/Scripts/edge-tests.sh"]], only_on=("linux", "darwin"),
             skip_reason="needs Linux or macOS: run `bash tests/Scripts/edge-tests.sh` in WSL 2"),
        zizmor_step(),
        Step("codeql", "full", [[py, "-I", ".github/scripts/codeql_local.py"]], skip_code=3,
             skip_reason="the network is unreachable, so the CodeQL bundle couldn't be downloaded, or this OS has none: CI's CodeQL job runs"),
        Step("mutation (changed shards)", "full", [[py, "-I", "tests/Mutation/run.py", "--changed-since", base, "--all"]], warn_if_dirty=True,
             stream=True),
    ]


def clock(timestamp: float) -> str:
    return time.strftime("%H:%M", time.localtime(timestamp))


def duration(seconds: float) -> str:
    minutes, rest = divmod(round(seconds), 60)
    return f"{minutes}m{rest:02d}s" if minutes else f"{rest}s"


def read_json(path: Path) -> Any:
    try:
        return json.loads(path.read_text(encoding="utf-8"))
    except (OSError, ValueError):
        return None


def write_json(path: Path, value: Any) -> None:
    """Writes through a temporary file, so a reader (`--status`) never sees half a file."""
    try:
        path.parent.mkdir(parents=True, exist_ok=True)
        temp = path.with_name(f"{path.name}.{os.getpid()}.tmp")
        temp.write_text(json.dumps(value, indent=2, ensure_ascii=False), encoding="utf-8")
    except OSError:
        return
    # On Windows the replace fails while a reader (`--status`) has the file open: try again shortly, then give up for this update.
    for attempt in range(5):
        try:
            os.replace(temp, path)
            return
        except PermissionError:
            time.sleep(0.05 * (attempt + 1))
        except OSError:
            break
    temp.unlink(missing_ok=True)


def decode(raw: bytes) -> str:
    """A line of a child's output: UTF-8 (dotnet's), else the system's code page (a console tool on Polish Windows writes cp1250)."""
    try:
        return raw.decode("utf-8")
    except UnicodeDecodeError:
        return raw.decode(locale.getencoding(), errors="replace")


def run_logged(command: list[str], cwd: Path, log: Path, *, env: dict[str, str] | None = None, echo: bool = False,
               heartbeat: Callable[[float], None] | None = None) -> int:
    """Runs a command with its output (stdout and stderr) appended to `log`, and also printed when `echo`.

    `heartbeat(elapsed seconds)` is called every HEARTBEAT_SECONDS while the command runs, even when it prints nothing.
    Raises OSError when the command can't start. tests/Mutation/run.py runs Stryker through this function too.
    """
    log.parent.mkdir(parents=True, exist_ok=True)
    with log.open("a", encoding="utf-8", errors="replace") as file:
        file.write(f"$ {' '.join(command)}\n")
        file.flush()
        process = subprocess.Popen(command, cwd=cwd, env=env, stdout=subprocess.PIPE, stderr=subprocess.STDOUT)

        def copy() -> None:
            assert process.stdout is not None
            for raw in process.stdout:
                line = decode(raw).rstrip("\r\n") + "\n"
                file.write(line)
                file.flush()
                if echo:
                    sys.stdout.write(line)
                    sys.stdout.flush()

        reader = threading.Thread(target=copy, daemon=True)
        reader.start()
        start = time.monotonic()
        try:
            while True:
                try:
                    code = process.wait(timeout=HEARTBEAT_SECONDS)
                    break
                except subprocess.TimeoutExpired:
                    if heartbeat is not None:
                        heartbeat(time.monotonic() - start)
        except BaseException:
            # Ctrl+C or an error here: stop the child as subprocess.run does, so the lock isn't released while it still builds.
            process.kill()
            process.wait()
            raise
        finally:
            reader.join()
        return code


def log_tail(log: Path, count: int = FAILED_LOG_LINES) -> list[str]:
    try:
        with log.open(encoding="utf-8", errors="replace") as file:
            return [line.rstrip("\n") for line in deque(file, maxlen=count)]
    except OSError:
        return []


def shown(path: Path) -> str:
    """A path as the output names it: from the repository root when it's inside."""
    try:
        return path.resolve().relative_to(ROOT).as_posix()
    except ValueError:
        return path.as_posix()


def slug(name: str) -> str:
    return re.sub(r"[^a-z0-9.]+", "-", name.lower()).strip("-")


class Progress:
    """The progress lines of a run, its status file and the step durations its ETA comes from."""

    def __init__(self, tier: str, steps: list[Step], base: str, quiet: bool = False) -> None:
        self.tier, self.steps, self.base, self.quiet = tier, steps, base, quiet
        self.started = time.time()
        history = read_json(DURATIONS_FILE)
        self.history: dict[str, float] = history if isinstance(history, dict) else {}
        self.current: Step | None = None
        self.current_started = 0.0

    def number(self, step: Step) -> str:
        return f"[{self.steps.index(step) + 1}/{len(self.steps)}]"

    def eta(self, elapsed: float = 0.0) -> str:
        """The run's expected end: now + the recorded durations of the steps still to run, less the current step's elapsed time."""
        waiting = [s for s in self.steps if not s.status and s is not self.current]
        todo = ([self.current] if self.current is not None else []) + waiting
        if any(s.name not in self.history for s in todo):
            return "unknown"
        left = sum(float(self.history[s.name]) for s in todo) - elapsed
        return clock(time.time() + max(left, 0.0))

    def log(self, step: Step) -> Path:
        return CHECK_OUTPUT / "logs" / f"{slug(step.name)}.log"

    def start(self, step: Step) -> None:
        self.current, self.current_started = step, time.time()
        self.write()
        if self.quiet:
            return
        log = shown(self.log(step))
        print(f"{self.number(step)} {step.name} · started {clock(self.current_started)} · ETA {self.eta()} · log {log}", flush=True)

    def heartbeat(self, step: Step, elapsed: float) -> None:
        self.write()
        if self.quiet:
            return
        print(f"      … {step.name} running {duration(elapsed)} · ETA {self.eta(elapsed)}", flush=True)

    def end(self, step: Step) -> None:
        self.current = None
        took = f" {duration(step.seconds)}" if step.status in ("PASS", "FAIL") else ""
        detail = f" ({step.detail})" if step.detail else ""
        if step.status == "FAIL" or not self.quiet:
            print(f"{self.number(step)} {step.status} {step.name}{took}{detail}", flush=True)
        # A streamed step (the mutation run) has already shown its log, unless --quiet kept it back.
        if step.status == "FAIL" and (not step.stream or self.quiet):
            for line in log_tail(self.log(step)):
                print(f"      | {line}", flush=True)
        if step.status in ("PASS", "FAIL", "SKIP"):  # a skipped step takes no time, which the next ETA needs to know too
            self.history[step.name] = round(step.seconds, 1)
        self.write()

    def finish(self) -> None:
        self.write(finished=True)
        write_json(DURATIONS_FILE, self.history)

    def write(self, finished: bool = False) -> None:
        write_json(STATUS_FILE, {
            "pid": os.getpid(),
            "tier": self.tier,
            "base": self.base,
            "started": self.started,
            "finished": time.time() if finished else None,
            "current": None if self.current is None else self.current.name,
            "current_started": self.current_started if self.current is not None else None,
            "eta": None if finished else self.eta(time.time() - self.current_started if self.current is not None else 0.0),
            "steps": [{"name": s.name, "status": s.status or ("RUN" if s is self.current else "WAIT"), "seconds": round(s.seconds, 1),
                       "detail": s.detail, "log": shown(self.log(s))} for s in self.steps],
        })


def print_status() -> int:
    """`--status`: the state of the last or current run, from its status file (and the mutation step's, while it runs)."""
    status = read_json(STATUS_FILE)
    if not isinstance(status, dict):
        print(f"No check.py run recorded ({shown(STATUS_FILE)} is missing).")
        return 1
    running = status.get("finished") is None and pid_alive(int(status.get("pid") or 0))
    state = "running" if running else "finished" if status.get("finished") else "stopped (the run died)"
    started = float(status.get("started") or 0)
    ended = float(status.get("finished") or time.time())
    print(f"check.py {status.get('tier')} tier, {state}: started {clock(started)}, {duration(ended - started)}"
          + (f", ETA {status.get('eta')}" if running else ""))
    steps = status.get("steps") or []
    for number, step in enumerate(steps, 1):
        took = f" {duration(step.get('seconds') or 0)}" if step.get("status") in ("PASS", "FAIL") else ""
        detail = f" ({step['detail']})" if step.get("detail") else ""
        print(f"  [{number}/{len(steps)}] {step.get('status'):<4} {step.get('name')}{took}{detail}")
        if step.get("status") == "RUN" and running:
            print(f"        running {duration(time.time() - float(status.get('current_started') or time.time()))}, log {step.get('log')}")
            shards = read_json(MUTATION_STATUS_FILE) if step.get("name", "").startswith("mutation") else None
            if isinstance(shards, dict) and shards.get("current"):
                print(f"        shard {shards.get('index')}/{shards.get('total')} {shards.get('current')}, "
                      f"started {clock(float(shards.get('current_started') or 0))}, mutation ETA {shards.get('eta')}")
    return 0


def tree_hash() -> str | None:
    """The git tree of the whole working tree (tracked and untracked, not ignored), built in a temporary index; None outside git."""
    try:
        index = subprocess.run(["git", "rev-parse", "--git-path", "index"], capture_output=True, text=True, cwd=ROOT)
        if index.returncode != 0:
            return None
        source = ROOT / index.stdout.strip()
        with tempfile.TemporaryDirectory() as temp:
            env = {**os.environ, "GIT_INDEX_FILE": str(Path(temp) / "index")}
            if source.is_file():
                shutil.copyfile(source, env["GIT_INDEX_FILE"])
            if subprocess.run(["git", "add", "-A"], capture_output=True, cwd=ROOT, env=env).returncode != 0:
                return None
            tree = subprocess.run(["git", "write-tree"], capture_output=True, text=True, cwd=ROOT, env=env)
            return tree.stdout.strip() if tree.returncode == 0 else None
    except OSError:
        return None


def passes_dir() -> Path | None:
    try:
        result = subprocess.run(["git", "rev-parse", "--git-path", "openurzednik-check"], capture_output=True, text=True, cwd=ROOT)
    except OSError:  # no git: nothing is recorded or locked
        return None
    return ROOT / result.stdout.strip() if result.returncode == 0 else None


def passed(tier: str, tree: str | None) -> str | None:
    """The tier (this one or a higher one) that already passed for this tree, if any."""
    folder = passes_dir()
    if tree is None or folder is None:
        return None
    for candidate in TIERS[TIERS.index(tier):]:
        try:
            if (folder / candidate).read_text(encoding="utf-8").strip() == tree:
                return candidate
        except OSError:
            continue
    return None


def record(tier: str, tree: str | None) -> None:
    folder = passes_dir()
    if tree is None or folder is None or tree_hash() != tree:  # a tree that changed during the run proves nothing
        return
    try:
        folder.mkdir(parents=True, exist_ok=True)
        (folder / tier).write_text(tree + "\n", encoding="utf-8")
    except OSError:
        pass


def pid_alive(pid: int) -> bool:
    if pid <= 0:
        return False
    if sys.platform == "win32":  # os.kill(pid, 0) would send CTRL_C_EVENT on Windows
        import ctypes

        kernel32 = ctypes.windll.kernel32
        handle = kernel32.OpenProcess(0x1000, False, pid)  # PROCESS_QUERY_LIMITED_INFORMATION
        if not handle:
            return False
        code = ctypes.c_ulong()
        try:
            return bool(kernel32.GetExitCodeProcess(handle, ctypes.byref(code))) and code.value == 259  # STILL_ACTIVE
        finally:
            kernel32.CloseHandle(handle)
    try:
        os.kill(pid, 0)
    except ProcessLookupError:
        return False
    except PermissionError:
        return True
    return True


def take_over(lock: Path, seen: str) -> None:
    """Removes a dead run's lock, but only while it still holds `seen` (what the caller judged dead), and under a short guard file:
    two runs that both found it dead would otherwise each remove it, the second one the lock the first had just taken. A guard
    left by a run that died inside this function is removed once it is LOCK_GUARD_STALE_SECONDS old. Any OSError (Windows: another
    process has the file open; no permission) leaves the lock as it is, after a pause, for the caller's next try."""
    guard = lock.with_name(lock.name + ".takeover")
    try:
        os.close(os.open(guard, os.O_CREAT | os.O_EXCL | os.O_WRONLY))
    except FileExistsError:
        try:
            if time.time() - guard.stat().st_mtime > LOCK_GUARD_STALE_SECONDS:
                guard.unlink()
        except OSError:
            pass
        time.sleep(LOCK_RETRY_SECONDS)
        return
    except OSError:
        time.sleep(LOCK_RETRY_SECONDS)
        return
    try:
        if lock.read_text(encoding="utf-8").strip() == seen:
            lock.unlink()
    except FileNotFoundError:
        pass  # its holder released it meanwhile
    except OSError:
        time.sleep(LOCK_RETRY_SECONDS)
    finally:
        try:
            guard.unlink(missing_ok=True)
        except OSError:
            pass


def release_lock(lock: Path) -> None:
    """Removes a lock this process holds. On Windows a waiting run that reads it at that moment makes the unlink fail
    (PermissionError): the lock then stays with this process's pid, which the next run finds dead and takes over."""
    try:
        lock.unlink(missing_ok=True)
    except OSError:
        pass


def acquire_lock(folder: Path | None = None) -> Path | int | None:
    """Take this working tree's lock: its path when taken, the holder's pid when another live run holds it, None outside git or
    when it can't be taken (an OSError, or LOCK_ATTEMPTS tries).

    Two runs in one tree would build into the same obj/ and bin/ folders and fail each other (file locks on Windows). A lock
    left by a run that died is taken over; an empty one is read again for up to LOCK_EMPTY_READS pauses first, because a live
    run writes its pid only after creating the file. `folder` names another lock folder: tests/Mutation/scoped.py takes one shared by
    every worktree (#571).
    """
    folder = folder if folder is not None else passes_dir()
    if folder is None:
        return None
    lock = folder / "lock"
    try:
        folder.mkdir(parents=True, exist_ok=True)
    except OSError:  # a file in its place, no permission, a full disk
        return None
    empty_reads = 0
    for _ in range(LOCK_ATTEMPTS):
        try:
            handle = os.open(lock, os.O_CREAT | os.O_EXCL | os.O_WRONLY)
        except FileExistsError:
            try:
                text = lock.read_text(encoding="utf-8").strip()
            except FileNotFoundError:
                continue  # its holder just released it
            except OSError:
                text = ""  # Windows: the holder still has it open to write its pid
            if not text and empty_reads < LOCK_EMPTY_READS:
                # Created but its pid not written yet (between O_EXCL and the write): taking it over now would let two runs in.
                empty_reads += 1
                time.sleep(LOCK_RETRY_SECONDS)
                continue
            holder = int(text) if text.isdigit() else 0  # still empty, or not a pid: a run that died
            if holder and holder != os.getpid() and pid_alive(holder):
                return holder
            take_over(lock, text)
            continue
        except OSError:
            return None
        with os.fdopen(handle, "w", encoding="utf-8") as file:
            file.write(f"{os.getpid()}\n")
        return lock
    return None


def select(steps: list[Step], tier: str) -> list[Step]:
    level = TIERS.index(tier)
    chosen = [s for s in steps if TIERS.index(s.tier) <= level]
    here = platform()
    for s in chosen:
        if s.error:
            s.status, s.detail = "FAIL", s.error
        elif (s.only_on and here not in s.only_on) or (s.requires and shutil.which(s.requires) is None):
            s.status, s.detail = "SKIP", s.skip_reason
    return chosen


def has_uncommitted_changes() -> bool:
    """True when `git status --porcelain` lists a change; False when it lists none or git can't answer."""
    try:
        result = subprocess.run(["git", "status", "--porcelain"], capture_output=True, text=True, cwd=ROOT)
    except OSError:
        return False
    return result.returncode == 0 and bool(result.stdout.strip())


def installed_runtimes() -> set[str]:
    """The majors of the installed Microsoft.NETCore.App runtimes, from `dotnet --list-runtimes`."""
    if shutil.which("dotnet") is None:
        return set()
    try:
        out = subprocess.run(["dotnet", "--list-runtimes"], capture_output=True, text=True, cwd=ROOT).stdout
    except OSError:
        return set()
    return {line.split()[1].split(".")[0] for line in out.splitlines() if line.startswith("Microsoft.NETCore.App ") and len(line.split()) > 1}


def run_step(step: Step, done: dict[str, Step], runtimes: set[str] | None = None, progress: Progress | None = None,
             verbose: bool = False) -> None:
    if step.status in ("SKIP", "FAIL"):
        return
    if step.runtime and shutil.which("dotnet") is not None and step.runtime not in (runtimes if runtimes is not None else installed_runtimes()):
        step.status, step.detail = "SKIP", f"the .NET {step.runtime} runtime isn't installed (CI runs these tests)"
        return
    if step.needs and done.get(step.needs) and done[step.needs].status != "PASS":
        step.status, step.detail = "SKIP", f"needs a passing '{step.needs}'"
        return
    if progress is not None:
        progress.start(step)
        progress.log(step).unlink(missing_ok=True)
    start = time.monotonic()
    for number, command in enumerate(step.commands, 1):
        tool = command[0]
        if tool != sys.executable and not tool.startswith("artifacts/") and shutil.which(tool) is None:
            step.status, step.detail = "FAIL", f"{tool} not found on PATH"
            break
        if tool.startswith("artifacts/"):
            command = [str(ROOT / tool), *command[1:]]
        try:
            if verbose or progress is None:
                print(f"\n=== {step.name}: {' '.join(command)}", flush=True)
                code = subprocess.run(command, cwd=ROOT).returncode
            else:
                if len(step.commands) > 1 and not progress.quiet:
                    print(f"      ({number}/{len(step.commands)}) {' '.join(command[:3])}", flush=True)
                code = run_logged(command, ROOT, progress.log(step), echo=step.stream and not progress.quiet,
                                  heartbeat=None if step.stream else lambda _: progress.heartbeat(step, time.monotonic() - start))
        except OSError as error:
            step.status, step.detail = "FAIL", f"{command[0]}: {error.strerror or error}"
            break
        if step.skip_code is not None and code == step.skip_code:
            step.status, step.detail = "SKIP", step.skip_reason
            break
        if code != 0:
            step.status, step.detail = "FAIL", f"exit code {code}: {' '.join(command[:4])}"
            break
    else:
        step.status = "PASS"
    step.seconds = time.monotonic() - start
    if step.warn_if_dirty and has_uncommitted_changes():
        note = "selected from committed changes only: commit first, or run `run.py <shard>` for uncommitted ones"
        step.detail = f"{step.detail}; {note}" if step.detail else note


def summary(steps: list[Step]) -> int:
    print("\n=== Summary")
    width = max(len(s.name) for s in steps)
    for s in steps:
        took = f"{s.seconds:6.0f}s" if s.status in ("PASS", "FAIL") else "       "
        print(f"{s.status:<4}  {s.name:<{width}}  {took}  {s.detail}".rstrip())
    failed = sum(s.status == "FAIL" for s in steps)
    skipped = sum(s.status == "SKIP" for s in steps)
    passed = sum(s.status == "PASS" for s in steps)
    print(f"\n{passed} passed, {failed} failed, {skipped} skipped")
    return 1 if failed else 0


def main(argv: list[str]) -> int:
    # A redirected stdout on Windows uses the ANSI code page: a test's or run.py's non-ASCII output would raise there.
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    parser = argparse.ArgumentParser(description="Run the local checks of OpenUrzednik.NET in tiers.")
    tier = parser.add_mutually_exclusive_group()
    tier.add_argument("--fast", action="store_true", help="format, build and tests on net10.0")
    tier.add_argument("--full", action="store_true", help="every check that runs locally")
    parser.add_argument("--list", action="store_true", help="print the steps without running them")
    parser.add_argument("--base", default="origin/develop", help="ref the mutation shards are selected against")
    parser.add_argument("--skip-if-passed", action="store_true", help="exit at once if this tier already passed for this tree")
    parser.add_argument("--tree-hash", action="store_true", help="print the working tree's hash (what a pass records) and exit")
    output = parser.add_mutually_exclusive_group()
    output.add_argument("--verbose", action="store_true", help="stream every step's output to the terminal instead of its log file")
    output.add_argument("--quiet", action="store_true", help="print only the failed steps (with the end of their logs) and the summary")
    parser.add_argument("--status", action="store_true", help="print the state of the current or last run and exit")
    args = parser.parse_args(argv)
    if args.tree_hash:
        print(tree_hash() or "")
        return 0
    if args.status:
        return print_status()
    if not args.base.strip():
        parser.error("--base needs a ref")
    tier = "fast" if args.fast else "full" if args.full else "default"
    chosen = select(build_steps(args.base), tier)
    if args.list:
        for s in chosen:
            print(f"{s.status}  {s.name}  ({s.detail})" if s.status in ("SKIP", "FAIL") else f"RUN   {s.name}")
            for command in s.commands:
                print(f"        {' '.join(command)}")
        return 0
    tree = tree_hash()
    if args.skip_if_passed and (covered := passed(tier, tree)):
        print(f"PASS  the {covered} tier already passed for this working tree ({tree[:12]}): nothing to run")
        return 0
    lock = acquire_lock()
    if isinstance(lock, int):
        message = f"another check.py run (pid {lock}) is using this working tree"
        if args.skip_if_passed:
            print(f"SKIP  {message}: not started, so the two builds don't collide")
            return 0
        print(f"FAIL  {message}: wait for it to finish")
        return 1
    try:
        if args.verbose:
            for s in chosen:
                if s.stream:
                    s.commands = [[*command, "--verbose"] for command in s.commands]
        progress = Progress(tier, chosen, args.base, args.quiet)
        if not args.quiet:
            print(f"check.py {tier} tier: {len(chosen)} steps · started {clock(progress.started)} · ETA {progress.eta()}"
                  f" · `check.py --status` shows the state", flush=True)
        done: dict[str, Step] = {}
        runtimes = installed_runtimes()
        for s in chosen:
            run_step(s, done, runtimes, progress, args.verbose)
            done[s.name] = s
            progress.end(s)
        progress.finish()
        code = summary(chosen)
        if code == 0:
            record(tier, tree)
        return code
    finally:
        if lock is not None:
            release_lock(lock)


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
