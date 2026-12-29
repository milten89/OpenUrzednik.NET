# /// script
# requires-python = ">=3.12"
# ///
"""A scoped Stryker.NET run: mutate only the given source files of a shard, one run at a time on this machine (#571).

Usage (from the repository root):
    uv run tests/Mutation/scoped.py --changed-since origin/develop    # every shard that mutates a C# file under src/ the branch changed
    uv run tests/Mutation/scoped.py <shard> <file> [<file> ...]         # one shard, the given repository-relative files

The `mutation-tester` agent runs this after the last review (/delegate); the full shards stay on CI (tests/Mutation/run.py).
A shard takes a file when the file is one of the shard's inputs (run.py's `inputs`: its project, strict files and what its project
compiles from outside its folder) and the `mutate` globs of the shard's Stryker config keep it. --changed-since takes the C# files
under src/ changed between the merge-base and HEAD (committed changes, as run.py), less those whose code didn't change (run.py's
Roslyn comparison). Each shard runs `dotnet stryker` from its workdir with its config and `-m **/<folder>/<file name>` for each
file (its own folder's name: Stryker matches a glob against the file's full path, so a same-named file in another folder of the
shard stays out, and linked shared source matches too; the config's `!` globs repeated, because a CLI `-m` replaces the config's
`mutate`), `-r json`, into
artifacts/mutation/scoped/<shard>; the report before it is kept as previous-mutation-report.json, for
`.claude/skills/stryker/references/mutants.py diff`. Stryker's output goes to stryker.log there.

One scoped run at a time on the machine: a run takes the lock `openurzednik-stryker/lock` in the git common directory, which every
worktree of the checkout shares (check.py's lock, `acquire_lock`), and waits while another live run holds it; a dead run's lock
is taken over. It also holds this worktree's own check.py lock for the whole run, so check.py doesn't start in the same worktree
(it fails, or skips with --skip-if-passed, and the done-gate sends the agent back to wait) instead of building into the folders
Stryker replaces assemblies in; a scoped run waits for a check.py run going there. A lock it can't take (no git, or the file
can't be created or removed after LOCK_TRIES pauses) stops the run before Stryker starts: it never runs unlocked. Two Stryker
runs side by side compete for the same cores.
--changed-since prints the range and HEAD it compared and the worktree, so a run from the wrong folder shows.
Output: per shard its counts and each undetected (Survived, NoCoverage) mutant as `file:line status mutator: replacement`.
Exit codes: 0 no undetected mutant (also when no shard takes a changed file), 1 an undetected mutant, 2 a run failed (Stryker
exited non-zero, no report, a RuntimeError), a file no named shard takes, a lock it can't take, or bad arguments.
"""

from __future__ import annotations

import dataclasses
import importlib.util
import os
import shutil
import subprocess
import sys
import time
from pathlib import Path, PurePosixPath
from types import ModuleType

ROOT = Path(__file__).resolve().parents[2]
OUTPUT_ROOT = ROOT / "artifacts" / "mutation" / "scoped"
LOCK_POLL_SECONDS = 2
LOCK_TRIES = 5  # attempts when the lock can't be created or removed (an OSError), before the run stops


def load(name: str, path: Path) -> ModuleType:
    """A repository script as a module (registered first: dataclasses look their module up in sys.modules)."""
    spec = importlib.util.spec_from_file_location(name, path)
    assert spec is not None and spec.loader is not None
    module = importlib.util.module_from_spec(spec)
    sys.modules[name] = module
    spec.loader.exec_module(module)
    return module


run = load("run", ROOT / "tests" / "Mutation" / "run.py")
tools = run.check_py()


def mutate_globs(shard) -> tuple[list[str], list[str]]:
    """The positive and negative (`!`, without it) `mutate` globs of the shard's Stryker config."""
    globs = run.stryker_config(shard).get("mutate") or ["**/*.cs"]
    return [g for g in globs if not g.startswith("!")], [g[1:] for g in globs if g.startswith("!")]


def takes(shard, path: str) -> bool:
    """Whether the shard mutates the repository-relative C# file `path`."""
    if not path.endswith(".cs"):
        return False
    included, excluded = mutate_globs(shard)

    def matches(globs: list[str]) -> bool:
        return any(run.glob_to_regex(glob).match(path) for glob in globs)

    return matches(run.inputs(shard)) and matches(included) and not matches(excluded)


def lock_folder() -> Path | None:
    """The lock's folder in the git common directory (shared by every worktree), or None outside git."""
    try:
        result = subprocess.run(["git", "rev-parse", "--git-common-dir"], capture_output=True, text=True, cwd=ROOT)
    except OSError:
        return None
    return ROOT / result.stdout.strip() / "openurzednik-stryker" if result.returncode == 0 and result.stdout.strip() else None


def take_lock(folder: Path | None, holder: str) -> Path | None:
    """Waits until no live run holds the lock in `folder`, then takes it; None when it can't be taken (the run must not start).
    `holder` names the other run in the waiting line."""
    if folder is None:
        print("can't take the lock: no git directory", file=sys.stderr)
        return None
    waiting_for, failures = None, 0
    while not isinstance(lock := tools.acquire_lock(folder), Path):
        if lock is None:  # an OSError (a full disk, no permission, a file another process keeps open)
            failures += 1
            if failures >= LOCK_TRIES:
                print(f"can't take the lock {tools.shown(folder / 'lock')} after {LOCK_TRIES} tries", file=sys.stderr)
                return None
        elif lock != waiting_for:
            print(f"waiting for {holder} of pid {lock}", flush=True)
            waiting_for = lock
        time.sleep(LOCK_POLL_SECONDS)
    return lock


def run_shard(shard, files: list[str]) -> tuple[object, float]:
    """Runs Stryker on the shard's `files`; the run.py Result (every file strict, so each undetected mutant is listed) and its time."""
    output = OUTPUT_ROOT / shard.name
    report = output / "reports" / "mutation-report.json"
    if report.is_file():
        output.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(report, output / "previous-mutation-report.json")
    shutil.rmtree(output / "reports", ignore_errors=True)  # a failed run must not leave the older report to be read
    temp = output / "tmp"
    temp.mkdir(parents=True, exist_ok=True)
    _, excluded = mutate_globs(shard)
    command = ["dotnet", "stryker", "--config-file", os.path.relpath(shard.config, shard.workdir), "--output", str(output),
               "-r", "json", "--verbosity", "warning", "--skip-version-check"]
    for glob in [f"**/{PurePosixPath(file).parent.name}/{PurePosixPath(file).name}" for file in files] + [f"!{glob}" for glob in excluded]:
        command += ["-m", glob]
    log = output / "stryker.log"
    log.unlink(missing_ok=True)
    # Each run gets its own TEMP, as in run.py (the MTP runner's mutant file, sn#3818).
    env = {**os.environ, "TEMP": str(temp), "TMP": str(temp), "TMPDIR": str(temp)}
    started = time.time()
    print(f"{shard.name} · {len(files)} file(s) · started {tools.clock(started)} · log {tools.shown(log)}", flush=True)

    def heartbeat(elapsed: float) -> None:
        print(f"      … {shard.name} running {tools.duration(elapsed)}", flush=True)

    try:
        code = tools.run_logged(command, shard.workdir, log, env=env, heartbeat=heartbeat)
    except OSError as error:
        log.write_text(f"{command[0]}: {error}\n", encoding="utf-8")
        code = 127
    result = run.check(dataclasses.replace(shard, strict=["**"]), report)
    if code != 0:
        result.error = f"dotnet stryker exited with {code}"
    elif result.error is None and result.counts.get("RuntimeError"):
        result.error = f"{result.counts['RuntimeError']} mutant(s) ended in a RuntimeError: the test run itself failed"
    return result, time.time() - started


def plan(shards: dict, argv: list[str]) -> dict[str, list[str]] | int:
    """The shards to run, each with its files; an exit code when the arguments are wrong."""
    if argv[:1] == ["--changed-since"]:
        if len(argv) != 2 or not argv[1].strip() or argv[1].startswith("--"):
            print("--changed-since needs one commit.", file=sys.stderr)
            return 2
        try:
            changed = [path for path in run.changed_files(argv[1]) if path.startswith("src/") and path.endswith(".cs")]
        except ValueError as error:
            print(error, file=sys.stderr)
            return 2
        base = run.merge_base(argv[1])
        head = subprocess.run(["git", "rev-parse", "--short", "HEAD"], capture_output=True, text=True, cwd=ROOT).stdout.strip()
        # Shown, so that "nothing to run" from the wrong folder or branch is visible.
        print(f"Compared {base[:12] if base else argv[1]}...HEAD ({head or '?'}) in {ROOT.as_posix()}: {len(changed)} changed C# file(s) under src/")
        existing = [path for path in changed if (ROOT / path).is_file()]  # a deleted file has nothing to mutate
        files = run.code_changes(argv[1], existing) if existing else []
        chosen = {name: [f for f in files if takes(shard, f)] for name, shard in shards.items()}
        return {name: files for name, files in chosen.items() if files}
    if len(argv) < 2 or argv[0].startswith("--"):
        print(__doc__)
        return 2
    name, files = argv[0], [file.replace("\\", "/") for file in argv[1:]]
    if name not in shards:
        print(f"Unknown shard: {name}. Known: {', '.join(shards)}", file=sys.stderr)
        return 2
    if foreign := [file for file in files if not takes(shards[name], file)]:
        print(f"{name} doesn't mutate: {', '.join(foreign)}", file=sys.stderr)
        return 2
    return {name: files}


def main(argv: list[str]) -> int:
    sys.stdout.reconfigure(encoding="utf-8")
    shards = run.load_shards()
    chosen = plan(shards, argv)
    if isinstance(chosen, int):
        return chosen
    if not chosen:
        print("No shard mutates a C# file under src/ that changed: nothing to run.")
        return 0
    # This worktree's check.py lock first: a check.py run (or the done-gate) here would build into the obj/ and bin/ folders Stryker
    # replaces assemblies in, so it waits for this run, and this run for it. Then the machine's lock: one scoped run at a time.
    worktree = take_lock(tools.passes_dir(), "the check.py or scoped run in this worktree")
    if worktree is None:
        return 2
    try:
        machine = take_lock(lock_folder(), "the scoped Stryker run")  # one at a time on this machine
        if machine is None:
            return 2
        try:
            results = [run_shard(shards[name], files) for name, files in chosen.items()]
        finally:
            tools.release_lock(machine)
    finally:
        tools.release_lock(worktree)
    code = 0
    for result, took in results:
        counts = ", ".join(f"{status} {result.counts.get(status, 0)}"
                           for status in ("Killed", "Timeout", "Survived", "NoCoverage", "CompileError", "Ignored"))
        print(f"{result.shard.name}: {counts} ({tools.duration(took)})")
        for mutant in result.strict_survivors:
            print(f"  {mutant}")
        if result.error:
            print(f"  FAIL {result.error}")
            for line in tools.log_tail(OUTPUT_ROOT / result.shard.name / "stryker.log"):
                print(f"      | {line}")
            code = 2
        elif result.strict_survivors:
            code = max(code, 1)
        elif result.tested == 0:
            print("  no mutant was tested: the files have none, or Stryker found no score")
    return code


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
