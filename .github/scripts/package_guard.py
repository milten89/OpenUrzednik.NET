# /// script
# requires-python = ">=3.12"
# ///
"""Check the package-validation, signing, baseline, dependency-version and package-README rules that the build can't enforce
itself (ADR-0029, ADR-0005, ADR-0024, ADR-0009).

Usage (from anywhere in the repository):
    uv run .github/scripts/package_guard.py    # locally
    python3 .github/scripts/package_guard.py   # CI (build.yml, the net10.0 job)

It reads only the working tree, the git tags and version.json, never pull-request data, so it gives the same answer on a PR,
in the release workflow and locally. It fails when:
  * a CompatibilitySuppressions.xml entry isn't allowed: only CP0006 on a member of an interface that carries
    `[CallerOnlyInterface]` in its source under src/ (a caller-only interface, ADR-0029) as a baseline suppression, or any
    baseline suppression while version.json carries a major above the latest release's; a patch version
    (a hotfix) may not add a CP0006 entry that its release tag doesn't have, because a patch adds no public API;
  * package validation is off or weakened: src/Directory.Build.props must set EnablePackageValidation to true and the baseline
    version; no file may list a CPxxxx code in NoWarn/WarningsNotAsErrors or set an ApiCompat* property, a PackageValidation*
    property other than PackageValidationBaselineVersion, or DisablePackageBaselineValidation;
  * the strong-name key or its settings change: OpenUrzednik.snk, and the root Directory.Build.props' SignAssembly,
    AssemblyOriginatorKeyFile and PublicKey (no condition, no other file setting them, no DelaySign or PublicSign), or
    assemblyVersion.precision other than `major`;
  * PackageValidationBaselineVersion isn't the latest stable vX.Y.Z tag merged into HEAD, a project sets an empty baseline
    although that tag shipped it, or version.json is a prerelease that wasn't raised above that tag.
    A tag of the stable version being built (a re-run of a release) is skipped;
  * version.json is a stable version (a release, hotfix or backport branch) and a packable package's PublicAPI.Unshipped.txt
    still lists entries: a release moves them to PublicAPI.Shipped.txt (/prepare-release), and a patch adds no public API (ADR-0029);
  * a dependency version breaks .claude/rules/dependencies.md (ADR-0024): a `*.Abstractions` package a src/ project references
    isn't at X.0.0 for the oldest .NET target netX.0 of the root Directory.Build.props (every PackageVersion row of it in
    Directory.Packages.props), or at a later X.0.N patch whose row has an XML comment right above it naming the advisory it
    fixes (GHSA-... or CVE-...); Microsoft.Extensions.Http or Microsoft.Extensions.Options, while its row is on a later major,
    lacks a PackageVersion Update conditioned on that oldest target with version X.0.x; a package has two or more
    conditioned Include rows (Dependabot skips such packages); nuget.config doesn't <clear /> packageSources, has a source other
    than nuget.org, or doesn't map `*` to nuget.org and nothing to another source; Directory.Packages.props or nuget.config
    is missing;
  * a package README (src/*/README.md, src/*/README.pl.md) links into the repository with a relative link or through another
    ref than main (`.../blob/<ref>/`, `.../tree/<ref>/`): nuget.org shows the packed README, so its links are absolute
    https://github.com/milten89/OpenUrzednik.NET/blob/main/... URLs (.claude/rules/docs.md, ADR-0009);
  * a README.pl.md (the root one and each package's) links to a `#anchor` that the target file has no heading for: in a link
    to a tracked Markdown file of the repository (relative, or .../blob/main/...), or a same-file `#anchor`. Slugs follow
    GitHub's rules approximately: the heading text without inline-code marks (the code's text is kept as it is), emphasis
    marks and link targets, lower-cased, every character other than a letter, digit, space, `-` or `_` dropped, spaces
    turned into `-`, and `-1`, `-2`... for a repeated heading; `<a name>`/`id` anchors count too, and a percent-encoded
    anchor is decoded. Links inside fenced code blocks and inline code are ignored.
Exit codes: 0 every rule holds, 1 a rule is broken, 2 the repository can't be read (or its tags weren't fetched).
"""

from __future__ import annotations

import hashlib
import json
import re
import subprocess
import sys
import urllib.parse
import xml.etree.ElementTree as ET
from pathlib import Path

# The strong-name key pair is checked in on purpose and never changes (ADR-0005). Changing these values is a deliberate act.
SNK_SHA256 = "f75693b8f5562dfc81e19bd9ea8d87c91c460df819f5918b79320bccb255e1fb"
PUBLIC_KEY = (
    "002400000480000094000000060200000024000052534131000400000100010059140fccf92ca0de1fe0f857c7631caf9fac225b9b0525ff6dd9649013a5"
    "5396b09550fe8e0cb8a311c2d21e52541838e3ad45c559b80061fcc8a43f9a3fdb994ab86fa2e7b0b7864406bd7333e17b6e8a4d46f214903c6590587fe7"
    "c8b5df852b41ab3cbe99b11bcb3b36a2f5838c6eec705c976b9b5cb068d70700ea4598b8"
)
ROOT_PROPS = "Directory.Build.props"
SRC_PROPS = "src/Directory.Build.props"
# The root props sets exactly these, without a condition; no other file sets any signing property.
ROOT_SIGNING = {
    "SignAssembly": "true",
    "AssemblyOriginatorKeyFile": "$(MSBuildThisFileDirectory)OpenUrzednik.snk",
    "PublicKey": PUBLIC_KEY,
}
SIGNING_PROPERTIES = {*ROOT_SIGNING, "DelaySign", "PublicSign"}
PACKAGES_PROPS = "Directory.Packages.props"
NUGET_CONFIG = "nuget.config"
NUGET_ORG = "https://api.nuget.org/v3/index.json"
# The integration packages that take the latest patch of the major matching each target: a normal row for the newer targets
# and an override for the oldest .NET target (dependencies.md).
PER_TARGET_PACKAGES = ("Microsoft.Extensions.Http", "Microsoft.Extensions.Options")
REPO_URL = "https://github.com/milten89/OpenUrzednik.NET"
PACKAGE_README = re.compile(r"^src/[^/]+/README(\.pl)?\.md$")
SCHEME = re.compile(r"^[a-zA-Z][a-zA-Z0-9+.-]*:|^//")
DEPENDENCIES = "(.claude/rules/dependencies.md, ADR-0024)"
ADVISORY = re.compile(r"\bGHSA(-[0-9a-z]{4}){3}\b|\bCVE-\d{4}-\d{4,}\b", re.IGNORECASE)
# A CP0006 target: a member (M:, P: or E:) of a type, with the member's parameter list cut off where it has one.
INTERFACE_MEMBER = re.compile(r"^[MPE]:(?P<type>[\w.`]+)\.[^.(]+(\(.*\))?$")
# CallerOnlyInterfaceAttribute (src/Compatibility, ADR-0029) on an interface declaration, with other attribute lists and
# modifiers allowed between them. Line comments are removed first, so a commented-out mark doesn't count.
CALLER_ONLY_INTERFACE = re.compile(
    r"\[\s*(?:global::)?(?:OpenUrzednik\.)?CallerOnlyInterface(?:Attribute)?\s*(?:\(\s*\))?\s*\]\s*(?:\[[^\]]*\]\s*)*"
    r"(?:(?:public|internal|partial|unsafe)\s+)*interface\s+(?P<name>\w+)")
NAMESPACE = re.compile(r"^\s*namespace\s+(?P<name>[\w.]+)\s*[;{]", re.MULTILINE)
LINE_COMMENT = re.compile(r"//[^\n]*")
STABLE_TAG = re.compile(r"^v(\d+)\.(\d+)\.(\d+)$")
CP_CODE = re.compile(r"\bCP\d{4}\b")

Version = tuple[int, int, int]


class RepoError(Exception):
    pass


class Repo:
    def __init__(self, root: Path) -> None:
        self.root = root

    def git(self, *args: str, check: bool = True) -> subprocess.CompletedProcess[str]:
        return subprocess.run(["git", *args], cwd=self.root, capture_output=True, text=True, encoding="utf-8", check=check)

    def tracked(self) -> list[str]:
        return [path for path in self.git("ls-files", "-z").stdout.split("\0") if path]

    def read(self, path: str) -> str:
        try:
            return (self.root / path).read_text(encoding="utf-8-sig")
        except OSError as ex:
            raise RepoError(f"can't read {path}: {ex}") from ex

    def show(self, rev: str, path: str) -> str | None:
        result = self.git("show", f"{rev}:{path}", check=False)
        return result.stdout if result.returncode == 0 else None


def local(tag: str) -> str:
    return tag.rsplit("}", 1)[-1]


def parse_xml(text: str) -> ET.Element | None:
    try:
        return ET.fromstring(text)
    except ET.ParseError:
        return None


def text_of(element: ET.Element) -> str:
    return (element.text or "").strip()


def tag_name(version: Version) -> str:
    return "v{}.{}.{}".format(*version)


def dotted(version: Version) -> str:
    return "{}.{}.{}".format(*version)


def read_version(repo: Repo) -> tuple[str, Version, bool, str]:
    """version.json's raw version, its X.Y.Z, whether it's a stable release version, and assemblyVersion.precision."""
    data = json.loads(repo.read("version.json"))
    raw = str(data["version"])
    match = re.match(r"^(\d+)\.(\d+)\.(\d+)", raw)
    if not match:
        raise RepoError(f"version.json has no X.Y.Z version: {raw}")
    version = (int(match[1]), int(match[2]), int(match[3]))
    return raw, version, raw == dotted(version), str(data.get("assemblyVersion", {}).get("precision", ""))


def latest_release(repo: Repo, building: Version, stable: bool) -> Version | None:
    """The latest stable vX.Y.Z tag merged into HEAD. A tag of the stable version being built is skipped: a re-run of a release
    that already tagged. A prerelease never skips its tag, so a branch that has vX.Y.Z but still builds X.Y.Z-preview fails."""
    tags = []
    for name in repo.git("tag", "--merged", "HEAD").stdout.split():
        match = STABLE_TAG.match(name)
        if match:
            version = (int(match[1]), int(match[2]), int(match[3]))
            if not (stable and version == building):
                tags.append(version)
    return max(tags, default=None)


def suppression_key(element: ET.Element) -> tuple[str, ...]:
    return tuple((element.findtext(name) or "").strip() for name in ("DiagnosticId", "Target", "Left", "Right"))


def caller_only_interfaces(repo: Repo, files: list[str]) -> set[str]:
    """The full names of the interfaces marked [CallerOnlyInterface] in the tracked C# files under src/ (ADR-0029)."""
    marked: set[str] = set()
    for path in files:
        if not path.startswith("src/") or not path.endswith(".cs"):
            continue
        text = LINE_COMMENT.sub("", repo.read(path))
        namespace = NAMESPACE.search(text)
        prefix = namespace.group("name") + "." if namespace else ""
        marked.update(prefix + match.group("name") for match in CALLER_ONLY_INTERFACE.finditer(text))
    return marked


def caller_only_member(target: str, marked: set[str]) -> bool:
    match = INTERFACE_MEMBER.match(target)
    return match is not None and re.sub(r"`\d+$", "", match.group("type")) in marked


def check_suppressions(repo: Repo, files: list[str], building: Version, release: Version | None, errors: list[str]) -> None:
    new_major = release is None or building[0] > release[0]
    marked: set[str] | None = None
    for path in files:
        if not path.startswith("src/") or not path.endswith("CompatibilitySuppressions.xml"):
            continue
        root = parse_xml(repo.read(path))
        if root is None:
            errors.append(f"{path}: not valid XML.")
            continue
        at_tag: set[tuple[str, ...]] = set()
        if building[2] > 0 and release is not None:
            old = parse_xml(repo.show(tag_name(release), path) or "<Suppressions />")
            at_tag = {suppression_key(s) for s in old.iter() if local(s.tag) == "Suppression"} if old is not None else set()
        for suppression in (s for s in root.iter() if local(s.tag) == "Suppression"):
            diagnostic, target, *_ = suppression_key(suppression)
            baseline = (suppression.findtext("IsBaselineSuppression") or "").strip().lower() == "true"
            where = f"{path}: {diagnostic} {target}"
            if diagnostic == "CP0006" and baseline:
                marked = caller_only_interfaces(repo, files) if marked is None else marked
            if diagnostic == "CP0006" and baseline and caller_only_member(target, marked or set()):
                if building[2] > 0 and release is not None and suppression_key(suppression) not in at_tag:
                    errors.append(f"{where}: a patch version adds no public API, so no new CP0006 since "
                                  f"{tag_name(release)} (ADR-0029).")
                continue
            if baseline and new_major:
                continue
            errors.append(f"{where}: only CP0006 for a new member of an interface marked [CallerOnlyInterface] in its source "
                          "under src/, or baseline suppressions while version.json carries an unreleased major, may be "
                          "suppressed (ADR-0029).")


def conditioned(element: ET.Element, parents: dict[ET.Element, ET.Element]) -> bool:
    node: ET.Element | None = element
    while node is not None:
        if "Condition" in node.attrib:
            return True
        node = parents.get(node)
    return False


def check_msbuild(repo: Repo, files: list[str], release: Version | None, errors: list[str]) -> None:
    expected = dotted(release) if release else ""
    seen: dict[str, list[str]] = {}
    for path in files:
        if not path.endswith((".props", ".targets", ".csproj")):
            continue
        root = parse_xml(repo.read(path))
        if root is None:
            errors.append(f"{path}: not valid XML.")
            continue
        parents = {child: parent for parent in root.iter() for child in parent}
        for element in root.iter():
            name = local(element.tag)
            text = text_of(element)
            if path in (ROOT_PROPS, SRC_PROPS) and name in (*ROOT_SIGNING, "EnablePackageValidation",
                                                            "PackageValidationBaselineVersion"):
                seen.setdefault(f"{path}:{name}", []).append(text)
                if conditioned(element, parents):
                    errors.append(f"{path}: {name} has a Condition; it's set for every project and target.")
            if name in ("NoWarn", "WarningsNotAsErrors") and CP_CODE.search(text):
                errors.append(f"{path}: {name} lists a package-validation code ({text}); never suppress it (ADR-0029).")
            elif name.startswith("ApiCompat"):
                errors.append(f"{path}: {name} changes how package validation reports or suppresses (ADR-0029).")
            elif name.startswith("PackageValidation") and name != "PackageValidationBaselineVersion":
                errors.append(f"{path}: {name} changes package validation (ADR-0029).")
            elif name == "DisablePackageBaselineValidation":
                errors.append(f"{path}: {name} turns off the comparison with the latest release (ADR-0029).")
            elif name == "EnablePackageValidation" and path != SRC_PROPS:
                errors.append(f"{path}: EnablePackageValidation is set only in {SRC_PROPS} (ADR-0029).")
            elif name in SIGNING_PROPERTIES and (path != ROOT_PROPS or name not in ROOT_SIGNING):
                errors.append(f"{path}: {name}: only the root {ROOT_PROPS} sets SignAssembly, AssemblyOriginatorKeyFile "
                              "and PublicKey, and nothing sets DelaySign or PublicSign; never change the key (ADR-0005).")
            elif name == "PackageValidationBaselineVersion" and path != SRC_PROPS:
                check_override(repo, path, text, release, errors)

    def require(path: str, name: str, value: str, why: str) -> None:
        values = seen.get(f"{path}:{name}", [])
        if values != [value]:
            found = ", ".join(v or "empty" for v in values) or "missing"
            errors.append(f"{path}: {name} must be set once, to {value or 'empty'} ({found}); {why}")

    require(SRC_PROPS, "EnablePackageValidation", "true", "package validation stays on (ADR-0029).")
    require(SRC_PROPS, "PackageValidationBaselineVersion", expected,
            f"it names the latest release merged into HEAD ({tag_name(release) if release else 'none'}); the back-merge "
            "after a release, or a hotfix or backport branch, raises it (ADR-0029).")
    for name, value in ROOT_SIGNING.items():
        require(ROOT_PROPS, name, value, "never change the strong-name key or turn signing off (ADR-0005).")


def check_override(repo: Repo, path: str, text: str, release: Version | None, errors: list[str]) -> None:
    if not path.startswith("src/") or not path.endswith(".csproj"):
        errors.append(f"{path}: PackageValidationBaselineVersion is set only in {SRC_PROPS} and, empty, in the csproj of "
                      "a package not released yet.")
        return
    if text:
        errors.append(f"{path}: a project doesn't set its own baseline version; {SRC_PROPS} sets it for every package.")
        return
    if release is None:
        return
    shipped = repo.show(tag_name(release), path)
    if shipped is not None and not re.search(r"<IsPackable>\s*false\s*</IsPackable>", shipped, re.IGNORECASE):
        errors.append(f"{path}: an empty PackageValidationBaselineVersion is only for a package not released yet, but "
                      f"{tag_name(release)} shipped it; remove the override (in the back-merge, or on a hotfix or backport "
                      "branch made from that tag).")


def check_version(raw: str, building: Version, stable: bool, precision: str, release: Version | None,
                  errors: list[str]) -> None:
    if not stable and release is not None and release >= building:
        errors.append(f"version.json: {raw} isn't above {tag_name(release)}, which is merged into HEAD; the back-merge raises "
                      "it to the next minor (ADR-0008).")
    if precision != "major":
        errors.append(f"version.json: assemblyVersion.precision is '{precision}'; it stays 'major' (ADR-0005).")


def api_packable(repo: Repo, path: str, files: list[str]) -> bool:
    """Whether the project a PublicAPI file belongs to (its folder, or two up for PublicAPI/net/) is packable: one with
    IsPackable false ships nothing, so its entries stay unshipped through a release."""
    folder = path.rsplit("/", 1)[0].removesuffix("/PublicAPI/net")
    projects = [file for file in files if file.startswith(folder + "/") and file.endswith(".csproj") and "/" not in file[len(folder) + 1:]]
    return not any(re.search(r"<IsPackable>\s*false\s*</IsPackable>", repo.read(project), re.IGNORECASE) for project in projects)


def check_public_api(repo: Repo, files: list[str], stable: bool, errors: list[str]) -> None:
    if not stable:
        return
    for path in files:
        if path.startswith("src/") and path.endswith("/PublicAPI.Unshipped.txt") and api_packable(repo, path, files):
            listed = [line for line in repo.read(path).splitlines() if line.strip() and line.strip() != "#nullable enable"]
            if listed:
                errors.append(f"{path}: {len(listed)} unshipped API entr{'y' if len(listed) == 1 else 'ies'} on a stable version; "
                              "a release moves them to PublicAPI.Shipped.txt (ship_public_api.py, /prepare-release), and a "
                              "patch adds no public API (ADR-0029).")


def oldest_net_major(repo: Repo) -> int | None:
    """The major of the oldest .NET target (netX.0) in the root Directory.Build.props' TargetFrameworks."""
    root = parse_xml(repo.read(ROOT_PROPS))
    if root is None:
        return None
    majors = [int(match[1]) for element in root.iter() if local(element.tag) == "TargetFrameworks"
              for match in re.finditer(r"(?:^|;)\s*net(\d+)\.0\s*(?=;|$)", text_of(element))]
    return min(majors, default=None)


def src_package_references(repo: Repo, files: list[str]) -> set[str]:
    """The packages (lower-cased) that a tracked src/ project, props or targets file references."""
    names: set[str] = set()
    for path in files:
        if path.startswith("src/") and path.endswith((".csproj", ".props", ".targets")):
            root = parse_xml(repo.read(path))
            if root is not None:
                names.update(element.attrib["Include"].strip().lower() for element in root.iter()
                             if local(element.tag) == "PackageReference" and "Include" in element.attrib)
    return names


def check_dependency_versions(repo: Repo, files: list[str], errors: list[str]) -> None:
    if PACKAGES_PROPS not in files:
        errors.append(f"{PACKAGES_PROPS}: missing; every package version lives there (central package management) {DEPENDENCIES}.")
        return
    try:  # with its comments: a patched abstraction's row names its advisory in the comment above it
        root = ET.fromstring(repo.read(PACKAGES_PROPS), parser=ET.XMLParser(target=ET.TreeBuilder(insert_comments=True)))
    except ET.ParseError:
        errors.append(f"{PACKAGES_PROPS}: not valid XML.")
        return
    oldest = oldest_net_major(repo)
    if oldest is None:
        errors.append(f"{ROOT_PROPS}: TargetFrameworks has no netX.0, so the abstractions' version can't be checked {DEPENDENCIES}.")
        return
    parents = {child: parent for parent in root.iter() for child in parent}
    rows = [element for element in root.iter() if isinstance(element.tag, str) and local(element.tag) == "PackageVersion"]
    referenced = src_package_references(repo, files)

    def name_of(row: ET.Element) -> str:
        return (row.attrib.get("Include") or row.attrib.get("Update") or "").strip()

    def condition_of(row: ET.Element) -> str:
        found, node = [], row
        while node is not None:
            if "Condition" in node.attrib:
                found.append(node.attrib["Condition"])
            node = parents.get(node)
        return " and ".join(found)

    def advisory_above(row: ET.Element) -> bool:
        siblings = list(parents[row])
        index = siblings.index(row)
        above = siblings[index - 1] if index > 0 else None
        return above is not None and above.tag is ET.Comment and bool(ADVISORY.search(above.text or ""))

    for row in rows:
        name, version = name_of(row), row.attrib.get("Version", "").strip()
        if not name.lower().endswith(".abstractions") or name.lower() not in referenced or version == f"{oldest}.0.0":
            continue
        patch = re.fullmatch(rf"{oldest}\.0\.(\d+)", version)
        if patch and int(patch[1]) > 0 and advisory_above(row):
            continue  # raised by hand to the first fixed patch of a known vulnerability
        errors.append(f"{PACKAGES_PROPS}: {name} {version}: an abstraction a published library depends on stays at "
                      f"{oldest}.0.0, the first release of the oldest .NET target's major (net{oldest}.0); a later "
                      f"{oldest}.0.x patch only for a known vulnerability, with a comment above the row naming the advisory "
                      f"(GHSA-... or CVE-...), and a raise waits for the maintainer {DEPENDENCIES}.")

    includes: dict[str, list[ET.Element]] = {}
    for row in rows:
        if "Include" in row.attrib:
            includes.setdefault(name_of(row).lower(), []).append(row)
    for group in includes.values():
        conditioned_rows = [row for row in group if condition_of(row)]
        if len(conditioned_rows) > 1:
            errors.append(f"{PACKAGES_PROPS}: {name_of(group[0])} has {len(conditioned_rows)} conditioned Include rows, and "
                          "Dependabot skips such packages: keep one Include row and override a target with a conditioned "
                          f"Update row {DEPENDENCIES}.")

    oldest_target = re.compile(r"'\$\(TargetFramework\)'\s*==\s*'net" + str(oldest) + r"\.0'")
    for package in PER_TARGET_PACKAGES:
        majors = [int(match[1]) for row in includes.get(package.lower(), []) if not condition_of(row)
                  if (match := re.match(r"(\d+)\.", row.attrib.get("Version", "").strip()))]
        if not majors or max(majors) <= oldest:
            continue  # no row, or already on the oldest target's major: nothing to override
        versions = [row.attrib.get("Version", "").strip() for row in rows if "Update" in row.attrib
                    and name_of(row).lower() == package.lower() and oldest_target.search(condition_of(row))]
        if len(versions) != 1 or not re.fullmatch(rf"{oldest}\.0\.\d+", versions[0]):
            found = ", ".join(v or "empty" for v in versions) or "missing"
            errors.append(f"{PACKAGES_PROPS}: {package} needs one PackageVersion Update conditioned on "
                          f"'$(TargetFramework)' == 'net{oldest}.0' with version {oldest}.0.x ({found}), so an app on "
                          f"net{oldest}.0 stays on Microsoft.Extensions.* {oldest}.x {DEPENDENCIES}.")


def check_nuget_config(repo: Repo, files: list[str], errors: list[str]) -> None:
    why = "every package comes from nuget.org (.claude/rules/dependencies.md, #292)"
    path = next((file for file in files if file.lower() == NUGET_CONFIG), None)
    if path is None:
        errors.append(f"{NUGET_CONFIG}: missing at the repository root; {why}.")
        return
    root = parse_xml(repo.read(path))
    if root is None:
        errors.append(f"{path}: not valid XML.")
        return
    entries = [child for section in root if local(section.tag) == "packageSources" for child in section]
    if not any(local(child.tag) == "clear" for child in entries):
        errors.append(f"{path}: packageSources has no <clear />, so machine-level sources apply too; {why}.")
    added = [(child.attrib.get("key", ""), child.attrib.get("value", "")) for child in entries if local(child.tag) == "add"]
    if added != [("nuget.org", NUGET_ORG)]:
        listed = ", ".join(f"{key}={value}" for key, value in added) or "none"
        errors.append(f"{path}: packageSources lists {listed}; nuget.org ({NUGET_ORG}) is the only source; {why}.")
    mapped = [child for section in root if local(section.tag) == "packageSourceMapping" for child in section
              if local(child.tag) == "packageSource"]
    patterns = {(source.attrib.get("key", ""), package.attrib.get("pattern", "")) for source in mapped
                for package in source if local(package.tag) == "package"}
    if ("nuget.org", "*") not in patterns or any(source.attrib.get("key", "") != "nuget.org" for source in mapped):
        errors.append(f"{path}: packageSourceMapping must map `*` to nuget.org, and no other source; {why}.")


FENCE = re.compile(r"^\s{0,3}(```|~~~)")
INLINE_CODE = re.compile(r"(`+)(?:(?!\1).)+?\1")
LINK = re.compile(r"\[(?:[^\[\]]|\[[^\]]*\])*\]\(\s*<?([^)\s>]*)>?(?:\s+[\"'(][^)]*)?\)")
IMAGE = re.compile(r"!\[[^\[\]]*\]\(\s*<?([^)\s>]*)>?(?:\s+[\"'(][^)]*)?\)")
REFERENCE = re.compile(r"^\s{0,3}\[[^\]]+\]:\s*<?([^\s>]+)")
HEADING = re.compile(r"^\s{0,3}#{1,6}\s+(.*?)(?:\s+#+)?\s*$")
HTML_ANCHOR = re.compile(r"<a\s[^>]*\b(?:name|id)\s*=\s*[\"']([^\"']+)[\"']", re.IGNORECASE)


def markdown_lines(text: str) -> list[tuple[int, str]]:
    """The lines outside fenced code blocks, numbered from 1."""
    lines, fenced = [], False
    for number, line in enumerate(text.splitlines(), 1):
        if FENCE.match(line):
            fenced = not fenced
        elif not fenced:
            lines.append((number, line))
    return lines


def markdown_links(text: str) -> list[tuple[int, str]]:
    """The targets of inline links and images and of reference definitions, with their line numbers."""
    found: list[tuple[int, str]] = []
    for number, line in markdown_lines(text):
        line = INLINE_CODE.sub("", line)
        # An image inside a link's text ([![badge](image)](link)) is matched on its own too.
        for pattern in (LINK, IMAGE, REFERENCE):
            found.extend((number, match[1]) for match in pattern.finditer(line) if (number, match[1]) not in found)
    return found


def slug(heading: str) -> str:
    code: list[str] = []  # inline code keeps its text (`_camelCase` keeps its _): set aside, put back before the slug

    def aside(match: re.Match[str]) -> str:
        code.append(match[2])
        return f"\0{len(code) - 1}\0"

    text = re.sub(r"(`+)(.+?)\1", aside, heading)
    text = re.sub(r"!?\[([^\]]*)\]\([^)]*\)", r"\1", text)  # a link or image: its text
    text = re.sub(r"<[^>]+>", "", text).replace("`", "").replace("*", "")
    text = re.sub(r"(?<!\w)_+|_+(?!\w)", "", text)  # _emphasis_ marks, not the _ inside a word
    text = re.sub(r"\0(\d+)\0", lambda match: code[int(match[1])], text)
    return re.sub(r"[^\w\- ]", "", text.strip().lower()).replace(" ", "-")


def heading_anchors(text: str) -> set[str]:
    seen: dict[str, int] = {}
    found: set[str] = set()
    for _, line in markdown_lines(text):
        if match := HEADING.match(line):
            base = slug(match[1])
            found.add(f"{base}-{seen[base]}" if base in seen else base)
            seen[base] = seen.get(base, 0) + 1
        found.update(anchor[1] for anchor in HTML_ANCHOR.finditer(line))
    return found


def linked_path(source: str, target: str) -> str | None:
    """The repository path a link points to, without its #anchor: a relative link resolved from the source's folder, or a
    .../blob|tree/main/... URL of this repository. None for an anchor-only link, another host or scheme, or another ref."""
    target = target.split("#", 1)[0].split("?", 1)[0]
    if not target:
        return None
    prefix = REPO_URL.lower() + "/"
    if target.lower().startswith(prefix):
        match = re.match(r"(?:blob|tree)/main/(.+)$", target[len(prefix):])
        return match[1].rstrip("/") if match else None
    if SCHEME.match(target):
        return None
    parts = [] if target.startswith("/") else source.split("/")[:-1]
    for part in target.lstrip("/").split("/"):
        if part == "..":
            if parts:
                parts.pop()
        elif part not in ("", "."):
            parts.append(part)
    return "/".join(parts)


def check_readmes(repo: Repo, files: list[str], errors: list[str]) -> None:
    tracked = set(files)
    anchors: dict[str, set[str]] = {}
    for path in files:
        package = bool(PACKAGE_README.match(path))
        polish = path == "README.pl.md" or (package and path.endswith(".pl.md"))
        if not package and not polish:
            continue
        for line, target in markdown_links(repo.read(path)):
            where = f"{path}:{line}: {target}"
            if package and target.lower().startswith(REPO_URL.lower() + "/"):
                ref = re.match(r"(?:blob|tree)/([^/#?]+)", target[len(REPO_URL) + 1:])
                if ref and ref[1] != "main":
                    errors.append(f"{where}: links through '{ref[1]}'; a package README links into the repository through "
                                  "main, which holds the released docs (.claude/rules/docs.md, ADR-0009).")
            elif package and target and not target.startswith("#") and not SCHEME.match(target):
                errors.append(f"{where}: a relative link; nuget.org shows the packed README, so a package README links into "
                              f"the repository with {REPO_URL}/blob/main/... URLs (.claude/rules/docs.md, ADR-0009).")
            if not polish or "#" not in target:
                continue
            destination = path if target.startswith("#") else linked_path(path, target)
            if destination is None or not destination.lower().endswith(".md") or destination not in tracked:
                continue
            if destination not in anchors:
                anchors[destination] = heading_anchors(repo.read(destination))
            anchor = urllib.parse.unquote(target.split("#", 1)[1])
            if anchor not in anchors[destination]:
                errors.append(f"{where}: {destination} has no heading with the anchor #{anchor}; renaming or removing a "
                              "section updates the links to it in README.pl.md (.claude/rules/docs.md).")


def check_key(repo: Repo, errors: list[str]) -> None:
    snk = repo.root / "OpenUrzednik.snk"
    if not snk.is_file() or hashlib.sha256(snk.read_bytes()).hexdigest() != SNK_SHA256:
        errors.append("OpenUrzednik.snk: missing or changed; never change, replace or remove the key (ADR-0005).")


def main() -> int:
    try:
        top = subprocess.run(["git", "rev-parse", "--show-toplevel"], capture_output=True, text=True, encoding="utf-8",
                             check=True).stdout.strip()
        repo = Repo(Path(top))
        raw, building, stable, precision = read_version(repo)
        files = repo.tracked()
        release = latest_release(repo, building, stable)
        if release is None and re.search(r"<PackageValidationBaselineVersion>\s*\S", repo.read(SRC_PROPS)):
            raise RepoError("no vX.Y.Z tag is merged into HEAD, but src/Directory.Build.props names a baseline; "
                            "fetch the tags (git fetch --tags, or actions/checkout with fetch-depth: 0).")

        errors: list[str] = []
        check_suppressions(repo, files, building, release, errors)
        check_msbuild(repo, files, release, errors)
        check_version(raw, building, stable, precision, release, errors)
        check_public_api(repo, files, stable, errors)
        check_key(repo, errors)
        check_dependency_versions(repo, files, errors)
        check_nuget_config(repo, files, errors)
        check_readmes(repo, files, errors)
    except (RepoError, OSError, subprocess.CalledProcessError, KeyError, json.JSONDecodeError) as ex:
        print(f"package_guard: can't check the repository: {ex}", file=sys.stderr)
        return 2

    summary = f"version.json {raw}, latest release {tag_name(release) if release else 'none'}"
    if errors:
        print(f"Package guard: {len(errors)} problem(s) ({summary}):")
        for error in errors:
            print(f"  - {error}")
        return 1
    print(f"Package guard: OK ({summary}).")
    return 0


if __name__ == "__main__":
    sys.exit(main())
