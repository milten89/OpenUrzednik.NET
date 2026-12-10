# vendored from milten89/claude-config@ddd3433065ed1b6f0494ce61dd1cfd92b3d65875
# /// script
# requires-python = ">=3.12"
# dependencies = [
#     "pyyaml>=6.0.4",
# ]
# ///
"""Claude Code configuration checker.

Checks CLAUDE.md, rules, skills, agents, settings and memory files against the
Claude Code docs. Single file on purpose: it runs under `python -I` and can be
vendored into other repos (see --compare-vendored).

Usage: uv run check_config.py [--root DIR] [--profile personal|project]
       [--allowlist FILE] [--strict] [--compare-vendored FILE] [--list-rules]
"""

from __future__ import annotations

import argparse
import fnmatch
import json
import os
import re
import sys
import tomllib
from dataclasses import dataclass
from pathlib import Path
from urllib.parse import unquote

try:
    import yaml
except ImportError:  # pragma: no cover
    sys.stderr.write("check_config.py needs PyYAML: run it with `uv run check_config.py`\n")
    raise SystemExit(2)

SOURCES = {
    "memory": "https://code.claude.com/docs/en/memory",
    "bp": "https://code.claude.com/docs/en/best-practices",
    "skills": "https://code.claude.com/docs/en/skills",
    "skillbp": "https://platform.claude.com/docs/en/agents-and-tools/agent-skills/best-practices",
    "agents": "https://code.claude.com/docs/en/sub-agents",
    "settings": "https://code.claude.com/docs/en/settings",
    "perms": "https://code.claude.com/docs/en/permissions",
    "hooks": "https://code.claude.com/docs/en/hooks",
    "plugins": "https://code.claude.com/docs/en/plugin-marketplaces",
    "local": "~/.claude/CLAUDE.md and ~/.claude/README.md (personal policy)",
    "localconv": "local convention, not from Anthropic docs",
}

# rule id -> (severity, description, source key)
RULES: dict[str, tuple[str, str, str]] = {
    "claude-md-lines": ("WARN/ERROR", "CLAUDE.md, rules, AGENTS.md: WARN > 200 lines, ERROR > 4 MiB", "memory"),
    "claude-md-size": ("WARN", "subdirectory CLAUDE.md / path-scoped rule over 40 000 chars (only the start loads)", "memory"),
    "claude-md-emphasis": ("WARN", "IMPORTANT / YOU MUST / NEVER EVER / CRITICAL or >= 4 ALL-CAPS words in a row (two of them >= 5 letters)", "bp"),
    "claude-md-import": ("ERROR", "@./ @../ @~/ @/ or @*.md import target missing or chain deeper than 4 hops", "memory"),
    "rule-frontmatter": ("ERROR/WARN", "rules frontmatter: valid YAML, only `paths` (string or list), valid [] globs", "memory"),
    "claudeignore": ("WARN", ".claudeignore has no effect; use Read deny rules", "perms"),
    "skill-frontmatter-start": ("ERROR", "SKILL.md must start with a `---` YAML frontmatter block that parses", "skills"),
    "skill-name": ("ERROR/WARN", "name ^[a-z0-9-]{1,64}$ without anthropic/claude (ERROR); missing or != folder (WARN)", "skills"),
    "skill-description": ("ERROR/WARN", "<= 1024 chars (ERROR); missing, XML tags, +when_to_use > 1536, not third person (WARN)", "skillbp"),
    "skill-body-lines": ("WARN", "SKILL.md over 500 lines", "skillbp"),
    "skill-references-depth": ("ERROR/WARN", "relative link target missing (ERROR); reference links further .md (WARN)", "skillbp"),
    "skill-reference-toc": ("WARN", "reference .md over 100 lines without a table of contents", "skillbp"),
    "skill-backslash-paths": ("WARN", "relative backslash path (dir\\file.ext) outside inline code and PowerShell/cmd/text fences", "skillbp"),
    "skill-enums": ("ERROR", "effort/shell/context values, compatibility <= 500 chars", "skills"),
    "agent-required": ("ERROR", "agent frontmatter with name+description; name <= 256, no ':', no leading '-', unique", "agents"),
    "agent-enums": ("ERROR", "model/effort/permissionMode/color/memory values", "agents"),
    "settings-json": ("ERROR", "settings file is strict JSON object", "settings"),
    "settings-schema": ("WARN", "$schema missing", "settings"),
    "settings-deprecated": ("WARN/ERROR", "deprecated (WARN) or removed (ERROR) settings keys", "settings"),
    "perm-syntax": ("ERROR/WARN", "permission rule syntax", "perms"),
    "hook-events": ("WARN/ERROR", "unknown hook event (WARN), bad handler type (ERROR), matcher on an event without matcher support (WARN)", "hooks"),
    "settings-placeholder": ("WARN", "TODO/TBD/FIXME/<placeholder in settings strings (autoMode skipped)", "settings"),
    "mcp-json": ("ERROR", ".mcp.json is valid JSON", "settings"),
    "marketplace-autoupdate": ("ERROR", "every extraKnownMarketplaces entry has autoUpdate: false", "local"),
    "hook-python-isolated": ("ERROR/WARN", "python in hooks/statusLine uses -I (ERROR); command hooks set timeout (WARN)", "hooks"),
    "enabled-plugin-known": ("WARN", "enabledPlugins marketplace known; every marketplace has an enabled plugin", "plugins"),
    "third-party-skills": ("WARN", "skill with LICENSE / license key is listed in README.md", "local"),
    "memory-frontmatter": ("ERROR/WARN", "memory file frontmatter: name, description, type or metadata.type; name == file stem", "memory"),
    "memory-index": ("ERROR/WARN", "MEMORY.md present, links resolve, no orphans, <= 200 lines / 25 KB; <= 200 chars per line (local convention)", "memory"),
    "gitignore-allowlist": ("WARN", "allowlist-style .gitignore re-includes rules/agents/skills/hooks/checks", "local"),
    "allowlist-parse": ("ERROR", "allowlist file is valid TOML with [[allow]] tables", "local"),
    "allowlist-reason": ("ERROR", "allowlist entry has rule, path and a non-empty reason", "local"),
    "allowlist-stale": ("WARN", "allowlist entry matched no finding", "local"),
}

# Event headings of https://code.claude.com/docs/en/hooks (fetched 2026-12-09).
HOOK_EVENTS = {
    "SessionStart", "Setup", "InstructionsLoaded", "UserPromptSubmit", "UserPromptExpansion",
    "PreSkillShellCommand", "MessageDisplay", "PreToolUse", "PermissionRequest", "PostToolUse",
    "PostToolUseFailure", "PostToolBatch", "PermissionDenied", "Notification", "SubagentStart",
    "SubagentStop", "TaskCreated", "TaskCompleted", "Stop", "StopFailure", "TeammateIdle",
    "ConfigChange", "CwdChanged", "DirectoryAdded", "FileChanged", "WorktreeCreate",
    "WorktreeRemove", "PreCompact", "PostCompact", "PreModelSwitch", "PostModelSwitch",
    "SessionEnd", "Elicitation", "ElicitationResult",
}
HOOK_TYPES = {"command", "http", "mcp_tool", "prompt", "agent"}
# hooks docs, "Matcher patterns": events with "no matcher support" (a matcher is silently ignored).
NO_MATCHER_EVENTS = {
    "UserPromptSubmit", "PostToolBatch", "Stop", "TeammateIdle", "TaskCreated", "TaskCompleted",
    "WorktreeCreate", "WorktreeRemove", "MessageDisplay", "CwdChanged",
}
ON_DEMAND_CHAR_LIMIT = 40_000
EFFORTS = {"low", "medium", "high", "xhigh", "max"}
AGENT_MODELS = {"sonnet", "opus", "haiku", "fable", "inherit"}
PERMISSION_MODES = {"default", "acceptEdits", "auto", "dontAsk", "bypassPermissions", "plan", "manual"}
COLORS = {"red", "blue", "green", "yellow", "purple", "orange", "pink", "cyan"}
AGENT_MEMORY = {"user", "project", "local"}
MEMORY_TYPES = {"user", "feedback", "project", "reference"}
DEPRECATED_KEYS = {
    "includeCoAuthoredBy": "use `attribution`",
    "disableArtifact": "use `enableArtifact`",
    "keybindingFlavor": "deprecated",
}
REMOVED_KEYS = {"permissionExplainerEnabled", "taskOutputMaxChars", "teammateDefaultModel"}
SCHEMA_URL = "https://json.schemastore.org/claude-code-settings.json"
WALK_SKIP = {"node_modules", "bin", "obj", ".git"}
GITIGNORE_DIRS = ("rules", "agents", "skills", "hooks", "checks")
BACKSLASH_OK_FENCES = {"powershell", "ps1", "pwsh", "cmd", "text"}

MAX_IMPORT_HOPS = 4
FENCE_RE = re.compile(r"^\s{0,3}(`{3,}|~{3,})\s*([\w+.-]*)")
INLINE_CODE_RE = re.compile(r"(`+)(.+?)\1")
EMPHASIS_RE = re.compile(r"\b(IMPORTANT|YOU MUST|NEVER EVER|CRITICAL)\b")
CAPS_RUN_RE = re.compile(r"\b[A-Z]{3,}(?:\s+[A-Z]{3,}){3,}\b")
IMPORT_RE = re.compile(r"(?:^|(?<=\s))@([^\s]+)")
IMPORT_PREFIXES = ("./", "../", "~/", "/")
LINK_RE = re.compile(r"!?\[[^\]]*\]\(\s*<?([^)\s>]+)>?(?:\s+\"[^\"]*\")?\s*\)")
SCHEME_RE = re.compile(r"^[A-Za-z][A-Za-z0-9+.-]*:")
SKILL_NAME_RE = re.compile(r"^[a-z0-9-]{1,64}$")
XML_TAG_RE = re.compile(r"</?[A-Za-z][\w-]*(?:\s[^<>]*)?/?>")
THIRD_PERSON_RE = re.compile(r"\b(?:I can|I will|[Yy]ou can)\b")
# dir\file.ext, not preceded by a word char, `\` or `:` (so C:\x\y.exe and \\server\x.y are skipped)
BACKSLASH_PATH_RE = re.compile(r"(?<![\w\\:])\w[\w.-]*(?:\\[\w.-]+)+\.\w+")
TOC_HEADING_RE = re.compile(r"^#{1,6}\s*(?:table of contents|contents)\b", re.I)
TOC_LINK_RE = re.compile(r"^\s*(?:[-*+]|\d+\.)\s*\[[^\]]+\]\(#")
PERM_RE = re.compile(r"^[A-Za-z_*][\w*-]*(\(.*\))?$")  # tool part may glob: mcp__*, mcp__s__get_*, *
PLACEHOLDER_RE = re.compile(r"<placeholder|\bTODO\b|\bTBD\b|\bFIXME\b")
PYTHON_RE = re.compile(
    r"""(?:^|[\s"'/\\])python(?:3(?:\.\d+)?)?(?:\.exe)?["']?(?=\s|$)((?:\s+-[A-Za-z]+)*)""", re.I
)


@dataclass
class Finding:
    severity: str
    path: str
    line: int | None
    rule: str
    message: str
    allowed: str | None = None
    source: str | None = None  # SOURCES key overriding the rule's default

    def format(self) -> str:
        loc = f"{self.path}:{self.line}" if self.line else self.path
        if self.allowed is not None:
            return f"ALLOWED {loc} {self.rule}: {self.message} (reason: {self.allowed})"
        src = SOURCES[self.source or RULES[self.rule][2]]
        return f"{self.severity} {loc} {self.rule}: {self.message} ({src})"


# ---------------------------------------------------------------- helpers


def read_text(path: Path) -> str:
    text = path.read_text(encoding="utf-8", errors="replace")
    return text[1:] if text.startswith("﻿") else text


def scan_lines(lines: list[str]):
    """Yield (lineno, line, fence) where fence is None outside code fences, else the fence language."""
    fence = None
    lang = ""
    for i, line in enumerate(lines, 1):
        m = FENCE_RE.match(line)
        if fence is None:
            if m:
                fence, lang = m.group(1), m.group(2).lower()
            yield i, line, (lang if fence else None)
        else:
            if m and m.group(1)[0] == fence[0] and len(m.group(1)) >= len(fence) and not m.group(2):
                yield i, line, lang
                fence = None
                continue
            yield i, line, lang


def prose_lines(lines: list[str]):
    """Lines outside code fences with inline code blanked out."""
    for i, line, fence in scan_lines(lines):
        if fence is None:
            yield i, INLINE_CODE_RE.sub(lambda m: " " * len(m.group(0)), line)


@dataclass
class Frontmatter:
    present: bool
    data: dict | None = None
    error: str | None = None
    body_start: int = 1  # 1-based line number where the body starts


def parse_frontmatter(text: str) -> Frontmatter:
    lines = text.splitlines()
    if not lines or lines[0].strip() != "---":
        return Frontmatter(present=False)
    for j in range(1, len(lines)):
        if lines[j].strip() == "---":
            raw = "\n".join(lines[1:j])
            try:
                data = yaml.safe_load(raw)
            except yaml.YAMLError as e:
                mark = getattr(e, "problem_mark", None)
                where = f" at file line {mark.line + 2}, column {mark.column + 1}" if mark else ""
                return Frontmatter(True, None, f"invalid YAML: {str(e).splitlines()[0]}{where}", j + 2)
            if data is None:
                data = {}
            if not isinstance(data, dict):
                return Frontmatter(True, None, "frontmatter is not a YAML mapping", j + 2)
            return Frontmatter(True, data, None, j + 2)
    return Frontmatter(True, None, "frontmatter has no closing `---`", len(lines) + 1)


def md_links(lines: list[str]):
    """Yield (lineno, target) of relative markdown links outside code fences (anchor/query stripped)."""
    for i, line in prose_lines(lines):
        for m in LINK_RE.finditer(line):
            t = m.group(1)
            if SCHEME_RE.match(t) or t.startswith(("#", "/", "~")):
                continue
            t = unquote(t.split("#", 1)[0].split("?", 1)[0])
            if t:
                yield i, t


def json_line(text: str, value: str) -> int | None:
    needle = json.dumps(value, ensure_ascii=False)[1:-1]
    idx = text.find(needle)
    if idx < 0:
        needle = json.dumps(value)[1:-1]
        idx = text.find(needle)
    return text.count("\n", 0, idx) + 1 if idx >= 0 else None


def key_line(text: str, key: str) -> int | None:
    m = re.search(re.escape(json.dumps(key)) + r"\s*:", text)
    return text.count("\n", 0, m.start()) + 1 if m else json_line(text, key)


def strict_json(text: str):
    def bad_constant(c):
        raise ValueError(f"non-standard constant {c}")

    return json.loads(text, parse_constant=bad_constant)


def enum_ok(value, allowed) -> bool:
    """True if value is a string in allowed (lists/dicts are never valid and must not raise)."""
    return isinstance(value, str) and value in allowed


def is_link(p: Path) -> bool:
    try:
        return p.is_symlink() or p.is_junction()
    except OSError:
        return True


def bad_bracket(glob: str) -> bool:
    stripped = re.sub(r"\[!?(?:\][^\]]*|[^\]]+)\]", "", glob)
    return "[" in stripped


def is_personal_root(root: Path) -> bool:
    try:
        return root.resolve() == (Path.home() / ".claude").resolve()
    except OSError:
        return False


# ---------------------------------------------------------------- checker


class Checker:
    def __init__(self, root: Path, profile: str):
        self.root = root
        self.root_resolved = root.resolve()
        self.profile = profile
        self.findings: list[Finding] = []

    def rel(self, p: Path) -> str:
        try:
            r = os.path.relpath(p, self.root)
        except ValueError:  # other drive
            r = str(p)
        return r.replace(os.sep, "/").replace("\\", "/")

    def add(self, sev: str, path: Path, line: int | None, rule: str, msg: str, source: str | None = None) -> None:
        assert rule in RULES, rule
        self.findings.append(Finding(sev, self.rel(path), line, rule, msg, source=source))

    def escapes_root(self, p: Path) -> bool:
        """A symlink/junction whose target is outside the root: never followed."""
        if not is_link(p):
            return False
        try:
            return not p.resolve().is_relative_to(self.root_resolved)
        except OSError:
            return True

    def walk(self, base: Path, skip_dirs=frozenset()):
        """os.walk that skips links leaving the root and never revisits a directory (loop guard)."""
        if not base.is_dir() or self.escapes_root(base):
            return
        visited: set[Path] = set()
        for dirpath, dirnames, filenames in os.walk(base, followlinks=True):
            dp = Path(dirpath)
            real = dp.resolve()
            if real in visited:
                dirnames[:] = []
                continue
            visited.add(real)
            dirnames[:] = sorted(d for d in dirnames if d not in skip_dirs
                                 and not (dp.name == ".claude" and d == "worktrees")
                                 and not self.escapes_root(dp / d))
            for f in sorted(filenames):
                fp = dp / f
                if not self.escapes_root(fp):
                    yield fp

    def md_files_under(self, base: Path) -> list[Path]:
        return [p for p in self.walk(base) if p.suffix.lower() == ".md"]

    # ---- CLAUDE.md / rules ------------------------------------------------

    def check_md_size(self, path: Path) -> None:
        size = path.stat().st_size
        if size > 4 * 1024 * 1024:
            self.add("ERROR", path, None, "claude-md-lines", f"{size} bytes, over the 4 MiB limit")
            return
        n = len(read_text(path).splitlines())
        if n > 200:
            self.add("WARN", path, None, "claude-md-lines", f"{n} lines (target <= 200)")

    def check_emphasis(self, path: Path, lines: list[str]) -> None:
        for i, line in prose_lines(lines):
            m = EMPHASIS_RE.search(line)
            hit = m.group(0) if m else None
            if not hit:
                hit = next((r.group(0) for r in CAPS_RUN_RE.finditer(line)
                            if sum(len(w) >= 5 for w in r.group(0).split()) >= 2), None)
            if hit:
                self.add("WARN", path, i, "claude-md-emphasis", f"shouting emphasis `{hit}`")

    def check_on_demand_size(self, path: Path) -> None:
        n = len(read_text(path))
        if n > ON_DEMAND_CHAR_LIMIT:
            self.add("WARN", path, None, "claude-md-size",
                     f"{n} chars; on-demand files over {ON_DEMAND_CHAR_LIMIT} chars load only their start (200K context)")

    def check_imports(self, path: Path, depth: int = 0, seen: set | None = None) -> None:
        seen = seen if seen is not None else set()
        seen.add(path.resolve())
        try:
            lines = read_text(path).splitlines()
        except OSError:
            return
        for i, line in prose_lines(lines):
            for m in IMPORT_RE.finditer(line):
                token = m.group(1).rstrip(",;:)]}'\"!?").rstrip(".")
                if "@" in token or not (token.startswith(IMPORT_PREFIXES) or token.endswith(".md")):
                    continue
                if token.startswith("~/"):
                    target = Path.home() / token[2:]
                elif Path(token).is_absolute() or re.match(r"^[A-Za-z]:[\\/]", token):
                    target = Path(token)
                else:
                    target = path.parent / token
                if not target.exists():
                    self.add("ERROR", path, i, "claude-md-import", f"import target `@{token}` not found")
                    continue
                hop = depth + 1
                if hop > MAX_IMPORT_HOPS:
                    self.add("ERROR", path, i, "claude-md-import",
                             f"`@{token}` is import hop {hop}, deeper than {MAX_IMPORT_HOPS}")
                    continue
                if target.is_file() and target.resolve() not in seen:
                    self.check_imports(target, hop, seen)

    def check_claude_md(self, path: Path) -> None:
        self.check_md_size(path)
        lines = read_text(path).splitlines()
        self.check_emphasis(path, lines)
        self.check_imports(path)

    def check_rule_file(self, path: Path) -> None:
        self.check_claude_md(path)
        fm = parse_frontmatter(read_text(path))
        if not fm.present:
            return
        if fm.error:
            self.add("ERROR", path, 1, "rule-frontmatter", fm.error)
            return
        extra = sorted(set(fm.data) - {"paths"})
        if extra:
            self.add("WARN", path, 1, "rule-frontmatter", f"unsupported keys {extra}; only `paths` is read")
        paths = fm.data.get("paths")
        if paths is None:
            return
        globs = [paths] if isinstance(paths, str) else paths
        if not isinstance(globs, list) or not all(isinstance(g, str) for g in globs):
            self.add("WARN", path, 1, "rule-frontmatter", "`paths` must be a string or a list of strings")
            return
        for g in globs:
            if bad_bracket(g):
                self.add("WARN", path, 1, "rule-frontmatter", f"glob `{g}` has a `[` that is not a valid bracket expression")
        self.check_on_demand_size(path)  # path-scoped rules load on demand

    def check_claudeignore(self) -> None:
        p = self.root / ".claudeignore"
        if p.exists():
            self.add("WARN", p, None, "claudeignore", ".claudeignore is not read by Claude Code; use permissions.deny Read(...) rules")

    # ---- skills -----------------------------------------------------------

    def check_skill(self, skill_md: Path) -> None:
        skill_dir = skill_md.parent
        text = read_text(skill_md)
        lines = text.splitlines()
        if len(lines) > 500:
            self.add("WARN", skill_md, None, "skill-body-lines", f"{len(lines)} lines (target <= 500)")
        self.check_skill_links(skill_md, lines)
        for i, line, fence in scan_lines(lines):
            if fence in BACKSLASH_OK_FENCES:
                continue
            if fence is None:
                line = INLINE_CODE_RE.sub(lambda m: " " * len(m.group(0)), line)
            m = next((m for m in BACKSLASH_PATH_RE.finditer(line) if "\\_" not in m.group(0)), None)
            if m:
                self.add("WARN", skill_md, i, "skill-backslash-paths", f"backslash path `{m.group(0)}`; use forward slashes")

        if not lines or lines[0].strip() != "---":
            self.add("ERROR", skill_md, 1, "skill-frontmatter-start", "first line must be `---`")
            return
        fm = parse_frontmatter(text)
        if fm.error:
            self.add("ERROR", skill_md, 1, "skill-frontmatter-start", fm.error)
            return
        data = fm.data
        self.check_skill_name(skill_md, data, skill_dir.name)
        self.check_skill_description(skill_md, data)
        self.check_skill_enums(skill_md, data)

    def check_skill_name(self, path: Path, data: dict, folder: str) -> None:
        name = data.get("name")
        if name is None or name == "":
            self.add("WARN", path, 1, "skill-name", f"`name` missing (defaults to folder `{folder}`)", source="skills")
            return
        name = str(name)
        if not SKILL_NAME_RE.match(name):
            self.add("ERROR", path, 1, "skill-name", f"name `{name}` must match ^[a-z0-9-]{{1,64}}$", source="skillbp")
        if "anthropic" in name.lower() or "claude" in name.lower():
            self.add("ERROR", path, 1, "skill-name", f"name `{name}` contains a reserved word (anthropic/claude)", source="skillbp")
        if name != folder:
            self.add("WARN", path, 1, "skill-name", f"name `{name}` differs from folder `{folder}`", source="skills")

    def check_skill_description(self, path: Path, data: dict) -> None:
        desc = data.get("description")
        if not isinstance(desc, str) or not desc.strip():
            self.add("WARN", path, 1, "skill-description",
                     "`description` missing or empty (recommended; else the first body line is used)", source="skills")
            return
        if len(desc) > 1024:
            self.add("ERROR", path, 1, "skill-description", f"description is {len(desc)} chars (max 1024)")
        m = XML_TAG_RE.search(desc)
        if m:
            self.add("WARN", path, 1, "skill-description",
                     f"description contains XML tag `{m.group(0)}`: Claude Code escapes it, but it is rejected on API/claude.ai upload")
        wtu = data.get("when_to_use")
        total = len(desc) + (len(wtu) if isinstance(wtu, str) else 0)
        if total > 1536:
            self.add("WARN", path, 1, "skill-description", f"description + when_to_use is {total} chars (listing truncates at 1536)")
        m = THIRD_PERSON_RE.search(desc)
        if m:
            self.add("WARN", path, 1, "skill-description", f"write in third person, found `{m.group(0)}`")

    def check_skill_enums(self, path: Path, data: dict) -> None:
        checks = (("effort", EFFORTS), ("shell", {"bash", "powershell"}), ("context", {"fork"}))
        for key, allowed in checks:
            if key in data and not enum_ok(data[key], allowed):
                self.add("ERROR", path, 1, "skill-enums", f"`{key}: {data[key]}` not in {sorted(allowed)}")
        comp = data.get("compatibility")
        if comp is not None and (not isinstance(comp, str) or len(comp) > 500):
            self.add("ERROR", path, 1, "skill-enums", "`compatibility` must be a string of <= 500 chars")

    def check_skill_links(self, skill_md: Path, lines: list[str]) -> None:
        skill_dir = skill_md.parent.resolve()
        refs: list[Path] = []
        for i, t in md_links(lines):
            target = (skill_md.parent / t)
            if not target.exists():
                self.add("ERROR", skill_md, i, "skill-references-depth", f"link target `{t}` not found")
                continue
            r = target.resolve()
            if r.suffix.lower() == ".md" and r.is_file() and r.is_relative_to(skill_dir) and r != skill_md.resolve() and r not in refs:
                refs.append(r)
        for ref in refs:
            rlines = read_text(ref).splitlines()
            nested = []
            for i, t in md_links(rlines):
                target = ref.parent / t
                if not target.exists():
                    self.add("ERROR", ref, i, "skill-references-depth", f"link target `{t}` not found")
                    continue
                r = target.resolve()
                if r.suffix.lower() == ".md" and r.is_relative_to(skill_dir) and r not in (ref, skill_md.resolve()):
                    nested.append(t)
            if nested:
                self.add("WARN", ref, None, "skill-references-depth",
                         f"reference links further .md files {sorted(set(nested))}; keep references one level deep")
            if len(rlines) > 100:
                head = rlines[:30]
                if not any(TOC_HEADING_RE.match(h) or TOC_LINK_RE.match(h) for h in head):
                    self.add("WARN", ref, None, "skill-reference-toc", f"{len(rlines)} lines and no table of contents in the first 30 lines")

    # ---- agents -----------------------------------------------------------

    def check_agents(self, files: list[Path]) -> None:
        names: dict[str, Path] = {}
        for path in files:
            fm = parse_frontmatter(read_text(path))
            if not fm.present:
                self.add("ERROR", path, 1, "agent-required", "no YAML frontmatter")
                continue
            if fm.error:
                self.add("ERROR", path, 1, "agent-required", fm.error)
                continue
            d = fm.data
            name = d.get("name")
            if not isinstance(name, str) or not name.strip():
                self.add("ERROR", path, 1, "agent-required", "`name` missing")
            else:
                if len(name) > 256 or ":" in name or name.startswith("-"):
                    self.add("ERROR", path, 1, "agent-required", f"invalid name `{name[:60]}` (<= 256 chars, no ':', no leading '-')")
                if name in names:
                    self.add("ERROR", path, 1, "agent-required", f"duplicate agent name `{name}` (also in {self.rel(names[name])})")
                else:
                    names[name] = path
            desc = d.get("description")
            if not isinstance(desc, str) or not desc.strip():
                self.add("ERROR", path, 1, "agent-required", "`description` missing")
            self.check_agent_enums(path, d)

    def check_agent_enums(self, path: Path, d: dict) -> None:
        model = d.get("model")
        if model is not None and not (enum_ok(model, AGENT_MODELS) or (isinstance(model, str) and model.startswith("claude-"))):
            self.add("ERROR", path, 1, "agent-enums", f"`model: {model}` not in {sorted(AGENT_MODELS)} or claude-*")
        for key, allowed in (("effort", EFFORTS), ("permissionMode", PERMISSION_MODES),
                             ("color", COLORS), ("memory", AGENT_MEMORY)):
            if key in d and not enum_ok(d[key], allowed):
                self.add("ERROR", path, 1, "agent-enums", f"`{key}: {d[key]}` not in {sorted(allowed)}")

    # ---- settings ---------------------------------------------------------

    def load_json(self, path: Path, rule: str):
        try:
            text = path.read_bytes().decode("utf-8")
        except UnicodeDecodeError as e:
            self.add("ERROR", path, None, rule, f"not valid UTF-8 (byte {e.start})")
            return None, ""
        if text.startswith("﻿"):
            text = text[1:]
        try:
            data = strict_json(text)
        except json.JSONDecodeError as e:
            self.add("ERROR", path, e.lineno, rule, f"invalid JSON: {e.msg}")
            return None, text
        except ValueError as e:
            self.add("ERROR", path, None, rule, f"invalid JSON: {e}")
            return None, text
        if not isinstance(data, dict):
            self.add("ERROR", path, 1, rule, "top level must be a JSON object")
            return None, text
        return data, text

    def check_settings(self, path: Path, main: bool) -> dict | None:
        data, text = self.load_json(path, "settings-json")
        if data is None:
            return None
        if main and "$schema" not in data:
            self.add("WARN", path, 1, "settings-schema", f"`$schema` missing (use {SCHEMA_URL})")
        for key, hint in DEPRECATED_KEYS.items():
            if key in data:
                self.add("WARN", path, key_line(text, key), "settings-deprecated", f"`{key}` is deprecated: {hint}")
        for key in REMOVED_KEYS:
            if key in data:
                self.add("ERROR", path, key_line(text, key), "settings-deprecated", f"`{key}` was removed")
        self.check_permissions(path, text, data.get("permissions"))
        self.check_hooks(path, text, data.get("hooks"))
        self.check_placeholders(path, text, {k: v for k, v in data.items() if k != "autoMode"})
        return data

    def check_permissions(self, path: Path, text: str, perms) -> None:
        if not isinstance(perms, dict):
            return
        for kind in ("allow", "deny", "ask"):
            rules = perms.get(kind)
            if rules is None:
                continue
            if not isinstance(rules, list):
                self.add("ERROR", path, key_line(text, kind), "perm-syntax", f"permissions.{kind} must be a list")
                continue
            for r in rules:
                if not isinstance(r, str):
                    self.add("ERROR", path, None, "perm-syntax", f"permissions.{kind}: non-string rule {r!r}")
                    continue
                ln = json_line(text, r)
                if not PERM_RE.match(r):
                    self.add("ERROR", path, ln, "perm-syntax", f"`{r}` is not Tool or Tool(specifier)")
                    continue
                tool = r.split("(", 1)[0]
                if tool.startswith("mcp__") and "(" in r:
                    self.add("WARN", path, ln, "perm-syntax", f"`{r}`: MCP rules with (...) are skipped; use mcp__server or mcp__server__tool")
                if tool in ("Bash", "PowerShell"):
                    if re.search(r"[A-Za-z0-9]\*\)$", r):
                        self.add("WARN", path, ln, "perm-syntax", f"`{r}`: `*` glued to a word also matches longer commands; did you mean ` *`?")
                    if r.startswith(f"{tool}(command:"):
                        self.add("WARN", path, ln, "perm-syntax", f"`{r}`: `command:` is not a specifier prefix")
                if self.profile == "personal" and tool in ("Read", "Edit") and re.match(r"^(Read|Edit)\(/[^/]", r):
                    self.add("WARN", path, ln, "perm-syntax", f"`{r}`: a single leading / is relative to the settings file; use // (absolute) or ~/")

    def iter_hook_handlers(self, path: Path, text: str, hooks):
        """Yield (event, group, handler) and report structural problems."""
        if hooks is None:
            return
        if not isinstance(hooks, dict):
            self.add("ERROR", path, key_line(text, "hooks"), "hook-events", "`hooks` must be an object")
            return
        for event, groups in hooks.items():
            ln = key_line(text, event)
            if event not in HOOK_EVENTS:
                self.add("WARN", path, ln, "hook-events", f"unknown hook event `{event}` (list may lag; verify against hooks docs)")
            if not isinstance(groups, list):
                self.add("ERROR", path, ln, "hook-events", f"`{event}` must be a list of matcher groups")
                continue
            for g in groups:
                if not isinstance(g, dict) or not isinstance(g.get("hooks"), list):
                    self.add("ERROR", path, ln, "hook-events", f"`{event}`: matcher group needs a `hooks` list")
                    continue
                for h in g["hooks"]:
                    yield event, g, h

    def check_hooks(self, path: Path, text: str, hooks) -> None:
        flagged_matcher = set()
        for event, g, h in self.iter_hook_handlers(path, text, hooks):
            ln = key_line(text, event)
            if event in NO_MATCHER_EVENTS and g.get("matcher") and event not in flagged_matcher:
                flagged_matcher.add(event)
                self.add("WARN", path, ln, "hook-events", f"`{event}` has no matcher support; `matcher` is silently ignored")
            htype = h.get("type") if isinstance(h, dict) else None
            if htype not in HOOK_TYPES:
                self.add("ERROR", path, ln, "hook-events", f"`{event}` handler type `{htype}` not in {sorted(HOOK_TYPES)}")

    def check_placeholders(self, path: Path, text: str, node) -> None:
        if isinstance(node, dict):
            for v in node.values():
                self.check_placeholders(path, text, v)
        elif isinstance(node, list):
            for v in node:
                self.check_placeholders(path, text, v)
        elif isinstance(node, str):
            m = PLACEHOLDER_RE.search(node)
            if m:
                self.add("WARN", path, json_line(text, node), "settings-placeholder", f"placeholder text `{m.group(0)}` in `{node[:60]}`")

    # ---- personal ---------------------------------------------------------

    def check_personal_settings(self, path: Path, data: dict) -> None:
        text = read_text(path)
        markets = data.get("extraKnownMarketplaces") or {}
        if isinstance(markets, dict):
            for name, entry in markets.items():
                if not isinstance(entry, dict) or entry.get("autoUpdate") is not False:
                    self.add("ERROR", path, key_line(text, name), "marketplace-autoupdate", f"marketplace `{name}` lacks \"autoUpdate\": false")
        commands: list[tuple[str, str, bool]] = []  # (label, command, is_hook)
        for event, _g, h in self._quiet_handlers(data.get("hooks")):
            if isinstance(h, dict) and h.get("type") == "command":
                cmd = str(h.get("command", ""))
                args = h.get("args")
                if isinstance(args, list):  # exec form: command + args
                    cmd = " ".join([cmd] + [str(a) for a in args])
                commands.append((event, cmd, True))
                if "timeout" not in h:
                    self.add("WARN", path, json_line(text, str(h.get("command", ""))), "hook-python-isolated",
                             f"`{event}` command hook has no `timeout`")
        sl = data.get("statusLine")
        if isinstance(sl, dict) and isinstance(sl.get("command"), str):
            commands.append(("statusLine", sl["command"], False))
        for label, cmd, _ in commands:
            for m in PYTHON_RE.finditer(cmd):
                flags = m.group(1).split()
                if not any(f.startswith("-") and not f.startswith("--") and "I" in f for f in flags):
                    self.add("ERROR", path, json_line(text, cmd), "hook-python-isolated",
                             f"`{label}` runs python without -I: {cmd[:80]}")
                    break
        enabled = data.get("enabledPlugins") or {}
        if isinstance(enabled, dict) and isinstance(markets, dict):
            for key in enabled:
                if "@" not in key:
                    continue
                mk = key.rsplit("@", 1)[1]
                if mk not in markets and mk != "claude-plugins-official":
                    self.add("WARN", path, key_line(text, key), "enabled-plugin-known", f"plugin `{key}`: marketplace `{mk}` not in extraKnownMarketplaces")
            for mk in markets:
                if not any(k.rsplit("@", 1)[-1] == mk and v is True for k, v in enabled.items() if "@" in k):
                    self.add("WARN", path, key_line(text, mk), "enabled-plugin-known", f"marketplace `{mk}` has no enabled plugin")

    @staticmethod
    def _quiet_handlers(hooks):
        if not isinstance(hooks, dict):
            return
        for event, groups in hooks.items():
            if isinstance(groups, list):
                for g in groups:
                    if isinstance(g, dict) and isinstance(g.get("hooks"), list):
                        for h in g["hooks"]:
                            yield event, g, h

    def check_third_party_skills(self, skill_dirs: list[Path]) -> None:
        readme = self.root / "README.md"
        readme_text = read_text(readme) if readme.exists() else ""
        for d in skill_dirs:
            has_license = any(p.name.upper().startswith(("LICENSE", "LICENCE")) for p in d.iterdir() if p.is_file())
            fm = parse_frontmatter(read_text(d / "SKILL.md"))
            if fm.data and "license" in fm.data:
                has_license = True
            if has_license and d.name not in readme_text:
                self.add("WARN", d / "SKILL.md", None, "third-party-skills", f"third-party skill `{d.name}` is not listed in README.md")

    def check_memory_dir(self, mdir: Path) -> None:
        files = sorted(p for p in mdir.glob("*.md") if p.name != "MEMORY.md" and not self.escapes_root(p))
        for f in files:
            fm = parse_frontmatter(read_text(f))
            if not fm.present or fm.error:
                self.add("ERROR", f, 1, "memory-frontmatter", fm.error or "no YAML frontmatter")
                continue
            d = fm.data
            name = d.get("name")
            if not isinstance(name, str) or not name:
                self.add("ERROR", f, 1, "memory-frontmatter", "`name` missing")
            elif name != f.stem:
                self.add("WARN", f, 1, "memory-frontmatter", f"name `{name}` differs from file name `{f.stem}`")
            if not isinstance(d.get("description"), str) or not d["description"].strip():
                self.add("ERROR", f, 1, "memory-frontmatter", "`description` missing")
            meta = d.get("metadata")
            mtype = d.get("type")
            if mtype is None and isinstance(meta, dict):
                mtype = meta.get("type")
            if not enum_ok(mtype, MEMORY_TYPES):
                self.add("ERROR", f, 1, "memory-frontmatter",
                         f"`type` / `metadata.type` is {mtype!r}, expected one of {sorted(MEMORY_TYPES)}")
        index = mdir / "MEMORY.md"
        if not index.exists():
            if files:
                self.add("WARN", mdir, None, "memory-index", f"{len(files)} memory file(s) but no MEMORY.md index")
            return
        raw = index.read_bytes()
        lines = read_text(index).splitlines()
        if len(lines) > 200 or len(raw) > 25 * 1024:
            self.add("WARN", index, None, "memory-index", f"{len(lines)} lines / {len(raw)} bytes (loads only first 200 lines / 25 KB)")
        for i, line in enumerate(lines, 1):
            if len(line) > 200:
                self.add("WARN", index, i, "memory-index", f"index line is {len(line)} chars (keep <= 200)", source="localconv")
        linked = set()
        for i, t in md_links(lines):
            target = mdir / t
            if not target.exists():
                self.add("ERROR", index, i, "memory-index", f"dangling link `{t}`")
            else:
                linked.add(target.resolve())
        for f in files:
            if f.resolve() not in linked:
                self.add("WARN", f, None, "memory-index", "orphan: not linked from MEMORY.md")

    def check_gitignore(self) -> None:
        gi = self.root / ".gitignore"
        if not gi.exists():
            return
        lines = [l.strip() for l in read_text(gi).splitlines()]
        first = next((l for l in lines if l and not l.startswith("#")), None)
        if first != "/*":
            return
        for name in GITIGNORE_DIRS:
            if (self.root / name).is_dir() and not any(l in (f"!/{name}", f"!/{name}/") for l in lines):
                self.add("WARN", gi, None, "gitignore-allowlist", f"`{name}/` exists but is not re-included (`!/{name}/`)")

    # ---- profiles ---------------------------------------------------------

    def skill_dirs(self, base: Path) -> list[Path]:
        if not base.is_dir() or self.escapes_root(base):
            return []
        return sorted(d for d in base.iterdir() if d.is_dir() and d.name != "synced" and not self.escapes_root(d)
                      and (d / "SKILL.md").is_file() and not self.escapes_root(d / "SKILL.md"))

    def run(self) -> list[Finding]:
        r = self.root
        self.check_claudeignore()
        if self.profile == "personal":
            md_files = [r / "CLAUDE.md"]
            rules_dir, skills_base, agents_dir = r / "rules", r / "skills", r / "agents"
            settings = [(r / "settings.json", True), (r / "settings.local.json", False)]
        else:
            md_files = [r / "CLAUDE.md", r / "CLAUDE.local.md"] + self.nested_claude_md()
            rules_dir, skills_base, agents_dir = r / ".claude/rules", r / ".claude/skills", r / ".claude/agents"
            settings = [(r / ".claude/settings.json", True), (r / ".claude/settings.local.json", False)]
            if (r / "AGENTS.md").is_file():
                self.check_md_size(r / "AGENTS.md")
            mcp = r / ".mcp.json"
            if mcp.is_file():
                self.load_json(mcp, "mcp-json")
        seen = set()
        for f in md_files:
            if f.is_file() and not self.escapes_root(f) and f.resolve() not in seen:
                seen.add(f.resolve())
                self.check_claude_md(f)
                if self.profile == "project" and f.parent not in (r, r / ".claude"):
                    self.check_on_demand_size(f)  # subdirectory CLAUDE.md loads on demand
        for f in self.md_files_under(rules_dir):
            self.check_rule_file(f)
        skills = self.skill_dirs(skills_base)
        for d in skills:
            self.check_skill(d / "SKILL.md")
        if agents_dir.is_dir():
            self.check_agents(self.md_files_under(agents_dir))
        for path, main in settings:
            if path.is_file() and not self.escapes_root(path):
                data = self.check_settings(path, main)
                if data is not None and main and self.profile == "personal":
                    self.check_personal_settings(path, data)
        if self.profile == "personal":
            self.check_third_party_skills(skills)
            projects = r / "projects"
            if projects.is_dir() and not self.escapes_root(projects):
                for p in sorted(projects.iterdir()):
                    mdir = p / "memory"
                    if p.is_dir() and mdir.is_dir() and not self.escapes_root(p) and not self.escapes_root(mdir):
                        self.check_memory_dir(mdir)
            self.check_gitignore()
        return self.findings

    def nested_claude_md(self) -> list[Path]:
        return [p for p in self.walk(self.root, WALK_SKIP) if p.name in ("CLAUDE.md", "CLAUDE.local.md")]


# ---------------------------------------------------------------- allowlist


def apply_allowlist(findings: list[Finding], allow_path: Path | None, checker: Checker) -> list[Finding]:
    if allow_path is None or not allow_path.is_file():
        return findings
    text = read_text(allow_path)
    extra: list[Finding] = []

    def add(sev, line, rule, msg):
        extra.append(Finding(sev, checker.rel(allow_path), line, rule, msg))

    try:
        data = tomllib.loads(text)
    except tomllib.TOMLDecodeError as e:
        add("ERROR", None, "allowlist-parse", f"invalid TOML: {e}")
        return findings + extra
    entries = data.get("allow", [])
    if not isinstance(entries, list):
        add("ERROR", None, "allowlist-parse", "`allow` must be an array of tables ([[allow]])")
        return findings + extra
    lines = [i for i, l in enumerate(text.splitlines(), 1) if re.match(r"^\s*\[\[allow\]\]", l)]
    valid = []
    for n, e in enumerate(entries):
        line = lines[n] if n < len(lines) else None
        if not isinstance(e, dict):
            add("ERROR", line, "allowlist-parse", "entry is not a table")
            continue
        rule, path, reason = e.get("rule"), e.get("path"), e.get("reason")
        if not isinstance(rule, str) or not isinstance(path, str) or not rule or not path:
            add("ERROR", line, "allowlist-reason", "entry needs `rule` and `path`")
            continue
        if not isinstance(reason, str) or not reason.strip():
            add("ERROR", line, "allowlist-reason", f"entry {rule} {path} has no reason (not applied)")
            continue
        if rule not in RULES:
            add("ERROR", line, "allowlist-reason", f"unknown rule id `{rule}`")
            continue
        valid.append({"rule": rule, "path": path, "reason": reason.strip(), "line": line, "used": False})
    for f in findings:
        for e in valid:
            if f.rule == e["rule"] and fnmatch.fnmatchcase(f.path, e["path"]):
                f.allowed = e["reason"]
                e["used"] = True
                break
    for e in valid:
        if not e["used"]:
            add("WARN", e["line"], "allowlist-stale", f"entry {e['rule']} {e['path']} matched nothing")
    return findings + extra


# ---------------------------------------------------------------- CLI


def compare_vendored(vendored: Path) -> int:
    own = Path(__file__).resolve().read_text(encoding="utf-8").replace("\r\n", "\n")
    try:
        other = vendored.read_text(encoding="utf-8").replace("\r\n", "\n")
    except FileNotFoundError:
        print(f"vendored file not found: {vendored}", file=sys.stderr)
        return 2
    except (OSError, UnicodeDecodeError) as e:
        print(f"cannot read vendored file {vendored}: {e}", file=sys.stderr)
        return 2
    if other.startswith("﻿"):
        other = other[1:]
    if other.startswith("# vendored from"):
        other = other.split("\n", 1)[1] if "\n" in other else ""
    if own == other:
        print(f"same: {vendored}")
        return 0
    print(f"different: {vendored}")
    return 1


def check(root: Path, profile: str, allowlist: Path | None) -> list[Finding]:
    c = Checker(root, profile)
    findings = c.run()
    findings = apply_allowlist(findings, allowlist, c)
    findings.sort(key=lambda f: (f.path, f.line or 0, f.rule))
    return findings


def main(argv: list[str] | None = None) -> int:
    try:
        sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    except AttributeError:  # pragma: no cover
        pass
    ap = argparse.ArgumentParser(description="Check Claude Code configuration files.")
    ap.add_argument("--root", type=Path, default=Path.home() / ".claude")
    ap.add_argument("--profile", choices=("personal", "project"))
    ap.add_argument("--allowlist", type=Path)
    ap.add_argument("--strict", action="store_true", help="exit 1 on warnings too")
    ap.add_argument("--compare-vendored", type=Path, metavar="FILE")
    ap.add_argument("--list-rules", action="store_true")
    args = ap.parse_args(argv)

    if args.list_rules:
        for rid, (sev, desc, src) in RULES.items():
            print(f"{rid:24} {sev:11} {desc} ({SOURCES[src]})")
        print(f"{len(RULES)} rules")
        return 0
    if args.compare_vendored:
        return compare_vendored(args.compare_vendored)

    root = args.root.expanduser()
    if not root.is_dir():
        print(f"root not found: {root}", file=sys.stderr)
        return 2
    profile = args.profile or ("personal" if is_personal_root(root) else "project")
    if args.allowlist:
        allow = args.allowlist
        if not allow.is_file():
            print(f"allowlist not found: {allow}", file=sys.stderr)
            return 2
    else:
        allow = root / ("checks/allowlist.toml" if profile == "personal" else ".github/agent-config-allowlist.toml")
        allow = allow if allow.is_file() else None

    findings = check(root, profile, allow)
    for f in findings:
        print(f.format())
    errors = sum(1 for f in findings if f.allowed is None and f.severity == "ERROR")
    warns = sum(1 for f in findings if f.allowed is None and f.severity == "WARN")
    allowed = sum(1 for f in findings if f.allowed is not None)
    print(f"Summary: {errors} error(s), {warns} warning(s), {allowed} allowed "
          f"(profile {profile}, root {root}, allowlist {allow or 'none'})")
    return 1 if errors or (args.strict and warns) else 0


if __name__ == "__main__":
    sys.exit(main())
