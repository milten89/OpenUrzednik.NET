# /// script
# requires-python = ">=3.12"
# ///
"""Run CI's CodeQL analysis of the C# code locally and fail on any result that isn't suppressed (ADR-0030).

Usage (from anywhere in the repository; check.py --full runs it):
    uv run .github/scripts/codeql_local.py

What it does:
  1. Reads the codeql-action commit that .github/workflows/codeql.yml pins and that commit's src/defaults.json, whose
     bundleVersion names the CodeQL bundle CI uses; downloads that bundle once into the cache.
  2. Copies the working tree's files (tracked, and untracked but not ignored: what `git ls-files -co --exclude-standard`
     lists) to artifacts/codeql/src, so the database sees what a CI checkout would, without bin/, obj/ or artifacts/.
  3. Creates a C# database there without a build (build mode none, as CI) with .github/codeql/codeql-config.yml, the
     configuration CI uses: the security-and-quality suite, AlertSuppression.ql and the query filters.
  4. Analyzes it to artifacts/codeql/csharp.sarif and lists every result. A result is suppressed when a
     `// codeql[<query id>] <reason>` comment starts the line above it; any other result fails.

One run at a time in a working tree (#614): two runs would write the same artifacts/codeql folder at once and leave a database
the next run refuses. A run takes the lock `openurzednik-codeql/lock` in this worktree's git directory with check.py's lock
functions (`acquire_lock`), so it takes over a lock left by a run that died; a second run started while a live one holds it
exits 4 at once and touches nothing (the done-gate hook then sends the agent back to wait). A lock it can't take (no git, an
OSError, or check.py's LOCK_ATTEMPTS tries used up) fails the run (exit 1) before the analysis starts. It isn't check.py's own worktree lock: check.py --full runs this script
as a step while holding that one, and a CodeQL run builds nothing, so it can go on beside a check.py build. Under the lock the
database folder is removed before `database create`, so the folder a killed run left half-written doesn't fail the next run.

The cache holds the defaults.json per codeql-action commit, the extracted bundle per bundle version and the NuGet packages
the extractor restores; it is outside the repository: $CODEQL_LOCAL_CACHE, else %LOCALAPPDATA%\\OpenUrzednik\\codeql on
Windows, else $XDG_CACHE_HOME/openurzednik/codeql or ~/.cache/openurzednik/codeql. $CODEQL_LOCAL_CLI names a CodeQL
executable to use instead of the bundle (the bundle isn't downloaded then). $CODEQL_LOCAL_RAW_BASE and
$CODEQL_LOCAL_RELEASE_BASE replace https://raw.githubusercontent.com and https://github.com (the edge tests use them).

Exit codes: 0 no unsuppressed result, 1 an unsuppressed result or a failed step (a lock it can't take included), 2 a usage
error, 3 the bundle can't be downloaded because the network is unreachable (offline: no DNS, no route, a refused, reset or
timed-out connection) or this OS has no bundle: check.py shows the step as SKIP, and CI's CodeQL job still runs. Any other
download failure is exit 1: an HTTP error status (a missing asset is a 404), a TLS failure, a full disk or a cache folder that
can't be written. 4: another live run holds this worktree's lock, so this one didn't start.
"""

from __future__ import annotations

import errno
import http.client
import importlib.util
import json
import os
import platform as platform_module
import re
import shutil
import socket
import ssl
import subprocess
import sys
import tarfile
import tempfile
import time
import urllib.error
import urllib.request
from pathlib import Path
from types import ModuleType

ROOT = Path(__file__).resolve().parents[2]
WORKFLOW = ".github/workflows/codeql.yml"
CONFIG = ".github/codeql/codeql-config.yml"
OUTPUT = Path("artifacts") / "codeql"
LOCK_FOLDER = "openurzednik-codeql"  # in this worktree's git directory (`git rev-parse --git-path`)
SKIP = 3
LOCKED = 4
TIMEOUT = 60  # seconds without data before a download gives up


def log(message: str) -> None:
    print(f"codeql_local: {message}", flush=True)


def check_py() -> ModuleType:
    """check.py beside this script, whose lock functions this one shares (registered first: its dataclasses look the module up)."""
    spec = importlib.util.spec_from_file_location("check", Path(__file__).resolve().with_name("check.py"))
    assert spec is not None and spec.loader is not None
    module = importlib.util.module_from_spec(spec)
    sys.modules["check"] = module
    spec.loader.exec_module(module)
    return module


def lock_folder() -> Path | None:
    """The lock's folder in this worktree's git directory, or None outside git."""
    try:
        result = subprocess.run(["git", "rev-parse", "--git-path", LOCK_FOLDER], capture_output=True, text=True, cwd=ROOT)
    except OSError:
        return None
    return ROOT / result.stdout.strip() if result.returncode == 0 and result.stdout.strip() else None


def cache_dir() -> Path:
    if value := os.environ.get("CODEQL_LOCAL_CACHE"):
        return Path(value)
    if sys.platform == "win32" and (local := os.environ.get("LOCALAPPDATA")):
        return Path(local) / "OpenUrzednik" / "codeql"
    base = os.environ.get("XDG_CACHE_HOME") or str(Path.home() / ".cache")
    return Path(base) / "openurzednik" / "codeql"


def action_commit() -> str | None:
    """The 40-character commit of github/codeql-action/init that the CodeQL workflow pins."""
    try:
        text = (ROOT / WORKFLOW).read_text(encoding="utf-8")
    except OSError:
        return None
    match = re.search(r"github/codeql-action/init@([0-9a-f]{40})\b", text)
    return match[1] if match else None


def bundle_platform() -> str | None:
    machine = platform_module.machine().lower()
    if sys.platform == "win32":
        return "win64"
    if sys.platform.startswith("linux") and machine in ("x86_64", "amd64"):
        return "linux64"
    if sys.platform == "darwin":
        return "osx64"
    return None


class Unavailable(Exception):
    """The machine is offline or can't reach the host (the step is SKIP); every other failure is a RuntimeError (FAIL)."""


# OSErrors that mean the network can't be reached, not that the request or the local disk is wrong.
OFFLINE_ERRNOS = {errno.ENETUNREACH, errno.EHOSTUNREACH, errno.ENETDOWN, errno.EHOSTDOWN}


def offline(error: BaseException) -> bool:
    if isinstance(error, ssl.SSLError):  # an OSError too, but the host answered
        return False
    if isinstance(error, (socket.gaierror, ConnectionError, TimeoutError, http.client.IncompleteRead)):
        return True
    return isinstance(error, OSError) and error.errno in OFFLINE_ERRNOS


def discard(path: Path) -> None:
    """Removes a partial download; one that can't be removed is left (the error being reported says why)."""
    try:
        path.unlink(missing_ok=True)
    except OSError:
        pass


def download(url: str, target: Path) -> None:
    log(f"downloading {url}")
    temp = target.with_name(target.name + ".part")
    try:
        with urllib.request.urlopen(url, timeout=TIMEOUT) as response, open(temp, "wb") as file:
            shutil.copyfileobj(response, file, length=1 << 20)
    except urllib.error.HTTPError as error:  # the host answered with an error status: a missing asset, a server failure
        discard(temp)
        raise RuntimeError(f"{url}: HTTP {error.code} {error.reason}") from error
    except urllib.error.URLError as error:  # no answer: the reason says why
        discard(temp)
        if isinstance(error.reason, BaseException) and offline(error.reason):
            raise Unavailable(f"{url}: {error.reason}") from error
        raise RuntimeError(f"{url}: {error.reason}") from error
    except (OSError, http.client.HTTPException, ValueError) as error:
        # The transfer broke (offline), or the cache can't be written (a full disk, no permission), or the URL is malformed.
        discard(temp)
        if offline(error):
            raise Unavailable(f"{url}: {error}") from error
        raise RuntimeError(f"can't download {url} to {temp}: {error}") from error
    temp.replace(target)


def bundle_version(cache: Path, commit: str) -> str:
    defaults = cache / f"defaults-{commit}.json"
    if not defaults.is_file():
        cache.mkdir(parents=True, exist_ok=True)
        base = os.environ.get("CODEQL_LOCAL_RAW_BASE", "https://raw.githubusercontent.com").rstrip("/")
        download(f"{base}/github/codeql-action/{commit}/src/defaults.json", defaults)
    try:
        version = json.loads(defaults.read_text(encoding="utf-8"))["bundleVersion"]
    except (OSError, ValueError, KeyError, TypeError) as error:
        defaults.unlink(missing_ok=True)  # a damaged copy is fetched again next time
        raise RuntimeError(f"{defaults.name} has no bundleVersion: {error}") from error
    if not re.fullmatch(r"codeql-bundle-v[0-9][0-9A-Za-z.+-]*", str(version)):
        raise RuntimeError(f"unexpected bundleVersion {version!r} in {defaults.name}")
    return str(version)


def codeql_cli(cache: Path, commit: str) -> Path:
    if value := os.environ.get("CODEQL_LOCAL_CLI"):
        return Path(value)
    target = bundle_platform()
    if target is None:
        raise Unavailable(f"no CodeQL bundle for {sys.platform}/{platform_module.machine()}")
    version = bundle_version(cache, commit)
    home = cache / version / target
    executable = home / "codeql" / ("codeql.exe" if sys.platform == "win32" else "codeql")
    if executable.is_file():
        log(f"using the cached {version} ({home})")
        return executable
    home.mkdir(parents=True, exist_ok=True)
    base = os.environ.get("CODEQL_LOCAL_RELEASE_BASE", "https://github.com").rstrip("/")
    archive = home / f"codeql-bundle-{target}.tar.gz"
    download(f"{base}/github/codeql-action/releases/download/{version}/codeql-bundle-{target}.tar.gz", archive)
    log(f"extracting {archive.name}")
    staging = Path(tempfile.mkdtemp(prefix="extract-", dir=home))
    try:
        with tarfile.open(archive) as bundle:
            bundle.extractall(staging, filter="data")
        if not (staging / "codeql").is_dir():
            raise RuntimeError(f"{archive.name} has no codeql/ folder")
        shutil.rmtree(home / "codeql", ignore_errors=True)
        (staging / "codeql").replace(home / "codeql")
    except (tarfile.TarError, OSError) as error:
        raise RuntimeError(f"can't extract {archive.name}: {error}") from error
    finally:
        shutil.rmtree(staging, ignore_errors=True)
        archive.unlink(missing_ok=True)
    if not executable.is_file():
        raise RuntimeError(f"{executable} missing after extraction")
    return executable


def snapshot(source: Path) -> int:
    """Copies the files git would check out (tracked and untracked, not ignored) to source; returns how many."""
    listed = subprocess.run(["git", "ls-files", "-z", "-co", "--exclude-standard"], capture_output=True, cwd=ROOT)
    if listed.returncode != 0:
        raise RuntimeError(f"git ls-files failed: {listed.stderr.decode(errors='replace').strip()}")
    shutil.rmtree(source, ignore_errors=True)
    count = 0
    for name in filter(None, listed.stdout.decode("utf-8").split("\0")):
        origin = ROOT / name
        if not origin.is_file():  # deleted in the working tree, or a submodule
            continue
        destination = source / name
        destination.parent.mkdir(parents=True, exist_ok=True)
        shutil.copy2(origin, destination)
        count += 1
    return count


def run(command: list[str]) -> None:
    log("running " + " ".join(command))
    code = subprocess.run(command, cwd=ROOT).returncode
    if code != 0:
        raise RuntimeError(f"exit code {code}: {' '.join(command[:3])}")


def report(sarif: Path) -> int:
    """Prints the results; returns how many aren't suppressed."""
    try:
        runs = json.loads(sarif.read_text(encoding="utf-8")).get("runs", [])
    except (OSError, ValueError, AttributeError) as error:
        raise RuntimeError(f"can't read {sarif}: {error}") from error
    open_results, suppressed = [], 0
    for result in (r for run_ in runs for r in run_.get("results", [])):
        if result.get("suppressions"):
            suppressed += 1
            continue
        location = (result.get("locations") or [{}])[0].get("physicalLocation", {})
        path = location.get("artifactLocation", {}).get("uri", "?")
        line = location.get("region", {}).get("startLine", "?")
        message = result.get("message", {}).get("text", "").splitlines()[0:1]
        open_results.append(f"{path}:{line}  {result.get('ruleId', '?')}  {message[0] if message else ''}")
    for entry in sorted(open_results):
        print(f"  {entry}")
    log(f"{len(open_results)} unsuppressed, {suppressed} suppressed result(s)")
    if open_results:
        log("fix each one, or put `// codeql[<query id>] <reason>` on the line above it when the finding is wrong here")
    return len(open_results)


def main(argv: list[str]) -> int:
    if argv:
        print(__doc__)
        return 0 if argv in (["-h"], ["--help"]) else 2
    commit = action_commit()
    if commit is None:
        log(f"no pinned github/codeql-action/init@<sha> in {WORKFLOW}")
        return 1
    tools = check_py()
    folder = lock_folder()
    if folder is None:
        log("FAIL: can't take this worktree's CodeQL lock: no git directory")
        return 1
    lock = tools.acquire_lock(folder)
    if isinstance(lock, int):
        log(f"another codeql_local.py run (pid {lock}) is analyzing this working tree, so this one didn't start (the two would "
            f"overwrite each other's {OUTPUT.as_posix()}): wait for it to finish and read its result")
        return LOCKED
    if lock is None:
        log(f"FAIL: can't take the lock {tools.shown(folder / 'lock')} (a file in its folder's place, no permission, a full disk)")
        return 1
    try:
        return analyze(commit)
    finally:
        tools.release_lock(lock)


def analyze(commit: str) -> int:
    """Steps 1 to 4 of the module docstring, under this worktree's lock."""
    cache = cache_dir()
    output = ROOT / OUTPUT
    started = time.monotonic()
    try:
        cli = str(codeql_cli(cache, commit))
        prepared = time.monotonic()
        files = snapshot(output / "src")
        log(f"copied {files} files to {OUTPUT.as_posix()}/src")
        database = output / "csharp-db"
        if database.exists():
            # `database create --overwrite` refuses a folder that isn't a whole database ("… is not a recognized CodeQL database",
            # #614), as a run killed while creating it leaves.
            shutil.rmtree(database)
        dependencies = cache / "buildless-dependencies"
        dependencies.mkdir(parents=True, exist_ok=True)
        run([cli, "database", "create", str(database), "--overwrite", "--language=csharp", "--build-mode=none",
             f"--source-root={output / 'src'}", f"--codescanning-config={ROOT / CONFIG}",
             "-O", f"csharp.buildless_dependency_dir={dependencies}"])
        created = time.monotonic()
        sarif = output / "csharp.sarif"
        # No queries named: the ones of the configuration given to database create run.
        run([cli, "database", "analyze", str(database), "--format=sarif-latest", f"--output={sarif}", "--threads=0"])
        analyzed = time.monotonic()
        unsuppressed = report(sarif)
    except Unavailable as error:
        log(f"SKIP: the CodeQL bundle is unavailable ({error}); CI's CodeQL job still runs")
        return SKIP
    except (RuntimeError, OSError) as error:  # OSError: the cache or the output folder can't be created or written
        log(f"FAIL: {error}")
        return 1
    log(f"timings: bundle {prepared - started:.0f}s, database {created - prepared:.0f}s, analysis {analyzed - created:.0f}s")
    return 1 if unsuppressed else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
