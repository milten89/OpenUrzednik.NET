# /// script
# requires-python = ">=3.12"
# dependencies = []
# ///
"""Fail when the README, the docs or an XML doc still name a public type or member that the branch removed from a PublicAPI.*.txt.

Usage (from anywhere in the repository):
    uv run .github/scripts/stale_names.py [--base origin/develop] [--root .]

A removed name is one that a PublicAPI.Shipped.txt or PublicAPI.Unshipped.txt of a package loses against the merge base of HEAD and
--base (the working tree counts, so uncommitted changes are checked too): a line deleted, or a `*REMOVED*` line added. A name
whose type or member is still declared in any PublicAPI file of the same package (a move from Unshipped to Shipped, a renamed
parameter, an overload) isn't removed. A removed type is looked for as a word (`WhiteListFlatFileFoo`), a removed member as
`Type.Member`, and alone when no package declares a member of that name. They are looked for in README*.md (the root's and the packages'), docs/**/*.md without docs/adr and docs/release-notes (the records
and the notes of a release are history), samples/**/*.md, and in the `///` lines of src/**/*.cs.
The message names the file, the line and the name: change the text to the new name (or remove it), as the PublicAPI diff shows.
Exit codes: 0 no stale name; 1 a stale name; 2 a usage error; 3 the merge base can't be found (a shallow clone without --base).
"""

from __future__ import annotations

import argparse
import re
import subprocess
import sys
from collections.abc import Iterable
from pathlib import Path

REMOVED = "*REMOVED*"
MODIFIERS = ("override ", "static ", "abstract ", "virtual ", "const ", "readonly ", "sealed ", "new ")
ACCESSOR = re.compile(r"\.(get|set|init|add|remove)$")
GENERIC = re.compile(r"<[^<>]*>")
HISTORY_FOLDERS = {"adr", "release-notes"}
SKIPPED_FOLDERS = {"bin", "obj", ".git", "node_modules", "artifacts"}


def git(root: Path, *args: str) -> subprocess.CompletedProcess[str]:
    return subprocess.run(["git", "-C", str(root), *args], capture_output=True, text=True, encoding="utf-8", check=False)


def names(line: str) -> tuple[str | None, str | None]:
    """The type name and the `Type.Member` of one PublicAPI line: a line without arguments and `->` declares a type."""
    text = line.strip()
    if not text or text.startswith("#"):
        return None, None
    if text.startswith(REMOVED):
        text = text[len(REMOVED):]
    while text.startswith(MODIFIERS):
        text = text.split(" ", 1)[1]
    is_type = "(" not in text and " -> " not in text and " = " not in text
    head = re.split(r"\(| -> | = ", text, maxsplit=1)[0].strip()
    head = GENERIC.sub("", head)
    if is_type:
        return head, None
    segments = ACCESSOR.sub("", head).split(".")
    if len(segments) < 2 or segments[-1] == segments[-2]:  # a constructor
        return None, None
    return None, ".".join(segments[-2:])


def package_of(path: str) -> str:
    parts = path.split("/")
    return "/".join(parts[:2])


def public_api_files(root: Path) -> list[str]:
    return sorted(p.relative_to(root).as_posix() for p in (root / "src").rglob("PublicAPI.*.txt") if not SKIPPED_FOLDERS & set(p.parts))


def current_names(root: Path, files: Iterable[str]) -> tuple[set[str], set[str]]:
    types: set[str] = set()
    members: set[str] = set()
    for file in files:
        for line in (root / file).read_text(encoding="utf-8-sig").splitlines():
            if line.startswith(REMOVED):
                continue
            type_name, member = names(line)
            if type_name:
                types.add(type_name)
            if member:
                members.add(member)
    return types, members


def removed_names(root: Path, base: str) -> tuple[dict[str, set[str]], dict[str, set[str]], set[str]]:
    """(removed types, removed members) of each package, and the `Type.Member` names still declared in any package."""
    merge_base = git(root, "merge-base", "HEAD", base)
    if merge_base.returncode != 0 or not merge_base.stdout.strip():
        print(f"stale_names: no merge base of HEAD and {base}: fetch it, or pass --base", file=sys.stderr)
        raise SystemExit(3)
    files = public_api_files(root)
    by_package: dict[str, list[str]] = {}
    for file in files:
        by_package.setdefault(package_of(file), []).append(file)
    types: dict[str, set[str]] = {}
    members: dict[str, set[str]] = {}
    for package, package_files in by_package.items():
        candidate_types: set[str] = set()
        candidate_members: set[str] = set()
        diff = git(root, "diff", "-U0", "--no-color", merge_base.stdout.strip(), "--", *package_files).stdout
        for line in diff.splitlines():
            if line.startswith(("+++", "---")) or line[:1] not in ("+", "-"):
                continue
            added, text = line[0] == "+", line[1:]
            if added != text.startswith(REMOVED):  # a deleted line, or a `*REMOVED*` line added
                continue
            type_name, member = names(text)
            if type_name:
                candidate_types.add(type_name)
            if member:
                candidate_members.add(member)
        types[package] = candidate_types
        members[package] = candidate_members
    # Still declared in any package (by its short name, so a move to another namespace counts): not removed.
    still_types, still_members = current_names(root, files)
    still_short = {name.split(".")[-1] for name in still_types}
    for package in by_package:
        types[package] = {name for name in types[package] if name.split(".")[-1] not in still_short}
        members[package] -= still_members
    return types, members, still_members


def scanned_files(root: Path) -> list[Path]:
    files = [p for p in root.glob("README*.md")]
    files += [p for p in (root / "src").rglob("README*.md")]
    # The ADRs and the release notes are history of what was decided and shipped: they name what was removed.
    files += [p for p in (root / "docs").rglob("*.md") if p.relative_to(root / "docs").parts[0] not in HISTORY_FOLDERS]
    files += [p for p in (root / "samples").rglob("*.md")]
    files += [p for p in (root / "src").rglob("*.cs")]
    return sorted(p for p in set(files) if not SKIPPED_FOLDERS & set(p.relative_to(root).parts))


def find_stale(root: Path, base: str) -> list[str]:
    removed_types, removed_members, still_members = removed_names(root, base)
    still_bare = {member.split(".")[-1] for member in still_members}
    patterns: list[tuple[re.Pattern[str], str, str]] = []
    for package in sorted(removed_types):
        for name in sorted(removed_types[package]):
            short = name.split(".")[-1]
            patterns.append((re.compile(rf"(?<![\w.]){re.escape(short)}(?!\w)"), short, package))
        for name in sorted(removed_members[package]):
            patterns.append((re.compile(rf"(?<!\w){re.escape(name)}(?!\w)"), name, package))
            bare = name.split(".")[-1]
            if bare not in still_bare:  # a renamed member (DeleteAsync -> DeleteDayAsync) is named alone in prose and crefs
                patterns.append((re.compile(rf"(?<![\w.]){re.escape(bare)}(?!\w)"), bare, package))
    if not patterns:
        return []
    problems = []
    for file in scanned_files(root):
        is_code = file.suffix == ".cs"
        for number, line in enumerate(file.read_text(encoding="utf-8-sig", errors="replace").splitlines(), 1):
            if is_code and not line.lstrip().startswith("///"):
                continue
            for pattern, name, package in patterns:
                if pattern.search(line):
                    where = file.relative_to(root).as_posix()
                    problems.append(f"{where}:{number}: `{name}` was removed from the public API of {package}: name what replaces it, "
                                    "or delete the sentence (stale_names.py)")
    return problems


def main(argv: list[str]) -> int:
    parser = argparse.ArgumentParser(description=__doc__.splitlines()[0])
    parser.add_argument("--base", default="origin/develop", help="the branch the change is measured against")
    parser.add_argument("--root", default=str(Path(__file__).resolve().parents[2]), help="the repository root")
    args = parser.parse_args(argv)
    root = Path(args.root).resolve()
    problems = find_stale(root, args.base)
    for problem in problems:
        print(problem)
    if problems:
        print(f"stale_names: {len(problems)} stale mention(s) of removed public API names")
        return 1
    print("stale_names: no removed public API name is mentioned in the docs")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
