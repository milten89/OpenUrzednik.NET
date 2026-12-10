# /// script
# requires-python = ">=3.12"
# ///
"""Run the local checks in one command, in three tiers, and print a pass/fail summary.

Usage (from anywhere in the repository):
    uv run .github/scripts/check.py --fast    # format, build and unit tests on net10.0: the inner loop
    uv run .github/scripts/check.py           # + package_guard.py, package validation (pack) and net8.0: before a PR
    uv run .github/scripts/check.py --full    # + net472 (Windows), the Native AOT smoke app, the edge tests (Linux, macOS)
                                              #   and the mutation shards the branch's committed changes affect
    uv run .github/scripts/check.py --list    # print the steps of the chosen tier and what each would do, run nothing
Options: --base <ref> is the branch the mutation shards are selected against (default origin/develop).

Tiers:
  --fast   build OpenUrzednik.slnx for net10.0 with TreatWarningsAsErrors, run its tests (the unit and architecture tests;
           explicit tests against real APIs don't run), then dotnet format --verify-no-changes.
  default  everything in --fast, plus package_guard.py, the agent-config checker (agent_config_check.py), the pack of
           OpenUrzednik.Packages.slnf (package validation, which builds every target, netstandard2.0 included) and build and
           tests for net8.0.
  --full   everything in the default tier, plus the net472 tests (Windows only, built per test project as CI does), the
           Native AOT publish and run of tests/OpenUrzednik.AotSmoke, tests/Scripts/edge-tests.sh (Linux or macOS; on Windows
           run it in WSL 2) and tests/Mutation/run.py --changed-since <base> --all (the shards the committed changes affect;
           with uncommitted changes, the summary says they weren't selected).

Every step runs even after another one fails, except a step that needs a failed step's output (the tests and the format check
need their build): that one is SKIP, with the reason. A step this OS can't run is SKIP, never PASS, and so are the tests of a
.NET target whose runtime isn't installed (`dotnet --list-runtimes`). CI runs its own jobs; this
script is for local runs only and changes no required check.
Exit codes: 0 no step failed (skipped ones don't count), 1 a step failed, 2 a usage error.
The environment variable CHECK_PY_PLATFORM (win32, linux, darwin) overrides the detected OS; the edge tests use it.
"""

from __future__ import annotations

import argparse
import os
import shutil
import subprocess
import sys
import time
from dataclasses import dataclass, field
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
TIERS = ("fast", "default", "full")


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
    commands = [["dotnet", "build", p.relative_to(ROOT).as_posix(), "--framework", "net472"] for p in projects]
    # dotnet test expands the glob itself, after the builds above have produced the modules.
    commands.append(["dotnet", "test", "--test-modules", "tests/*/bin/Debug/net472/OpenUrzednik.*Tests.exe"])
    return commands


def build_steps(base: str) -> list[Step]:
    py = sys.executable
    aot_binary = "artifacts/aot/OpenUrzednik.AotSmoke" + (".exe" if platform() == "win32" else "")
    return [
        Step("build net10.0", "fast", [["dotnet", "build", "OpenUrzednik.slnx", "--framework", "net10.0", "-p:TreatWarningsAsErrors=true"]]),
        Step("test net10.0", "fast", [["dotnet", "test", "OpenUrzednik.slnx", "--framework", "net10.0", "--no-build"]], needs="build net10.0", runtime="10"),
        Step("format", "fast", [["dotnet", "format", "OpenUrzednik.slnx", "--verify-no-changes"]], needs="build net10.0"),
        Step("package_guard", "default", [[py, "-I", ".github/scripts/package_guard.py"]]),
        # The checker needs PyYAML: uv provides it from the script's metadata; without uv, the python3 running this needs it.
        Step("agent config", "default", [[*(["uv", "run"] if shutil.which("uv") else [py, "-I"]), ".github/scripts/agent_config_check.py",
                                          "--root", ".", "--profile", "project", "--strict"]]),
        Step("pack (package validation)", "default", [["dotnet", "pack", "OpenUrzednik.Packages.slnf", "-c", "Release", "-p:TreatWarningsAsErrors=true", "--output", "artifacts/check-packages"]]),
        Step("build net8.0", "default", [["dotnet", "build", "OpenUrzednik.slnx", "--framework", "net8.0", "-p:TreatWarningsAsErrors=true"]]),
        Step("test net8.0", "default", [["dotnet", "test", "OpenUrzednik.slnx", "--framework", "net8.0", "--no-build"]], needs="build net8.0", runtime="8"),
        Step("test net472", "full", net472_commands(), only_on=("win32",), skip_reason=".NET Framework runs on Windows only (CI job test (net472))"),
        Step("aot smoke", "full", [
            ["dotnet", "publish", "tests/OpenUrzednik.AotSmoke/OpenUrzednik.AotSmoke.csproj", "-c", "Release", "--framework", "net10.0", "--output", "artifacts/aot"],
            [aot_binary],
        ]),
        Step("edge tests", "full", [["bash", "tests/Scripts/edge-tests.sh"]], only_on=("linux", "darwin"),
             skip_reason="needs Linux or macOS: run `bash tests/Scripts/edge-tests.sh` in WSL 2"),
        Step("mutation (changed shards)", "full", [[py, "-I", "tests/Mutation/run.py", "--changed-since", base, "--all"]], warn_if_dirty=True),
    ]


def select(steps: list[Step], tier: str) -> list[Step]:
    level = TIERS.index(tier)
    chosen = [s for s in steps if TIERS.index(s.tier) <= level]
    here = platform()
    for s in chosen:
        if s.only_on and here not in s.only_on:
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


def run_step(step: Step, done: dict[str, Step], runtimes: set[str] | None = None) -> None:
    if step.status == "SKIP":
        return
    if step.runtime and shutil.which("dotnet") is not None and step.runtime not in (runtimes if runtimes is not None else installed_runtimes()):
        step.status, step.detail = "SKIP", f"the .NET {step.runtime} runtime isn't installed (CI runs these tests)"
        return
    if step.needs and done.get(step.needs) and done[step.needs].status != "PASS":
        step.status, step.detail = "SKIP", f"needs a passing '{step.needs}'"
        return
    start = time.monotonic()
    for command in step.commands:
        tool = command[0]
        if tool != sys.executable and not tool.startswith("artifacts/") and shutil.which(tool) is None:
            step.status, step.detail = "FAIL", f"{tool} not found on PATH"
            break
        if tool.startswith("artifacts/"):
            command = [str(ROOT / tool), *command[1:]]
        print(f"\n=== {step.name}: {' '.join(command)}", flush=True)
        try:
            code = subprocess.run(command, cwd=ROOT).returncode
        except OSError as error:
            step.status, step.detail = "FAIL", f"{command[0]}: {error.strerror or error}"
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
    parser = argparse.ArgumentParser(description="Run the local checks of OpenUrzednik.NET in tiers.")
    tier = parser.add_mutually_exclusive_group()
    tier.add_argument("--fast", action="store_true", help="format, build and tests on net10.0")
    tier.add_argument("--full", action="store_true", help="every check that runs locally")
    parser.add_argument("--list", action="store_true", help="print the steps without running them")
    parser.add_argument("--base", default="origin/develop", help="ref the mutation shards are selected against")
    args = parser.parse_args(argv)
    if not args.base.strip():
        parser.error("--base needs a ref")
    chosen = select(build_steps(args.base), "fast" if args.fast else "full" if args.full else "default")
    if args.list:
        for s in chosen:
            print(f"SKIP  {s.name}  ({s.detail})" if s.status == "SKIP" else f"RUN   {s.name}")
            for command in s.commands:
                print(f"        {' '.join(command)}")
        return 0
    done: dict[str, Step] = {}
    runtimes = installed_runtimes()
    for s in chosen:
        run_step(s, done, runtimes)
        done[s.name] = s
    return summary(chosen)


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
