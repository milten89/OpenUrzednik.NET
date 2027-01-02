# /// script
# requires-python = ">=3.12"
# ///
"""Run the Stryker.NET mutation shards and check them against their gates (ADR-0028).

Usage (from the repository root):
    uv run tests/Mutation/run.py <shard> [<shard> ...]    # locally
    python3 tests/Mutation/run.py <shard> [<shard> ...]   # CI
    uv run tests/Mutation/run.py --all
    uv run tests/Mutation/run.py --list
    uv run tests/Mutation/run.py --changed-since origin/develop --all      # only the shards the branch's changes affect
    uv run tests/Mutation/run.py --changed-since <commit> --list <shard>…  # print those shards instead of running them (CI)

Each shard (tests/Mutation/shards.json) runs `dotnet stryker` with its config into artifacts/mutation/<shard>, then this script reads
reports/mutation-report.json and fails the shard when:
  * Stryker exits non-zero, or no mutant was tested (Stryker exits 0 when it can't compute a score),
  * a strict glob matches no file of the report (a typo or a moved folder would turn its check off),
  * a mutant in a strict file survived or has no coverage, or
  * the mutation score is below the shard's `break` value.
It writes a markdown summary to artifacts/mutation/summary.md (CI copies it into the job summary).

With --changed-since <commit>, it keeps only the shards that the files changed between <commit> and HEAD (`git diff
<commit>...HEAD`, both sides of a rename) affect: the shard's project folder (its workdir), strict files and Stryker config, its
test projects' folders, what those projects compile or import from outside their folders (the files they name directly, not the
items of an imported file), and the tooling every shard uses (TOOLING). A changed C# file in a test project's subfolder selects a
shard with a test-case-filter only when the filter can run a test it can change: one in a namespace the file declares at the
merge-base or at HEAD, or in a namespace of the project whose files use one of those (transitively); it prints the files a shard's
filter ruled out. Any other file of a test project (its root folder's shared helpers, the project file, data, a deleted file, one
with no namespace or with a global using, an assembly or module attribute, a module initializer or an xUnit collection
definition), any test file of a project that imports one of its test namespaces globally, a filter-less shard and a filter shape
this script doesn't understand select as before. Polyfills, which no shard mutates, and a dependency the shard neither mutates nor
tests (Core under a provider, TestCommon, the other Directory.* files) don't count: the release and weekly runs cover them. A C#
file whose code didn't change (only comments, XML docs or whitespace) doesn't count either: Roslyn compares both versions
(.github/scripts/CodeChanges.cs; directives, inactive #if branches and Stryker comments count as code). If that comparison can't
run, every changed file counts. With no shard affected, it runs nothing and exits 0.
Output: locally, one line when a shard starts (shard 3/12 <name> · started · ETA · log) and one when it ends (its score and
counts), a line every two minutes while it runs, then the summary; Stryker's output goes to artifacts/mutation/<shard>/stryker.log.
The run's state is in artifacts/mutation/status.json (check.py --status shows it), each shard's last duration in
artifacts/mutation/durations.json (the ETA). In GitHub Actions, or with --verbose, Stryker's output streams in ::group:: blocks.
Exit codes: 0 every shard passed, 1 a gate failed, 2 a shard couldn't run or its report is missing.
"""

from __future__ import annotations

import functools
import json
import os
import posixpath
import re
import shutil
import subprocess
import sys
import tempfile
import time
from collections.abc import Callable
from dataclasses import dataclass, field
from pathlib import Path
from types import ModuleType
from xml.etree import ElementTree

ROOT = Path(__file__).resolve().parents[2]
SHARDS_FILE = ROOT / "tests" / "Mutation" / "shards.json"
OUTPUT_ROOT = ROOT / "artifacts" / "mutation"
STATUS_FILE = OUTPUT_ROOT / "status.json"
DURATIONS_FILE = OUTPUT_ROOT / "durations.json"

# A change to one of these affects every shard: the runner, the shard list, the workflow, the Stryker.NET version, and what every
# Stryker run builds and tests with (the SDK, the package versions, the test projects' shared settings and test platform).
TOOLING = [
    "tests/Mutation/run.py",
    "tests/Mutation/shards.json",
    ".github/workflows/mutation.yml",
    ".config/dotnet-tools.json",
    "global.json",
    "Directory.Packages.props",
    "tests/Directory.Build.props",
]

DETECTED = {"Killed", "Timeout"}
UNDETECTED = {"Survived", "NoCoverage"}

# Set to "true" for every Stryker run (this script's and scoped.py's). MSBuild reads environment variables as properties, so the
# builds Stryker starts see it, and tests/Directory.Build.props leaves Microsoft.Testing.Extensions.HangDump out of them: on Linux
# the extension resolves its pipe's socket path in TMPDIR at every start, and under the shard's own TMPDIR below that path passes the
# 103-byte limit, so every test app throws at startup (#586, .claude/skills/stryker/references/known-issues.md).
MUTATION_RUN_VARIABLE = "OPEN_URZEDNIK_MUTATION_RUN"


def stryker_env(temp: Path) -> dict[str, str]:
    """The environment of a Stryker run: its own temp folder, and MUTATION_RUN_VARIABLE.

    Stryker 5's MTP runner passes the active mutant through a fixed file in the temp folder (stryker-mutant-0.txt, sn#3818), so two
    runs sharing one temp folder corrupt each other's results: each run gets its own.
    """
    return {**os.environ, "TEMP": str(temp), "TMP": str(temp), "TMPDIR": str(temp), MUTATION_RUN_VARIABLE: "true"}


@dataclass
class Shard:
    name: str
    workdir: Path
    config: Path
    strict: list[str]
    break_at: float


@dataclass
class Result:
    shard: Shard
    counts: dict[str, int] = field(default_factory=dict)
    score: float | None = None
    strict_survivors: list[str] = field(default_factory=list)
    unmatched_strict: list[str] = field(default_factory=list)
    other_survivors: int = 0
    error: str | None = None

    @property
    def tested(self) -> int:
        return sum(self.counts.get(status, 0) for status in DETECTED | UNDETECTED)

    @property
    def passed(self) -> bool:
        return (
            self.error is None
            and self.tested > 0
            and not self.strict_survivors
            and not self.unmatched_strict
            and self.score is not None
            and self.score >= self.shard.break_at
        )


def glob_to_regex(pattern: str) -> re.Pattern[str]:
    """A repository-relative glob (`**` crosses directories, `*` and `?` don't) as an anchored regex."""
    out = []
    i = 0
    while i < len(pattern):
        if pattern.startswith("**/", i):
            out.append("(?:.*/)?")
            i += 3
        elif pattern.startswith("**", i):
            out.append(".*")
            i += 2
        elif pattern[i] == "*":
            out.append("[^/]*")
            i += 1
        elif pattern[i] == "?":
            out.append("[^/]")
            i += 1
        else:
            out.append(re.escape(pattern[i]))
            i += 1
    return re.compile("^" + "".join(out) + "$")


def load_shards() -> dict[str, Shard]:
    data = json.loads(SHARDS_FILE.read_text(encoding="utf-8"))
    return {
        name: Shard(
            name=name,
            workdir=ROOT / spec["workdir"],
            config=ROOT / spec["config"],
            strict=spec.get("strict", []),
            break_at=float(spec.get("break", 0)),
        )
        for name, spec in data["shards"].items()
    }


def relative(path: Path) -> str:
    return os.path.relpath(path.resolve(), ROOT).replace(os.sep, "/")


def project_globs(project: Path) -> list[str]:
    """The repository-relative globs of what a project takes from outside its folder: the files it compiles from there
    (`<Compile Include="../…">`) and the files it imports (`<Import Project="…">`, such as src/Http/Http.props)."""
    folder = relative(project.parent)
    globs = []
    for element in ElementTree.parse(project).iter():
        attribute = {"Compile": "Include", "Import": "Project"}.get(element.tag)
        for value in (element.get(attribute) or "").split(";") if attribute else []:
            value = value.strip().replace("$(MSBuildThisFileDirectory)", "").replace("\\", "/")
            if value:
                globs.append(posixpath.normpath(posixpath.join(folder, value)))
    return globs


def stryker_config(shard: Shard) -> dict:
    return json.loads(shard.config.read_text(encoding="utf-8"))["stryker-config"]


def inputs(shard: Shard) -> list[str]:
    """The globs of the files whose change always affects a shard: its project, strict files, config, and what the project
    compiles or imports from outside its folder."""
    config = stryker_config(shard)
    return [f"{relative(shard.workdir)}/**", *shard.strict, relative(shard.config), *project_globs(shard.workdir / config["project"])]


def test_inputs(shard: Shard) -> list[tuple[Path, list[str]]]:
    """Each test project of a shard with the globs of its files: its folder, and what it compiles or imports from outside it."""
    projects = [(shard.workdir / project).resolve() for project in stryker_config(shard).get("test-projects", [])]
    return [(project, [f"{relative(project.parent)}/**", *project_globs(project)]) for project in projects]


# A test-case-filter as our configs write it (VSTest syntax): `FullyQualifiedName~<namespace or class>.` and
# `FullyQualifiedName!~<namespace, class or start of a test's name>` clauses, joined by `&` into groups and the groups by `|`. `&` binds
# tighter than `|`, as in the parser of Stryker's MTP runner (TestCaseFilterExpression). Any other shape (parentheses, another property or
# operator, a `~` value without the final dot) runs every test as far as the selection is concerned.
FILTER_CLAUSE = re.compile(r"FullyQualifiedName(?:~(?P<include>(?:[A-Za-z_]\w*\.)+)|!~(?P<exclude>[A-Za-z_]\w*(?:\.[A-Za-z_]\w*)*\.?))")

# The groups joined by `|`, each a list of clauses joined by `&`: (excluding, value).
TestFilter = list[list[tuple[bool, str]]]


def parse_filter(text: str | None) -> TestFilter | None:
    """The shard's test-case-filter, or None when it runs every test or has a shape this script doesn't understand."""
    groups: TestFilter = []
    for group in (text or "").split("|"):
        matches = [FILTER_CLAUSE.fullmatch(clause.strip()) for clause in group.split("&")]
        clauses = [(match["include"] is None, match["include"] or match["exclude"]) for match in matches if match is not None]
        if len(clauses) < len(matches):
            return None
        groups.append(clauses)
    return groups


def may_run(test_filter: TestFilter, namespace: str, root: str) -> bool:
    """Whether the filter can keep a test in `namespace` or below it: one of its groups can, when none of the group's clauses rules
    out all of them. `~` is a substring match: an include clause counts as a prefix only when it starts with the test project's root
    namespace, otherwise it may match anywhere and keeps the test. An exclude clause rules the tests out only when the namespace
    itself starts with its value: one that names a class or some of its tests leaves the namespace's other tests."""
    prefix = namespace + "."

    def keeps(excluding: bool, value: str) -> bool:
        if excluding:
            return not prefix.startswith(value)
        return not value.startswith(root + ".") or prefix.startswith(value) or value.startswith(prefix)

    return any(all(keeps(excluding, value) for excluding, value in group) for group in test_filter)


NAMESPACE = re.compile(r"^[ \t]*namespace[ \t]+([A-Za-z_][\w.]*)\s*(?:[;{]|$)", re.MULTILINE)
# What lets a file reach tests of another namespace without naming it there: a global using, an assembly or module attribute, a
# module initializer, an xUnit collection definition (its fixture is shared by every test class of the collection, wherever it is).
GLOBAL_REACH = re.compile(r"\bglobal\s+using\b|\[\s*(?:assembly|module)\s*:|\bModuleInitializer\b|\bCollectionDefinition\b")
GLOBAL_USING = re.compile(r"\bglobal\s+using\s+(?:static\s+)?(?:\w+\s*=\s*)?(?:global::)?([\w.]+)")
USING_ITEM = re.compile(r"<Using\s+Include\s*=\s*\"([^\"]+)\"")


def read_text(path: Path) -> str | None:
    try:
        return path.read_text(encoding="utf-8-sig", errors="replace")
    except OSError:
        return None


@functools.cache
def folder_files(folder: Path) -> tuple[tuple[frozenset[str], str], ...]:
    """The declared namespaces and text of every C# file in a test project's folder (bin/ and obj/ left out), read once."""
    files = []
    for directory, subdirectories, names in os.walk(folder):
        subdirectories[:] = [name for name in subdirectories if name not in ("bin", "obj")]
        for name in names:
            text = read_text(Path(directory) / name) if name.endswith(".cs") else None
            if text is not None:
                files.append((frozenset(NAMESPACE.findall(text)), text))
    return tuple(files)


@functools.cache
def root_namespace(project: Path) -> str:
    return ElementTree.parse(project).findtext(".//RootNamespace") or project.stem


@functools.cache
def global_test_usings(project: Path) -> bool:
    """Whether the project imports one of its own test namespaces everywhere: a `global using` in one of its C# files, or a
    `<Using Include>` item in its project file or a Directory.Build.props above it. Then any file may use that namespace's types
    without naming it."""
    prefix = root_namespace(project) + "."
    names = [name for _, text in folder_files(project.parent) for name in GLOBAL_USING.findall(text)]
    folder = project.parent
    files = [project]
    while True:
        files.append(folder / "Directory.Build.props")
        if folder == ROOT or folder == folder.parent:
            break
        folder = folder.parent
    for file in files:
        names += USING_ITEM.findall(read_text(file) or "")
    return any(name.startswith(prefix) for name in names)


@functools.cache
def reference_patterns(namespace: str) -> tuple[re.Pattern[str], ...]:
    """How C# text may use a type of `namespace`: its full name (a using directive, a qualified name), or a qualified name that
    starts with one of its last segments (`Binary.Helper` from a sibling namespace)."""
    segments = namespace.split(".")
    return (re.compile(rf"(?<![\w]){re.escape(namespace)}(?![\w])"),
            *(re.compile(rf"(?<![\w.]){re.escape('.'.join(segments[i:]))}\s*[.;]") for i in range(1, len(segments))))


def references(text: str, namespace: str) -> bool:
    return any(pattern.search(text) for pattern in reference_patterns(namespace))


@functools.cache
def reached_namespaces(folder: Path, path: str, base: str | None) -> frozenset[str] | None:
    """The test namespaces whose tests a changed C# file of a test project can change: those it declares at the merge-base
    `base` and at HEAD (a namespace changed in place moves its tests), and every namespace of the project's files that use one
    of those (transitively). None when the file is deleted, declares no namespace, or reaches other namespaces without naming
    them (GLOBAL_REACH)."""
    texts = [git_show("HEAD", path)]
    if texts[0] is None:
        return None
    if base is not None:
        texts.append(git_show(base, path))
    reached: set[str] = set()
    for content in texts:
        text = content.decode("utf-8-sig", errors="replace") if content is not None else ""
        if GLOBAL_REACH.search(text):
            return None
        reached |= set(NAMESPACE.findall(text))
    if not reached:
        return None
    files = folder_files(folder)
    grown = True
    while grown:
        grown = False
        for namespaces, other in files:
            if not namespaces <= reached and any(references(other, namespace) for namespace in reached):
                reached |= namespaces
                grown = True
    return frozenset(reached)


def filter_runs(test_filter: TestFilter | None, project: Path, path: str, base: str | None = None) -> bool:
    """Whether a shard with this filter can run a test that a change to `path`, a file of the test project, changes. When in
    doubt, it can: no filter, a file other than C#, a file in the project's root folder (the shared helpers) or outside its
    folder (a linked file), a deleted file, a file with no namespace or one that reaches other namespaces without naming them,
    and a project that imports one of its test namespaces globally all count."""
    folder = relative(project.parent)
    if test_filter is None or not path.endswith(".cs") or not path.startswith(folder + "/") or "/" not in path[len(folder) + 1:]:
        return True
    if global_test_usings(project):
        return True
    reached = reached_namespaces(project.parent, path, base)
    if reached is None:
        return True
    root = root_namespace(project)
    return any(may_run(test_filter, namespace, root) for namespace in reached)


def changed_files(since: str) -> list[str]:
    """The files changed between `since` and HEAD (both sides of a rename), or an error when git can't tell."""
    completed = subprocess.run(
        ["git", "diff", "--name-only", "--no-renames", "-z", f"{since}...HEAD"],
        cwd=ROOT, capture_output=True, text=True, encoding="utf-8", check=False,
    )
    if completed.returncode != 0:
        raise ValueError(f"git diff {since}...HEAD failed: {completed.stderr.strip()}")
    # -z: paths as they are, never quoted (a non-ASCII name would be).
    return [path for path in completed.stdout.split("\0") if path]


CODE_CHANGES = ROOT / ".github" / "scripts" / "CodeChanges.cs"


def git_show(revision: str, path: str) -> bytes | None:
    """The file at `revision`, or None when it doesn't exist there."""
    completed = subprocess.run(["git", "show", f"{revision}:{path}"], cwd=ROOT, capture_output=True, check=False)
    return completed.stdout if completed.returncode == 0 else None


def code_changes(since: str, changed: list[str], deciding: set[str] | None = None) -> list[str]:
    """`changed` without the C# files whose code is the same on both sides (only comments, XML docs or whitespace changed).

    Only the files in `deciding` (all when None) are compared: the others don't change which shards run.
    """
    base = subprocess.run(["git", "merge-base", since, "HEAD"], cwd=ROOT, capture_output=True, text=True, check=False)
    if base.returncode != 0:
        return changed
    pairs: list[tuple[str, bytes, bytes]] = []
    for path in changed:
        if path.endswith(".cs") and (deciding is None or path in deciding):
            old, new = git_show(base.stdout.strip(), path), git_show("HEAD", path)
            if old is not None and new is not None:
                pairs.append((path, old, new))
    if not pairs:
        return changed
    with tempfile.TemporaryDirectory() as temp:
        arguments = []
        for index, (_, old, new) in enumerate(pairs):
            for side, content in (("old", old), ("new", new)):
                file = Path(temp) / f"{index}.{side}.cs"
                file.write_bytes(content)
                arguments.append(str(file))
        try:
            completed = subprocess.run(
                ["dotnet", "run", str(CODE_CHANGES), "--", *arguments],
                cwd=ROOT, capture_output=True, text=True, encoding="utf-8", errors="replace", check=False,
            )
        except OSError as error:
            completed = subprocess.CompletedProcess([], 1, "", str(error))
    if completed.returncode != 0:
        # A GitHub Actions annotation, so a broken comparison shows on the run instead of only in its log.
        prefix = "::warning::" if os.environ.get("GITHUB_ACTIONS") == "true" else "warning: "
        print(f"{prefix}can't compare the C# files' code ({CODE_CHANGES.name} exited {completed.returncode}), so every changed file "
              f"counts", file=sys.stderr)
        print((completed.stdout + completed.stderr).strip()[-2000:], file=sys.stderr)
        return changed
    # Whole lines only: the build's own output may contain numbers.
    indexes = {int(line) for line in completed.stdout.splitlines() if line.strip().isdigit()}
    differ = {pairs[index][0] for index in indexes if index < len(pairs)}
    unchanged = {path for path, _, _ in pairs} - differ
    if unchanged:
        print(f"Only comments or whitespace changed in: {', '.join(sorted(unchanged))}", file=sys.stderr)
    return [path for path in changed if path not in unchanged]


def affected(shard: Shard, changed: list[str], base: str | None = None, ruled_out: set[str] | None = None) -> bool:
    """Whether a change to `changed` affects the shard: a file of its own inputs or of the tooling, or a file of one of its test
    projects that can change a test its test-case-filter runs (`base`: the merge-base the change is compared with). The test
    files the filter rules out are added to `ruled_out` when the shard isn't affected."""
    regexes = [glob_to_regex(pattern) for pattern in TOOLING + inputs(shard)]
    if any(regex.match(path) for path in changed for regex in regexes):
        return True
    test_filter = parse_filter(stryker_config(shard).get("test-case-filter"))
    out = set()
    for project, globs in test_inputs(shard):
        test_regexes = [glob_to_regex(pattern) for pattern in globs]
        for path in changed:
            if any(regex.match(path) for regex in test_regexes):
                if filter_runs(test_filter, project, path, base):
                    return True
                out.add(path)
    if ruled_out is not None:
        ruled_out |= out
    return False


def merge_base(since: str) -> str | None:
    completed = subprocess.run(["git", "merge-base", since, "HEAD"], cwd=ROOT, capture_output=True, text=True, check=False)
    return completed.stdout.strip() if completed.returncode == 0 else None


def check_py() -> ModuleType:
    """.github/scripts/check.py, whose runner, log and JSON helpers this script shares (imported only to run shards: the edge
    tests' copies of this script list shards without it)."""
    import importlib.util

    spec = importlib.util.spec_from_file_location("check", ROOT / ".github" / "scripts" / "check.py")
    assert spec is not None and spec.loader is not None
    module = importlib.util.module_from_spec(spec)
    sys.modules["check"] = module
    spec.loader.exec_module(module)
    return module


def run_stryker(shard: Shard, output: Path, tools: ModuleType | None = None, heartbeat: Callable[[float], None] | None = None) -> int:
    """Runs Stryker on the shard: through check.py's runner into stryker.log when `tools` (check.py) is given, else streaming."""
    config = os.path.relpath(shard.config, shard.workdir)
    command = ["dotnet", "stryker", "--config-file", config, "--output", str(output)]
    temp = output / "tmp"
    temp.mkdir(parents=True, exist_ok=True)
    env = stryker_env(temp)
    if tools is not None:
        log = output / "stryker.log"
        log.unlink(missing_ok=True)
        try:
            return tools.run_logged(command, shard.workdir, log, env=env, heartbeat=heartbeat)
        except OSError as error:
            log.write_text(f"{command[0]}: {error}\n", encoding="utf-8")
            return 127
    print(f"::group::{shard.name}: {' '.join(command)} (in {shard.workdir.relative_to(ROOT).as_posix()})", flush=True)
    try:
        return subprocess.run(command, cwd=shard.workdir, env=env, check=False).returncode
    finally:
        print("::endgroup::", flush=True)


def check(shard: Shard, report_path: Path) -> Result:
    result = Result(shard)
    if not report_path.is_file():
        result.error = f"no report at {report_path.relative_to(ROOT).as_posix()}"
        return result

    report = json.loads(report_path.read_text(encoding="utf-8"))
    project_root = Path(report.get("projectRoot") or shard.workdir)
    strict = {pattern: glob_to_regex(pattern) for pattern in shard.strict}
    matched: set[str] = set()
    for file_name, file in report.get("files", {}).items():
        path = Path(file_name)
        absolute = path if path.is_absolute() else project_root / path
        relative = os.path.relpath(absolute.resolve(), ROOT).replace(os.sep, "/")
        hits = {pattern for pattern, regex in strict.items() if regex.match(relative)}
        matched |= hits
        is_strict = bool(hits)
        for mutant in file.get("mutants", []):
            status = mutant.get("status", "Unknown")
            result.counts[status] = result.counts.get(status, 0) + 1
            if status not in UNDETECTED:
                continue
            if is_strict:
                line = mutant.get("location", {}).get("start", {}).get("line", "?")
                replacement = " ".join(str(mutant.get("replacement", "")).split())
                result.strict_survivors.append(f"{relative}:{line} {status} {mutant.get('mutatorName', '?')}: `{replacement[:80]}`")
            else:
                result.other_survivors += 1

    result.unmatched_strict = [pattern for pattern in shard.strict if pattern not in matched]
    if result.tested:
        detected = sum(result.counts.get(status, 0) for status in DETECTED)
        result.score = 100.0 * detected / result.tested
    return result


def summary(results: list[Result]) -> str:
    lines = [
        "| Shard | Result | Score | Break | Killed | Timeout | Survived | No coverage | Strict survivors |",
        "|---|---|---|---|---|---|---|---|---|",
    ]
    for r in results:
        verdict = "✅ pass" if r.passed else "❌ fail"
        score = "—" if r.score is None else f"{r.score:.2f}%"
        lines.append(
            f"| {r.shard.name} | {verdict} | {score} | {r.shard.break_at:g}% | {r.counts.get('Killed', 0)} | {r.counts.get('Timeout', 0)} "
            f"| {r.counts.get('Survived', 0)} | {r.counts.get('NoCoverage', 0)} | {len(r.strict_survivors)} |"
        )
    for r in results:
        if r.error:
            lines += ["", f"**{r.shard.name}:** {r.error}"]
        elif r.tested == 0:
            lines += ["", f"**{r.shard.name}:** no mutant was tested (Stryker found no score)."]
        if r.unmatched_strict:
            lines += ["", f"**{r.shard.name}:** strict globs matching no mutated file: {', '.join(r.unmatched_strict)}"]
        if r.strict_survivors:
            lines += ["", f"**{r.shard.name}: undetected mutants in strict files**", ""]
            lines += [f"- {survivor}" for survivor in r.strict_survivors]
    return "\n".join(lines) + "\n"


def main(argv: list[str]) -> int:
    # The summary has emoji; a redirected stdout on Windows uses the ANSI code page (cp1250), which can't encode them.
    sys.stdout.reconfigure(encoding="utf-8")
    verbose = "--verbose" in argv or os.environ.get("GITHUB_ACTIONS") == "true"
    argv = [arg for arg in argv if arg != "--verbose"]
    shards = load_shards()
    since = None
    if argv[:1] == ["--changed-since"]:
        # An empty commit would diff HEAD with itself and select nothing.
        if len(argv) < 2 or not argv[1].strip() or argv[1].startswith("--"):
            print("--changed-since needs a commit.", file=sys.stderr)
            return 2
        since, argv = argv[1], argv[2:]
    if not argv or argv == ["--help"]:
        print(__doc__)
        return 2
    listing = argv[0] == "--list"
    if listing:
        argv = argv[1:] or ["--all"]
    names = list(shards) if argv == ["--all"] else argv
    unknown = [name for name in names if name not in shards]
    if unknown:
        print(f"Unknown shard(s): {', '.join(unknown)}. Known: {', '.join(shards)}", file=sys.stderr)
        return 2
    if since is not None:
        try:
            changed = changed_files(since)
        except ValueError as error:
            print(error, file=sys.stderr)
            return 2
        base = merge_base(since)
        requested = names
        names = [name for name in names if affected(shards[name], changed, base)]
        # Roslyn compares only the C# files that alone select one of these shards; a shard that a non-C# file, a new or deleted
        # file or a tooling change selects runs anyway.
        tooling = [glob_to_regex(pattern) for pattern in TOOLING]
        deciding = {path for path in changed if path.endswith(".cs")}
        if names and deciding and not any(regex.match(path) for path in changed for regex in tooling):
            changed = code_changes(since, changed, deciding)
            names = [name for name in names if affected(shards[name], changed, base)]
        for name in requested:
            ruled_out: set[str] = set()
            if name not in names and not affected(shards[name], changed, base, ruled_out) and ruled_out:
                print(f"{name}: its test-case-filter runs no test these files can change: {', '.join(sorted(ruled_out))}", file=sys.stderr)
    if listing:
        if names:
            print("\n".join(names))
        return 0
    if not names:
        print(f"No shard is affected by the changes since {since}.")
        return 0

    results = []
    tools = None if verbose else check_py()
    history = (tools.read_json(DURATIONS_FILE) if tools else None) or {}
    started = time.time()

    def eta(index: int, elapsed: float) -> str:
        """Now + the recorded durations of the shards from `index` on, less the current shard's elapsed time."""
        todo = names[index:]
        if any(name not in history for name in todo):
            return "unknown"
        return tools.clock(time.time() + max(sum(float(history[name]) for name in todo) - elapsed, 0.0))

    def status(index: int, shard_started: float | None, done: bool = False) -> None:
        tools.write_json(STATUS_FILE, {
            "pid": os.getpid(), "started": started, "total": len(names), "index": index + 1,
            "current": None if done else names[index], "current_started": shard_started,
            "eta": None if done else eta(index, time.time() - (shard_started or time.time())),
            "results": [{"shard": r.shard.name, "passed": r.passed, "score": r.score} for r in results],
        })

    for index, name in enumerate(names):
        shard = shards[name]
        output = OUTPUT_ROOT / name
        # A failed run must not leave an older report behind to be checked instead.
        shutil.rmtree(output / "reports", ignore_errors=True)
        shard_started = time.time()
        heartbeat = None
        if tools is not None:
            status(index, shard_started)
            number = f"shard {index + 1}/{len(names)}"
            print(f"{number} {name} · started {tools.clock(shard_started)} · ETA {eta(index, 0.0)} · log "
                  f"{tools.shown(output / 'stryker.log')}", flush=True)

            def heartbeat(elapsed: float, number: str = number, name: str = name, index: int = index) -> None:
                status(index, shard_started)
                print(f"      … {number} {name} running {tools.duration(elapsed)} · ETA {eta(index, elapsed)}", flush=True)

        exit_code = run_stryker(shard, output, tools, heartbeat)
        result = check(shard, output / "reports" / "mutation-report.json")
        if exit_code != 0:
            # No Stryker threshold is configured (the break check is ours), so a non-zero exit is always a failed run.
            result.error = f"dotnet stryker exited with {exit_code}"
        results.append(result)
        if tools is not None:
            took = time.time() - shard_started
            history[name] = round(took, 1)
            tools.write_json(DURATIONS_FILE, history)
            score = "no score" if result.score is None else f"{result.score:.2f}%"
            print(f"{number} {'PASS' if result.passed else 'FAIL'} {name} {score} (killed {result.counts.get('Killed', 0)}, "
                  f"timeout {result.counts.get('Timeout', 0)}, survived {result.counts.get('Survived', 0)}, no coverage "
                  f"{result.counts.get('NoCoverage', 0)}, strict survivors {len(result.strict_survivors)}) {tools.duration(took)}"
                  + (f": {result.error}" if result.error else ""), flush=True)
            if result.error:
                for line in tools.log_tail(output / "stryker.log"):
                    print(f"      | {line}", flush=True)
    if tools is not None:
        status(len(names) - 1, None, done=True)

    text = summary(results)
    OUTPUT_ROOT.mkdir(parents=True, exist_ok=True)
    (OUTPUT_ROOT / "summary.md").write_text(text, encoding="utf-8")
    print(text)

    if any(r.error or r.tested == 0 or r.unmatched_strict for r in results):
        return 2
    return 0 if all(r.passed for r in results) else 1


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
