#!/usr/bin/env bash
# Edge-case tests of the repository's scripts and of the workflow steps with logic (branches, parsing, loops).
#
# Usage (Linux, WSL 2 on Windows, or macOS; tools: bash 3.2+, git, jq, yq (Mike Farah's), python3 3.11+ with PyYAML, pwsh, the .NET SDK):
#   bash tests/Scripts/edge-tests.sh            # the repository this script is in
#   bash tests/Scripts/edge-tests.sh <repo>     # another checkout
# CI runs it in .github/workflows/scripts.yml. Exit codes: 0 every case passed (known failures don't count), 1 a case failed.
#
# Read-only on the repo: every case works in a temp directory. Each workflow step is taken with yq from the file as it is in
# the checkout (step <workflow> <job> <step name>) and run by run-step.sh the way an ubuntu runner runs it, so the tests
# follow the branch you have checked out.
#
# Covered: A format-cs.sh hook, B/C/G nuget-release.yml (version check, notes check, tag and release),
# D build.yml PR notes check, E release-label.yml (label and regression-test steps), F build.yml test (net472) loop,
# H/I the /prepare-release scripts (check_packages.py with generated packages, check_nuget.py's SemVer order offline),
# J mutation.yml's shard selection (tests/Mutation/run.py --changed-since) on a copy of the repo's projects and configs,
# K .github/scripts/package_guard.py on generated repositories, L mutation.yml's summary, aggregate check and Windows leg,
# M the /prepare-release script that moves the unshipped public API to the shipped list, N .github/scripts/check.py, O .github/scripts/agent_config_check.py,
# P the Claude Code hooks (.claude/hooks/checks.py), Q .github/scripts/install-hooks.py, R .github/scripts/codeql_local.py,
# S .github/scripts/analyzer_globalconfig.py and build.yml's analyzer rule list step, T .github/scripts/pr_status.py,
# U .github/scripts/stale_names.py, V tests/Mutation/scoped.py, W .github/scripts/project.py, X benchmarks/compare.py,
# Y benchmarks/stalls.py, Z issue-status.yml.
# EDGE_TESTS_ONLY=<section letters> (e.g. EDGE_TESTS_ONLY=NT) runs only those sections' cases; the setup of the others still runs.
# When a script or a workflow step with logic is added or changed, add its cases here: the normal case, then the edge cases
# (empty or missing input, unusual names and characters, re-runs, failures of the tools it calls). Single-command steps
# (`dotnet build …`) need none. Exempt: assets/branding/generate.py, a one-off script rerun only for a new provider icon.
set -u
here="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
repo="$(cd "${1:-$here/../..}" && pwd)"
# The temp repositories' commits and tags are never signed, whatever the user's git config says (CI's never are).
export GIT_CONFIG_COUNT=2 GIT_CONFIG_KEY_0=commit.gpgsign GIT_CONFIG_VALUE_0=false GIT_CONFIG_KEY_1=tag.gpgsign GIT_CONFIG_VALUE_1=false
# The cases run and import the repository's Python scripts: no __pycache__ in the checkout (python3 -I ignores this, so those
# calls pass -B).
export PYTHONDONTWRITEBYTECODE=1
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
pass=0 fail=0 known=0 skipped=0
results=()

# Known, accepted failures: the case still runs, and its failure doesn't fail the suite. A known case that passes is reported,
# so its entry can go.
#   A4s: the hook's sed fallback (no jq) doesn't decode JSON \u escapes; Claude Code sends raw UTF-8, so it never sees them (#168).
#   D6: a // comment in version.json, which Nerdbank.GitVersioning allows but jq can't parse.
KNOWN_FAILURES=" A4s D6 "

# run-step on PATH, for the cases that run a step inside `bash -c`.
mkdir -p "$work/bin"
printf '#!/usr/bin/env bash\nexec bash %q "$@"\n' "$here/run-step.sh" > "$work/bin/run-step"; chmod +x "$work/bin/run-step"
PATH="$work/bin:$PATH"

# expect <name> <expected exit: 0, nonzero or an exact code> <grep pattern that must appear in the output, or ""> command...
expect() {
  local name="$1" want="$2" pattern="$3"; shift 3
  # EDGE_TESTS_ONLY=<letters> (e.g. NJT) runs only those sections' cases, for a quick local check of a changed script; CI runs all.
  if [ -n "${EDGE_TESTS_ONLY:-}" ] && [[ "${name:0:1}" != [$EDGE_TESTS_ONLY] ]]; then return 0; fi
  local out code
  out="$("$@" 2>&1)"; code=$?
  local ok=1
  if [ "$want" = 0 ] && [ "$code" -ne 0 ]; then ok=0; fi
  if [ "$want" = nonzero ] && [ "$code" -eq 0 ]; then ok=0; fi
  if [ "$want" != nonzero ] && [ "$want" != 0 ] && [ "$code" -ne "$want" ]; then ok=0; fi
  if [ -n "$pattern" ] && ! grep -qE -- "$pattern" <<< "$out"; then ok=0; fi
  local id="${name%% *}"
  if [ "$ok" = 1 ]; then
    pass=$((pass+1))
    case "$KNOWN_FAILURES" in *" $id "*) results+=("PASS  $name (a known failure that passes now: remove $id from KNOWN_FAILURES)") ;;
      *) results+=("PASS  $name") ;; esac
  else
    case "$KNOWN_FAILURES" in
      *" $id "*) known=$((known+1)); results+=("KNOWN $name (exit $code)") ;;
      *) fail=$((fail+1)); results+=("FAIL  $name (exit $code)"); results+=("$(sed 's/^/        | /' <<< "$out" | tail -8)") ;;
    esac
  fi
}

step() { # step <workflow> <job> <step name> -> file with the step's run block
  local f="$work/step-$(echo "$3" | tr -c 'a-zA-Z0-9' '-').sh"
  yq ".jobs.$2.steps[] | select(.name == \"$3\") | .run" "$repo/.github/workflows/$1" > "$f"
  # A renamed step would leave an empty script (or "null") that passes every case expecting exit 0.
  if [ ! -s "$f" ] || [ "$(cat "$f")" = null ]; then
    printf 'echo "edge-tests: no step %s in job %s of %s" >&2\nexit 99\n' "$3" "$2" "$1" > "$f"
  fi
  echo "$f"
}

# ---------- A: format-cs.sh hook ----------
# Run twice: with jq (A1…), and with jq hidden from PATH (A1s…), which takes the hook's sed fallback
# (Git Bash on Windows has no jq).
hook="$repo/.claude/hooks/format-cs.sh"
nojq="$work/bin-nojq"; mkdir -p "$nojq"
IFS=: read -ra pathdirs <<< "$PATH"
for d in "${pathdirs[@]}"; do for f in "$d"/*; do
  b="${f##*/}"; [ "$b" = jq ] && continue; [ -x "$f" ] && [ ! -e "$nojq/$b" ] && ln -s "$f" "$nojq/$b"
done; done
for mode in jq sed; do
if [ "$mode" = jq ]; then hookpath="$PATH"; s=""; else hookpath="$nojq"; s="s"; fi
proj="$work/proj-$mode"; mkdir -p "$proj/sub dir" "$proj/Ąę"
printf 'class A{\n    void M( ){   }\n  }\n' > "$proj/A.cs"
cp "$proj/A.cs" "$proj/sub dir/B.cs"; cp "$proj/A.cs" "$proj/Ąę/C.cs"; cp "$proj/A.cs" "$proj/Upper.CS"
printf '{"x":1}\n' > "$proj/data.json"
hookrun() { PATH="$hookpath" CLAUDE_PROJECT_DIR="$proj" bash "$hook" <<< "$1"; }
# hookstub: the hook with a dotnet that only logs its arguments to $work/dotnet-calls
stub="$work/stub-dotnet"; mkdir -p "$stub"
printf '#!/bin/sh\necho "$*" >> "%s/dotnet-calls"\n' "$work" > "$stub/dotnet"; chmod +x "$stub/dotnet"
hookstub() { rm -f "$work/dotnet-calls"; PATH="$stub:$hookpath" CLAUDE_PROJECT_DIR="$proj" bash "$hook" <<< "$1"; }
nocall() { [ ! -s "$work/dotnet-calls" ]; }
changed() { ! cmp -s "$1" "$work/orig.cs"; }
cp "$proj/A.cs" "$work/orig.cs"
expect "A0$s hook: mode $mode (jq $( [ "$mode" = jq ] && echo present || echo hidden ))" 0 "" bash -c "PATH='$hookpath'; if [ '$mode' = jq ]; then command -v jq; else ! command -v jq; fi"

expect "A1$s hook: plain .cs path is formatted" 0 "" bash -c "$(declare -f hookrun changed); proj='$proj' work='$work' hook='$hook' hookpath='$hookpath';
  hookrun '{\"tool_name\":\"Edit\",\"tool_input\":{\"file_path\":\"$proj/A.cs\",\"old_string\":\"a\",\"new_string\":\"b\"}}'; changed '$proj/A.cs'"
expect "A2$s hook: path with a space is formatted" 0 "" bash -c "$(declare -f hookrun changed); proj='$proj' work='$work' hook='$hook' hookpath='$hookpath';
  hookrun '{\"tool_input\":{\"file_path\":\"$proj/sub dir/B.cs\"}}'; changed '$proj/sub dir/B.cs'"
expect "A3$s hook: non-ASCII directory (raw UTF-8) is formatted" 0 "" bash -c "$(declare -f hookrun changed); proj='$proj' work='$work' hook='$hook' hookpath='$hookpath';
  hookrun '{\"tool_input\":{\"file_path\":\"$proj/Ąę/C.cs\"}}'; changed '$proj/Ąę/C.cs'"
expect "A4$s hook: non-ASCII directory as JSON \\u escapes" 0 "" bash -c "$(declare -f hookrun changed); proj='$proj' work='$work' hook='$hook' hookpath='$hookpath';
  cp '$work/orig.cs' '$proj/Ąę/C.cs'; hookrun '{\"tool_input\":{\"file_path\":\"$proj/\\u0104\\u0119/C.cs\"}}'; changed '$proj/Ąę/C.cs'"
expect "A5$s hook: .CS (upper case) isn't passed to dotnet format (it ignores them)" 0 "" bash -c "$(declare -f hookstub nocall); proj='$proj' work='$work' hook='$hook' hookpath='$hookpath' stub='$stub';
  hookstub '{\"tool_input\":{\"file_path\":\"$proj/Upper.CS\"}}' && nocall"
expect "A6$s hook: a non-.cs file exits 0 without calling dotnet" 0 "" bash -c "$(declare -f hookstub nocall); proj='$proj' work='$work' hook='$hook' hookpath='$hookpath' stub='$stub';
  hookstub '{\"tool_input\":{\"file_path\":\"$proj/data.json\"}}' && nocall"
expect "A7$s hook: a missing file exits 0 without calling dotnet" 0 "" bash -c "$(declare -f hookstub nocall); proj='$proj' work='$work' hook='$hook' hookpath='$hookpath' stub='$stub';
  hookstub '{\"tool_input\":{\"file_path\":\"$proj/nope.cs\"}}' && nocall"
expect "A7b$s hook: the stub sees the call for a .cs file (so A5-A7 can fail)" 0 "" bash -c "$(declare -f hookstub); proj='$proj' work='$work' hook='$hook' hookpath='$hookpath' stub='$stub';
  hookstub '{\"tool_input\":{\"file_path\":\"$proj/A.cs\"}}' && grep -q 'format whitespace .*--include .*A.cs' '$work/dotnet-calls'"
expect "A8$s hook: no file_path / invalid JSON exits 0" 0 "" bash -c "$(declare -f hookrun); proj='$proj' hook='$hook' hookpath='$hookpath';
  hookrun '{\"tool_input\":{}}' && hookrun 'not json'"
cp "$work/orig.cs" "$proj/A.cs"
expect "A9$s hook: new_string containing \\\"file_path\\\" doesn't redirect it" 0 "" bash -c "$(declare -f hookrun changed); proj='$proj' work='$work' hook='$hook' hookpath='$hookpath';
  hookrun '{\"tool_input\":{\"file_path\":\"$proj/A.cs\",\"new_string\":\"x \\\"file_path\\\": \\\"$proj/data.json\\\"\"},\"tool_response\":{\"filePath\":\"$proj/A.cs\"}}'; changed '$proj/A.cs'"
cp "$work/orig.cs" "$proj/A.cs"
expect "A10$s hook: file_path also in tool_response picks the edited file" 0 "" bash -c "$(declare -f hookrun changed); proj='$proj' work='$work' hook='$hook' hookpath='$hookpath';
  hookrun '{\"tool_input\":{\"file_path\":\"$proj/A.cs\"},\"tool_response\":{\"file_path\":\"$proj/data.json\"}}'; changed '$proj/A.cs'"
expect "A11$s hook: pretty-printed (multi-line) JSON input" 0 "" bash -c "$(declare -f hookrun changed); proj='$proj' work='$work' hook='$hook' hookpath='$hookpath';
  cp '$work/orig.cs' '$proj/A.cs'; hookrun \"\$(printf '{\n  \"tool_input\": {\n    \"file_path\": \"%s\"\n  }\n}' '$proj/A.cs')\"; changed '$proj/A.cs'"
done

# ---------- B: nuget-release "Check the release version" ----------
version_step="$(step nuget-release.yml deploy "Check the release version")"
mkrepo() { # mkrepo <dir> <version> <packages...>; a git repo with artifacts/
  local d="$1" v="$2"; shift 2
  mkdir -p "$d/artifacts"; git -C "$d" init -q; git -C "$d" -c user.name=t -c user.email=t@t commit -q --allow-empty -m one
  for p in "$@"; do : > "$d/artifacts/$p.$v.nupkg"; : > "$d/artifacts/$p.$v.snupkg"; done
}
pkgs=(OpenUrzednik.Core OpenUrzednik.Nbp OpenUrzednik.Nbp.DependencyInjection OpenUrzednik.Diagnostics OpenUrzednik.Extensions.Logging)
b() { local d="$work/b-$1"; rm -rf "$d"; mkrepo "$d" "$2" "${pkgs[@]}"; echo "$d"; }
d=$(b ok 1.0.0);      expect "B1 version: stable 1.0.0 passes, sets output" 0 "version=1.0.0" run-step --event push --base main --workspace "$d" "$version_step"
d=$(b pre 1.1.0-preview.3); expect "B2 version: prerelease fails" nonzero "is a prerelease" run-step --event push --base main --workspace "$d" "$version_step"
d=$(b mixed 1.0.0); mv "$d/artifacts/OpenUrzednik.Nbp.1.0.0.nupkg" "$d/artifacts/OpenUrzednik.Nbp.1.0.1.nupkg"
expect "B3 version: one package with another version fails" nonzero "doesn't have the release version" run-step --event push --base main --workspace "$d" "$version_step"
d=$(b nocore 1.0.0); rm "$d/artifacts/OpenUrzednik.Core.1.0.0.nupkg"
expect "B4 version: no Core package fails (ls names the missing pattern)" nonzero "OpenUrzednik\.Core\.\[0-9\]\*\.nupkg" run-step --event push --base main --workspace "$d" "$version_step"
d=$(b tagother 1.0.0); git -C "$d" tag v1.0.0; git -C "$d" -c user.name=t -c user.email=t@t commit -q --allow-empty -m two
expect "B5 version: tag on another commit fails" nonzero "already released" run-step --event push --base main --workspace "$d" "$version_step"
d=$(b tagsame 1.0.0); git -C "$d" tag v1.0.0
expect "B6 version: tag on this commit (re-run) passes" 0 "version=1.0.0" run-step --event push --base main --workspace "$d" "$version_step"
d=$(b twocore 1.0.0); : > "$d/artifacts/OpenUrzednik.Core.0.9.0.nupkg"
expect "B7 version: two Core packages fail" nonzero "doesn't have the release version" run-step --event push --base main --workspace "$d" "$version_step"
d=$(b corelike 1.0.0); : > "$d/artifacts/OpenUrzednik.Core.Extras.1.0.0.nupkg"
expect "B8 version: a package named OpenUrzednik.Core.X doesn't confuse it" 0 "version=1.0.0" run-step --event push --base main --workspace "$d" "$version_step"
d=$(b meta 1.0.0+build.5)
expect "B9 version: build metadata (1.0.0+x) passes as stable" 0 "version=1.0.0" run-step --event push --base main --workspace "$d" "$version_step"

# ---------- C: notes check in nuget-release ----------
notes_step="$(step nuget-release.yml deploy "Check the release notes")"
c() { local d="$work/c-$1"; rm -rf "$d"; mkdir -p "$d/docs/release-notes"; echo "$d"; }
d=$(c ok); echo "# notes" > "$d/docs/release-notes/v1.0.0.md"
expect "C1 notes: present passes" 0 "" run-step --event push --base main --workspace "$d" --env VERSION=1.0.0 "$notes_step"
d=$(c missing); expect "C2 notes: missing fails" nonzero "missing or empty" run-step --event push --base main --workspace "$d" --env VERSION=1.0.0 "$notes_step"
d=$(c empty); : > "$d/docs/release-notes/v1.0.0.md"
expect "C3 notes: empty fails" nonzero "missing or empty" run-step --event push --base main --workspace "$d" --env VERSION=1.0.0 "$notes_step"
d=$(c ws); printf ' \n\n' > "$d/docs/release-notes/v1.0.0.md"
expect "C4 notes: whitespace-only file fails" nonzero "missing or empty" run-step --event push --base main --workspace "$d" --env VERSION=1.0.0 "$notes_step"
d=$(c case); echo x > "$d/docs/release-notes/V1.0.0.md"
# The runner's file system tells V1.0.0.md from v1.0.0.md; macOS's and Windows' default ones don't, so the case can't run there.
if touch "$work/CaseProbe" && [ -e "$work/caseprobe" ]; then
  skipped=$((skipped+1)); results+=("SKIP  C5 notes: wrong case (V1.0.0.md) fails (this file system ignores case)")
else
  expect "C5 notes: wrong case (V1.0.0.md) fails" nonzero "missing or empty" run-step --event push --base main --workspace "$d" --env VERSION=1.0.0 "$notes_step"
fi
# The draft line /release-notes gives to an unfinished notes file, read from the skill: both checks must match the line it writes.
draft_line="$(sed -n 's/^ *\(> \*\*Draft:\*\* .*\)$/\1/p' "$repo/.claude/skills/release-notes/SKILL.md")"
# draft <file>: unfinished notes, as a PR with a breaking change leaves them
draft() { printf '# OpenUrzednik.NET\n\n%s\n\n## Upgrading\n\n- A note.\n' "$draft_line" > "$1"; }
expect "C6 notes: the skill's draft line is found, once" 0 "^> \*\*Draft:\*\* " bash -c '[ "$(wc -l <<< "$1")" = 1 ] && echo "$1"' _ "$draft_line"
d=$(c draft); draft "$d/docs/release-notes/v1.0.0.md"
expect "C7 notes: a draft fails, saying what to do" nonzero "::error::docs/release-notes/v1.0.0.md is still a draft. Run /release-notes " run-step --event push --base main --workspace "$d" --env VERSION=1.0.0 "$notes_step"
sed -i.bak '/^> /d' "$d/docs/release-notes/v1.0.0.md"; echo '- Draft: the word alone is no draft line.' >> "$d/docs/release-notes/v1.0.0.md"
expect "C8 notes: ... and passes once the draft line is gone" 0 "" run-step --event push --base main --workspace "$d" --env VERSION=1.0.0 "$notes_step"
draft "$d/docs/release-notes/v2.0.0.md"
expect "C9 notes: another version's draft doesn't stop this release" 0 "" run-step --event push --base main --workspace "$d" --env VERSION=1.0.0 "$notes_step"

# ---------- D: build.yml notes check on PRs into main ----------
pr_step="$(step build.yml build "Check the release notes")"
dd() { local d="$work/d-$1"; rm -rf "$d"; mkdir -p "$d/docs/release-notes"; printf '{"version": "%s"}\n' "$2" > "$d/version.json"; echo "$d"; }
d=$(dd ok 1.2.0); echo x > "$d/docs/release-notes/v1.2.0.md"
expect "D1 PR check: 1.2.0 with notes passes" 0 "" run-step --base main --workspace "$d" "$pr_step"
for v in "1.2.0-preview.{height}" "1.2" "v1.2.0" "1.2.0.4" " 1.2.0"; do
  d=$(dd "bad${v//[^a-z0-9]/}" "$v"); echo x > "$d/docs/release-notes/v$v.md" 2>/dev/null
  expect "D2 PR check: version '$v' rejected" nonzero "stable X.Y.Z" run-step --base main --workspace "$d" "$pr_step"
done
d=$(dd noversion x); echo '{}' > "$d/version.json"
expect "D3 PR check: no version property rejected" nonzero "has null" run-step --base main --workspace "$d" "$pr_step"
d=$(dd badjson x); echo '{ "version": ' > "$d/version.json"
expect "D4 PR check: invalid version.json fails" nonzero "" run-step --base main --workspace "$d" "$pr_step"
d=$(dd nonotes 1.2.0); expect "D5 PR check: missing notes fails" nonzero "missing or empty" run-step --base main --workspace "$d" "$pr_step"
d=$(dd comments 1.2.0); printf '{\n  // comment\n  "version": "1.2.0"\n}\n' > "$d/version.json"; echo x > "$d/docs/release-notes/v1.2.0.md"
expect "D6 PR check: version.json with a // comment (NBGV allows it)" 0 "" run-step --base main --workspace "$d" "$pr_step"
d=$(dd draft 1.2.0); draft "$d/docs/release-notes/v1.2.0.md"
expect "D7 PR check: a draft fails, saying what to do" nonzero "::error::docs/release-notes/v1.2.0.md is still a draft. Run /release-notes " run-step --base main --workspace "$d" "$pr_step"
sed -i.bak '/^> /d' "$d/docs/release-notes/v1.2.0.md"; draft "$d/docs/release-notes/v2.0.0.md"
expect "D8 PR check: ... and passes once the draft line is gone, whatever the next major's file holds" 0 "" run-step --base main --workspace "$d" "$pr_step"
# The step's own `if:`, evaluated for a PR into <base>: prints "runs" or "skipped". A PR into develop never runs the check, so a draft there fails nothing.
pr_if="$(yq '.jobs.build.steps[] | select(.name == "Check the release notes") | .if' "$repo/.github/workflows/build.yml")"
dif() { python3 -I -c '
import sys
expression = sys.argv[1].strip().removeprefix("${{").removesuffix("}}").strip()
for name, value in (("matrix.tfm", "net10.0"), ("github.event_name", "pull_request"), ("github.base_ref", sys.argv[2])):
    expression = expression.replace(name, repr(value))
scope = {"__builtins__": {}, "startsWith": str.startswith, "endsWith": str.endswith}
print("runs" if eval(expression.replace("&&", " and ").replace("||", " or "), scope) else "skipped")' "$pr_if" "$1"; }
expect "D9 PR check: a PR into develop skips it, so the next major's draft fails no normal PR" 0 "^skipped$" dif develop
for base in main release/1.x; do expect "D9b PR check: ... and a PR into $base runs it" 0 "^runs$" dif "$base"; done

# ---------- E: release-label (a stub gh answers the API call with $LABELS, or fails with GH_FAIL set) ----------
label_step="$(step release-label.yml release-label "Require a release label")"
ebin="$work/e-bin"; mkdir -p "$ebin"
printf '#!/bin/sh\necho "gh $*" >> "%s/gh.log"\nif [ -n "$GH_FAIL" ]; then echo '"'"'{"message":"Not Found","status":"404"}'"'"'; echo "gh: Not Found (HTTP 404)" >&2; exit 1; fi\nprintf "%%s\n" "$LABELS"\n' "$ebin" > "$ebin/gh"; chmod +x "$ebin/gh"
e() { local d="$work/e-$1"; rm -rf "$d"; mkdir -p "$d/.github"; cp "$repo/.github/release.yml" "$d/.github/"; echo "$d"; }
erun() { PATH="$ebin:$PATH" run-step --env PR_NUMBER=373 "$@"; }
d=$(e base)
expect "E1 labels: none fails" nonzero "Add at least one release label" erun --workspace "$d" --env 'LABELS=[]' "$label_step"
expect "E2 labels: spaces/quotes/unicode in other labels" 0 "Release label\(s\): bug" erun --workspace "$d" --env 'LABELS=["good first issue","say \"hi\"","zażółć","bug"]' "$label_step"
expect "E3 labels: a label literally named * doesn't count" nonzero "Add at least one" erun --workspace "$d" --env 'LABELS=["*"]' "$label_step"
expect "E4 labels: case differs (CI) doesn't count" nonzero "Add at least one" erun --workspace "$d" --env 'LABELS=["CI"]' "$label_step"
d=$(e noexclude); yq -i 'del(.changelog.exclude)' "$d/.github/release.yml"
expect "E5 labels: release.yml without exclude still works" 0 "Release label\(s\): ci" erun --workspace "$d" --env 'LABELS=["ci"]' "$label_step"
d=$(e anchor); printf 'x: &l [ "ci" ]\nchangelog:\n  categories:\n    - title: CI\n      labels: *l\n' > "$d/.github/release.yml"
expect "E6 labels: YAML anchor/alias in release.yml" 0 "Release label\(s\): ci" erun --workspace "$d" --env 'LABELS=["ci"]' "$label_step"
d=$(e api); rm -f "$ebin/gh.log"
expect "E7 labels: read from the API for this PR, not the event (#376)" 0 "Release label\(s\): dependencies" bash -c "PATH='$ebin':\$PATH run-step --env PR_NUMBER=373 --workspace '$d' --env 'LABELS=[\"dependencies\"]' '$label_step' && grep -q 'gh api repos/milten89/OpenUrzednik.NET/pulls/373 --jq' '$ebin/gh.log'"
# Like the real gh api, the stub prints the error body on stdout: the step must stop before treating it as labels.
expect "E8 labels: a failing API call fails the step, never passes" 1 "Could not read the labels of PR #373" bash -c "PATH='$ebin':\$PATH GH_FAIL=1 run-step --env PR_NUMBER=373 --workspace '$d' --env 'LABELS=[\"bug\"]' '$label_step' > '$work/e8.out' 2>&1; code=\$?; cat '$work/e8.out'; ! grep -q 'PR labels:' '$work/e8.out' || exit 9; exit \$code"
d=$(e badyaml); printf 'changelog:\n  categories: [ unclosed\n' > "$d/.github/release.yml"
expect "E9 labels: an unreadable release.yml fails with a clear message" 1 "Could not read the release labels from .github/release.yml" erun --workspace "$d" --env 'LABELS=["bug"]' "$label_step"

# The regression-test step (#406): a second stub gh answers pulls/<n> with $PR_JSON and pulls/<n>/files with $FILES
# (one name per line), or fails for the endpoint named in $GH_FAIL_ON (pr, files).
reg_step="$(step release-label.yml release-label "Require a regression test for a bug fix")"
rbin="$work/r-bin"; mkdir -p "$rbin"
cat > "$rbin/gh" <<'STUB'
#!/bin/sh
case "$*" in
  */files*) [ "$GH_FAIL_ON" = files ] && { echo "gh: Not Found (HTTP 404)" >&2; exit 1; }; printf '%s\n' "$FILES" ;;
  *) [ "$GH_FAIL_ON" = pr ] && { echo '{"message":"Not Found"}'; echo "gh: Not Found (HTTP 404)" >&2; exit 1; }; printf '%s\n' "$PR_JSON" ;;
esac
STUB
chmod +x "$rbin/gh"
rrun() { PATH="$rbin:$PATH" run-step --env PR_NUMBER=373 --workspace "$work" "$@"; }
expect "E10 regression: a PR not labelled bug passes" 0 "Not labelled bug" rrun --env 'PR_JSON={"labels":[{"name":"ci"}],"body":""}' --env FILES=src/a.cs "$reg_step"
expect "E11 regression: a bug fix changing tests/ passes" 0 "changes tests: tests/X.Tests/ATest.cs" rrun --env 'PR_JSON={"labels":[{"name":"bug"}],"body":"Closes #1"}' --env "FILES=src/a.cs
tests/X.Tests/ATest.cs" "$reg_step"
expect "E12 regression: a bug fix without tests and without a reason fails" 1 "change a file under tests/, or add a line" rrun --env 'PR_JSON={"labels":[{"name":"bug"}],"body":"Closes #1"}' --env FILES=src/a.cs "$reg_step"
expect "E13 regression: a 'No regression test:' line with a reason passes (CRLF body, any case)" 0 "says why it has no regression test" rrun --env 'PR_JSON={"labels":[{"name":"bug"}],"body":"Closes #1\r\n\r\nno regression test: only a typo in a message\r\n"}' --env FILES=src/a.cs "$reg_step"
expect "E14 regression: the line without a reason doesn't count" 1 "change a file under tests/" rrun --env 'PR_JSON={"labels":[{"name":"bug"}],"body":"No regression test:   "}' --env FILES=src/a.cs "$reg_step"
expect "E15 regression: a file named like tests/ elsewhere doesn't count" 1 "change a file under tests/" rrun --env 'PR_JSON={"labels":[{"name":"bug"}],"body":null}' --env FILES=src/tests/a.cs "$reg_step"
expect "E16 regression: a failing PR read fails the step" 1 "Could not read PR #373" rrun --env GH_FAIL_ON=pr --env 'PR_JSON=x' --env FILES=x "$reg_step"
expect "E17 regression: a failing files read fails the step" 1 "Could not read the files of PR #373" rrun --env GH_FAIL_ON=files --env 'PR_JSON={"labels":[{"name":"bug"}],"body":""}' --env FILES=x "$reg_step"
expect "E18 regression: the step also runs on body edits" 0 "" bash -c "yq '.on.pull_request.types[]' '$repo/.github/workflows/release-label.yml' | grep -qx edited"

# ---------- F: test (net472) build loop (pwsh, Windows job), with a stub dotnet ----------
f="$work/f"; mkdir -p "$f/bin" "$f/tests/A.Tests" "$f/tests/OpenUrzednik.TestCommon" "$f/tests/B Tests" "$f/tests/OpenUrzednik.AotSmoke"
: > "$f/tests/A.Tests/A.Tests.csproj"; : > "$f/tests/OpenUrzednik.TestCommon/OpenUrzednik.TestCommon.csproj"; : > "$f/tests/B Tests/B Tests.csproj"
: > "$f/tests/OpenUrzednik.AotSmoke/OpenUrzednik.AotSmoke.csproj"
printf '#!/bin/sh\necho "dotnet $*" >> "%s/calls"\ncase "$*" in *"$FAIL_ON"*) [ -n "$FAIL_ON" ] && exit 3;; esac\nexit 0\n' "$f" > "$f/bin/dotnet"; chmod +x "$f/bin/dotnet"
netfx="$work/netfx.ps1"; yq '.jobs.test-netfx.steps[] | select(.name == "Build (net472)") | .run' "$repo/.github/workflows/build.yml" > "$netfx"
expect "F1 net472 loop: builds every test project except TestCommon and AotSmoke, paths with spaces" 0 "" bash -c "cd '$f' && rm -f calls && PATH='$f/bin':\$PATH pwsh -NoProfile -File '$netfx' && [ \$(grep -c . calls) = 2 ] && ! grep -q TestCommon calls && ! grep -q AotSmoke calls && grep -q 'B Tests.csproj' calls"
# Every build fails (both names contain "Tests"), so the order the file system gives doesn't matter: one call, then the stop.
expect "F2 net472 loop: stops at the first failing build, with its exit code" 3 "" bash -c "cd '$f' && rm -f calls; PATH='$f/bin':\$PATH FAIL_ON=Tests pwsh -NoProfile -File '$netfx'; code=\$?; [ \$(grep -c . calls) = 1 ] || exit 1; exit \$code"

# ---------- G: nuget-release "Tag and create the GitHub Release", with a bare origin and a stub gh ----------
tag_step="$(step nuget-release.yml deploy "Tag and create the GitHub Release")"
g() { # g <name> -> a clone of a bare origin, with notes and artifacts, and a stub gh logging to gh.log
  local d="$work/g-$1"; rm -rf "$d" "$d.git"; git init -q --bare "$d.git"; git clone -q "$d.git" "$d" 2>/dev/null
  mkdir -p "$d/docs/release-notes" "$d/artifacts" "$d/bin"; echo "# notes" > "$d/docs/release-notes/v1.0.0.md"; : > "$d/artifacts/X.1.0.0.nupkg"
  git -C "$d" add -A; git -C "$d" -c user.name=t -c user.email=t@t commit -q -m one; git -C "$d" push -q origin HEAD 2>/dev/null
  printf '#!/bin/sh\necho "gh $*" >> "%s/gh.log"\nif [ "$1 $2" = "release view" ]; then [ -f "%s/release-exists" ]; exit $?; fi\nif [ "$1" = api ]; then exit "${GH_API_EXIT:-0}"; fi\nexit 0\n' "$d" "$d" > "$d/bin/gh"; chmod +x "$d/bin/gh"
  echo "$d"
}
d=$(g fresh)
expect "G1 tag: first run tags HEAD through the API (no git push) and creates the release with the notes file" 0 "" bash -c "cd '$d' && PATH='$d/bin':\$PATH run-step --event push --base main --env VERSION=1.0.0 '$tag_step' &&
  grep -qx \"gh api --method POST repos/milten89/OpenUrzednik.NET/git/refs -f ref=refs/tags/v1.0.0 -f sha=\$(git rev-parse HEAD)\" gh.log && ! git -C '$d.git' rev-parse -q --verify refs/tags/v1.0.0 &&
  grep -q 'release create v1.0.0 ./artifacts/X.1.0.0.nupkg --verify-tag --title v1.0.0 --notes-file docs/release-notes/v1.0.0.md' gh.log"
d=$(g apifails)
expect "G1b tag: a failed tag creation fails the step before the release" nonzero "" bash -c "cd '$d' && PATH='$d/bin':\$PATH GH_API_EXIT=1 run-step --event push --base main --env VERSION=1.0.0 '$tag_step'; code=\$?; grep -q 'release create' gh.log && exit 0; exit \$code"
d=$(g rerun); git -C "$d" tag v1.0.0; git -C "$d" push -q origin v1.0.0; touch "$d/release-exists"
expect "G2 tag: re-run with tag and release present skips both" 0 "already exists, skipping.*|Tag v1.0.0 already exists" bash -c "cd '$d' && PATH='$d/bin':\$PATH run-step --event push --base main --env VERSION=1.0.0 '$tag_step' && ! grep -qE 'release create|gh api' gh.log"
d=$(g half); git -C "$d" tag v1.0.0; git -C "$d" push -q origin v1.0.0
expect "G3 tag: re-run after a failed release creation creates only the release" 0 "Tag v1.0.0 already exists" bash -c "cd '$d' && PATH='$d/bin':\$PATH run-step --event push --base main --env VERSION=1.0.0 '$tag_step' && grep -q 'release create' gh.log && ! grep -q 'gh api' gh.log"
d=$(g latest-main)
expect "G4 tag: a release from main is marked Latest" 0 "" bash -c "cd '$d' && PATH='$d/bin':\$PATH run-step --event push --base main --env VERSION=1.0.0 --env GITHUB_REF_NAME=main '$tag_step' && grep -q 'release create .* --latest=true' gh.log"
d=$(g latest-support)
expect "G5 tag: a release from a support branch (release/1.x) isn't marked Latest" 0 "" bash -c "cd '$d' && PATH='$d/bin':\$PATH run-step --event push --base release/1.x --env VERSION=1.0.0 --env GITHUB_REF_NAME=release/1.x '$tag_step' && grep -q 'release create .* --latest=false' gh.log"

# ---------- H: .claude/skills/prepare-release/scripts/check_packages.py, with generated .nupkg files ----------
cp_py="$repo/.claude/skills/prepare-release/scripts/check_packages.py"
mkpkg() { # mkpkg <file> [readme text, "-" = no nuspec] [readme path in nuspec] [icon path] [description]
  python3 - "$@" <<'EOF'
import sys, zipfile
f = sys.argv[1]; text = sys.argv[2] if len(sys.argv) > 2 else "# Pkg\nSee https://github.com/milten89/OpenUrzednik.NET/blob/main/README.md\n"
readme = sys.argv[3] if len(sys.argv) > 3 else "README.md"; icon = sys.argv[4] if len(sys.argv) > 4 else "icon.png"
desc = sys.argv[5] if len(sys.argv) > 5 else "Unofficial client."
with zipfile.ZipFile(f, "w") as z:
    if text != "-":
        z.writestr("P.nuspec", f'<package xmlns="http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd"><metadata><id>P</id><version>1.0.0</version><description>{desc}</description><releaseNotes>https://github.com/milten89/OpenUrzednik.NET/releases/tag/v1.0.0</releaseNotes><icon>{icon}</icon><readme>{readme}</readme></metadata></package>')
        z.writestr("README.md", text)
    z.writestr("icon.png", b"x")
    z.writestr("sub/README.md", "# nested")
EOF
}
h() { local d="$work/h $1"; rm -rf "$d"; mkdir -p "$d"; echo "$d"; }   # a space in every folder name
d=$(h good); mkpkg "$d/P.1.0.0.nupkg"
expect "H1 packages: a correct package passes (folder with a space)" 0 "1 package\(s\), 0 problem" python3 "$cp_py" "$d" 1.0.0
d=$(h empty)
expect "H2 packages: an empty folder fails" nonzero "no .nupkg" python3 "$cp_py" "$d" 1.0.0
d=$(h nonuspec); mkpkg "$d/P.1.0.0.nupkg" -
expect "H3 packages: a package without a nuspec is a problem, not a traceback" nonzero "no .nuspec" python3 "$cp_py" "$d" 1.0.0
d=$(h backslash); mkpkg "$d/P.1.0.0.nupkg" "# ok" 'sub\README.md'
expect "H4 packages: a README path with Windows separators is found" 0 "0 problem" python3 "$cp_py" "$d" 1.0.0
d=$(h wording); mkpkg "$d/P.1.0.0.nupkg" $'# P\n\xf0\x9f\xa7\xaa Preview: may still change\n[x](https://github.com/milten89/OpenUrzednik.NET/blob/develop/a.md)\n'
expect "H5 packages: preview wording is reported" nonzero "README.md:2: preview wording" python3 "$cp_py" "$d" 1.0.0
expect "H5b packages: a blob/develop link is reported with its line" nonzero "README.md:3: link not on main" python3 "$cp_py" "$d" 1.0.0
d=$(h symbols); mkpkg "$d/P.1.0.0.nupkg"; echo junk > "$d/P.1.0.0.symbols.nupkg"
expect "H6 packages: .symbols.nupkg files are ignored" 0 "1 package\(s\), 0 problem" python3 "$cp_py" "$d" 1.0.0
d=$(h version); mkpkg "$d/P.1.0.0.nupkg" "# ok" README.md icon.png "OpenUrzednik client."
expect "H7 packages: a wrong version is reported" nonzero "version is '1.0.0', expected '1.0.1'" python3 "$cp_py" "$d" 1.0.1
expect "H7b packages: a Description without Unofficial is reported" nonzero "doesn't start with 'Unofficial'" python3 "$cp_py" "$d" 1.0.0
expect "H8 packages: usage error without arguments" nonzero "Usage" python3 "$cp_py"

# ---------- I: .claude/skills/prepare-release/scripts/check_nuget.py, SemVer order (offline) ----------
cn_dir="$repo/.claude/skills/prepare-release/scripts"
sv() { python3 -I -B -c "import sys; sys.path.insert(0, sys.argv[1]); from check_nuget import semver_key as k; sys.exit(0 if k(sys.argv[2]) < k(sys.argv[3]) else 1)" "$cn_dir" "$1" "$2"; }
expect "I1 nuget: a prerelease sorts below its release" 0 "" sv 1.1.0-preview.37 1.1.0
expect "I2 nuget: numeric identifiers compare as numbers (preview.9 < preview.10)" 0 "" sv 1.1.0-preview.9 1.1.0-preview.10
expect "I3 nuget: an old 1.0.N preview sorts above 1.0.0 (why they must be unlisted)" 0 "" sv 1.0.0 1.0.36-preview.g824c7f3c14
se() { python3 -I -B -c "import sys; sys.path.insert(0, sys.argv[1]); from check_nuget import semver_key as k; sys.exit(0 if k(sys.argv[2]) == k(sys.argv[3]) else 1)" "$cn_dir" "$1" "$2"; }
expect "I4 nuget: build metadata is ignored (1.0.0+abc equals 1.0.0)" 0 "" se 1.0.0+abc 1.0.0
expect "I5 nuget: numeric identifiers sort below alphanumeric ones" 0 "" sv 1.0.0-1 1.0.0-alpha
expect "I6 nuget: usage error for an unknown mode" nonzero "Usage" python3 "$cn_dir/check_nuget.py" during 1.0.0

# ---------- J: mutation.yml "Select the shards" (tests/Mutation/run.py --changed-since) ----------
sel=$(step mutation.yml shard "Select the shards")
mj="$work/mut"; mkdir -p "$mj"
# The projects, props and Stryker configs run.py reads, as in the checkout; committed as the PR's base.
# find, not git ls-files: a worktree's .git file may point to a path git can't open here (a Windows checkout under WSL).
( cd "$repo" && find tests/Mutation src tests .github/workflows/mutation.yml .config/dotnet-tools.json \( -name bin -o -name obj \) -prune -o -type f \( -path 'tests/Mutation/*' -o -name '*.csproj' -o -name '*.props' -o -path 'src/Privacy/*.cs' -o -name mutation.yml -o -name dotnet-tools.json \) -print ) |
  while IFS= read -r f; do mkdir -p "$mj/$(dirname "$f")"; cp "$repo/$f" "$mj/$f"; done
jgit() { git -C "$mj" -c user.name=t -c user.email=t@t "$@"; }
# What run.py's Roslyn comparison (.github/scripts/CodeChanges.cs) builds with: the root props above and the files they read.
for f in .github/scripts/CodeChanges.cs Directory.Build.props Directory.Packages.props .editorconfig .globalconfig stylecop.json OpenUrzednik.snk BannedSymbols.Repository.txt BannedSymbols.Time.txt; do
  mkdir -p "$mj/$(dirname "$f")"; cp "$repo/$f" "$mj/$f"
done
jgit init -q -b develop; jgit add -A; jgit commit -qm base
jbase=$(jgit rev-parse HEAD)
# jsel <event> <base ref> <base sha> <shards>: runs the step on the current branch and prints its GITHUB_OUTPUT
jsel() { (cd "$mj" && out="$(mktemp)" && GITHUB_EVENT_NAME="$1" GITHUB_BASE_REF="$2" BASE_SHA="$3" SHARDS="$4" GITHUB_OUTPUT="$out" bash -e "$sel" && cat "$out"); }
# jchange <branch> <command>: a branch from the base with one commit made by the command
jchange() { jgit checkout -q -B "$1" "$jbase" && (cd "$mj" && eval "$2") && jgit add -A && jgit commit -qm "$1"; }
jchange docs 'mkdir -p docs && echo x > docs/a.md'
expect "J1 mutation: a docs-only PR selects no shard" 0 "^shards=$" jsel pull_request develop "$jbase" "http http-netstandard"
jchange http 'mkdir -p src/Http/Infrastructure && echo x > src/Http/Infrastructure/New.cs'
expect "J2 mutation: src/Http/Infrastructure selects http and http-netstandard" 0 "^shards=http http-netstandard$" jsel pull_request develop "$jbase" "http http-netstandard"
expect "J2b mutation: ... and no shard of the identifiers runner" 0 "^shards=$" jsel pull_request develop "$jbase" "identifiers identifiers-netstandard dates"
jchange tooling 'echo "# x" >> tests/Mutation/run.py'
expect "J3 mutation: a change to run.py selects every shard of the runner" 0 "^shards=di logging diagnostics$" jsel pull_request develop "$jbase" "di logging diagnostics"
jchange docs2 'mkdir -p docs && echo y > docs/a.md'
expect "J4 mutation: a PR into main runs every shard" 0 "^shards=nbp$" jsel pull_request main "$jbase" "nbp"
expect "J5 mutation: the weekly run runs every shard" 0 "^shards=core transport-http$" jsel schedule "" "" "core transport-http"
expect "J6 mutation: an unknown base fails the step" nonzero "failed" jsel pull_request develop 0000000000000000000000000000000000000000 "nbp"
expect "J6b mutation: an empty base fails the step" nonzero "needs a commit" jsel pull_request develop "" "nbp"
jchange odd 'mkdir -p "src/Privacy/Ąę dir" && echo x > "src/Privacy/Ąę dir/Zażółć.cs"'
expect "J7 mutation: a non-ASCII path with a space is matched" 0 "^shards=identifiers identifiers-netstandard$" jsel pull_request develop "$jbase" "identifiers identifiers-netstandard dates"
jchange moved 'f=$(ls src/Privacy/*.cs | head -1); mkdir -p docs; git mv "$f" docs/moved.cs'
expect "J8 mutation: a file moved out of a strict folder selects its shards" 0 "^shards=identifiers identifiers-netstandard$" jsel pull_request develop "$jbase" "identifiers identifiers-netstandard dates"
jchange config 'echo " " >> tests/Mutation/stryker-logging.json'
expect "J9 mutation: a Stryker config selects only its shard" 0 "^shards=logging$" jsel pull_request develop "$jbase" "di logging diagnostics"
jchange linked 'mkdir -p tests/OpenUrzednik.Core.Tests/Privacy && echo x > tests/OpenUrzednik.Core.Tests/Privacy/NewTest.cs'
expect "J10 mutation: a test another test project links selects that shard too" 0 "^shards=identifiers identifiers-netstandard dates$" jsel pull_request develop "$jbase" "identifiers identifiers-netstandard dates"

jchange packages 'echo "<!-- x -->" >> Directory.Packages.props'
expect "J11 mutation: a package-version change runs every listed shard" 0 "^shards=http http-netstandard$" jsel pull_request develop "$jbase" "http http-netstandard"
# A project split into shards along its folders (ADR-0028): selection follows the project's folder, not the shards' globs.
jflat="mf-white-list-flat-file mf-white-list-flat-file-binary mf-white-list-flat-file-json"
jchange split 'mkdir -p src/OpenUrzednik.MF.WhiteList.FlatFile/Binary && echo x > src/OpenUrzednik.MF.WhiteList.FlatFile/Binary/New.cs'
expect "J12 mutation: a file in one folder of a split project selects all of its shards" 0 "^shards=$jflat$" jsel pull_request develop "$jbase" "$jflat"
jchange splitconfig 'echo " " >> tests/Mutation/stryker-mf-white-list-flat-file-json.json'
expect "J13 mutation: one split shard's Stryker config selects only that shard" 0 "^shards=mf-white-list-flat-file-json$" jsel pull_request develop "$jbase" "$jflat"
jchange splittests 'mkdir -p tests/OpenUrzednik.MF.WhiteList.FlatFile.Tests && echo x > tests/OpenUrzednik.MF.WhiteList.FlatFile.Tests/NewTest.cs'
expect "J14 mutation: a change in a split project's test project selects all of its shards" 0 "^shards=$jflat$" jsel pull_request develop "$jbase" "$jflat"
# A test file in a namespace folder selects only the shards whose test-case-filter can run its tests (#534). The filters are the
# checkout's: -binary runs tests of Tests.Binary, -json of Tests.Json, -day-directory of Tests.Stores, the main shard none of them.
jft=tests/OpenUrzednik.MF.WhiteList.FlatFile.Tests; jns=OpenUrzednik.MF.WhiteList.FlatFile.Tests
jfilt="mf-white-list-flat-file mf-white-list-flat-file-binary mf-white-list-flat-file-json mf-white-list-flat-file-day-directory"
# jtest <path> <namespace or ""> [<using>]: writes a test file declaring that namespace (none when empty), with an optional using
jtest() { mkdir -p "$(dirname "$1")"; { [ -z "${3:-}" ] || echo "using $3;"; [ -z "$2" ] || printf 'namespace %s;\n\n' "$2"; echo 'public sealed class NewTest { }'; } > "$1"; }
jchange inbinary "jtest $jft/Binary/NewTest.cs $jns.Binary"
expect "J19 mutation: a test file in Binary/ selects only the shard whose filter runs Tests.Binary" 0 "^shards=mf-white-list-flat-file-binary$" jsel pull_request develop "$jbase" "$jfilt"
jchange instores "jtest $jft/Stores/NewTest.cs $jns.Stores"
expect "J20 mutation: a test file in Stores/ selects only the shard whose filter runs Tests.Stores" 0 "^shards=mf-white-list-flat-file-day-directory$" jsel pull_request develop "$jbase" "$jfilt"
jchange inother "jtest $jft/Zebra/NewTest.cs $jns.Zebra"
expect "J21 mutation: a test file in a folder no filter names selects the shard whose filter excludes folders" 0 "^shards=mf-white-list-flat-file$" jsel pull_request develop "$jbase" "$jfilt"
jchange inroot "jtest $jft/Fixtures/Helper.cs $jns"
expect "J22 mutation: a helper in the project's root namespace selects every shard" 0 "^shards=$jfilt$" jsel pull_request develop "$jbase" "$jfilt"
jchange nonamespace "jtest $jft/Binary/NoNamespace.cs ''"
expect "J23 mutation: a test file with no namespace selects every shard" 0 "^shards=$jfilt$" jsel pull_request develop "$jbase" "$jfilt"
jchange data "mkdir -p $jft/Binary && echo x > $jft/Binary/day.bin"
expect "J24 mutation: a data file in a namespace folder selects every shard" 0 "^shards=$jfilt$" jsel pull_request develop "$jbase" "$jfilt"
jchange testcsproj "echo '<!-- x -->' >> $jft/OpenUrzednik.MF.WhiteList.FlatFile.Tests.csproj"
expect "J25 mutation: the test project file selects every shard" 0 "^shards=$jfilt$" jsel pull_request develop "$jbase" "$jfilt"
jchange filterless "jtest tests/OpenUrzednik.Nbp.Tests/Currency/NewTest.cs OpenUrzednik.Nbp.Tests.Currency"
expect "J26 mutation: a test file in a subfolder selects a shard without a filter" 0 "^shards=nbp$" jsel pull_request develop "$jbase" "nbp"
# A base with more test files: a helper another folder uses (by a using directive, or by a partly qualified name), a file to delete.
jgit checkout -q -B jbase2 "$jbase"
( cd "$mj" && jtest $jft/Stores/Helper.cs $jns.Stores && jtest $jft/Archive/UsesStores.cs $jns.Archive $jns.Stores \
  && jtest $jft/Json/Old.cs $jns.Json && jtest $jft/Download/Partial.cs $jns.Download && jtest $jft/Verifier/Moving.cs $jns.Verifier \
  && printf 'namespace %s;\n\npublic sealed class UsesDownload { private Download.Partial? x; }\n' $jns.Json > $jft/Json/UsesDownload.cs )
jgit add -A; jgit commit -qm jbase2; jb2=$(jgit rev-parse HEAD)
jfilt2="mf-white-list-flat-file-archive mf-white-list-flat-file-binary mf-white-list-flat-file-binary-writer mf-white-list-flat-file-json mf-white-list-flat-file-day-directory"
# jchange2 <branch> <command>: like jchange, from this base
jchange2() { jgit checkout -q -B "$1" "$jb2" && (cd "$mj" && eval "$2") && jgit add -A && jgit commit -qm "$1"; }
jchange2 usedhelper "echo 'public sealed class Added { }' >> $jft/Stores/Helper.cs"
expect "J27 mutation: a helper another folder uses selects the shards that run that folder too" 0 "^shards=mf-white-list-flat-file-archive mf-white-list-flat-file-day-directory$" jsel pull_request develop "$jb2" "$jfilt2"
jchange2 qualified "echo 'public sealed class Added { }' >> $jft/Download/Partial.cs"
expect "J28 mutation: ... also when it uses it by a partly qualified name (Download.Partial)" 0 "^shards=mf-white-list-flat-file-binary-writer mf-white-list-flat-file-json$" jsel pull_request develop "$jb2" "$jfilt2"
jchange2 deleted "git rm -q $jft/Json/Old.cs"
expect "J29 mutation: a deleted test file selects every shard" 0 "^shards=$jfilt2$" jsel pull_request develop "$jb2" "$jfilt2"
# A filter of another shape than ours (here in parentheses) can run any test: every test file selects its shard.
jgit checkout -q -B jbase3 "$jbase"
python3 -c "import json,sys; p=sys.argv[1]; d=json.load(open(p)); d['stryker-config']['test-case-filter']='(FullyQualifiedName~$jns.Archive.)'; json.dump(d, open(p,'w'), indent=2)" "$mj/tests/Mutation/stryker-mf-white-list-flat-file-archive.json"
jgit add -A; jgit commit -qm jbase3; jb3=$(jgit rev-parse HEAD)
jgit checkout -q -B oddfilter "$jb3"; (cd "$mj" && jtest $jft/Stores/NewTest.cs $jns.Stores); jgit add -A; jgit commit -qm oddfilter
expect "J30 mutation: a filter shape the script doesn't read selects its shard for any test file" 0 "^shards=mf-white-list-flat-file-archive$" jsel pull_request develop "$jb3" "mf-white-list-flat-file-archive mf-white-list-flat-file-binary"
jchange2 moved "sed -i 's/Tests\.Verifier;/Tests.Hash;/' $jft/Verifier/Moving.cs"
expect "J31 mutation: a namespace changed in place selects the shards that ran its tests before, too" 0 "^shards=mf-white-list-flat-file-checks$" jsel pull_request develop "$jb2" "mf-white-list-flat-file-checks mf-white-list-flat-file-day-directory"
jchange collection "jtest $jft/Binary/NewTest.cs $jns.Binary && echo '[CollectionDefinition(\"Shared\")] public sealed class SharedCollection { }' >> $jft/Binary/NewTest.cs"
expect "J32 mutation: a test file that reaches other namespaces without naming them (a collection definition) selects every shard" 0 "^shards=$jfilt$" jsel pull_request develop "$jbase" "$jfilt"
jgit checkout -q -B jbase4 "$jbase"; (cd "$mj" && mkdir -p $jft/Common && echo "global using $jns.Stores;" > $jft/Common/Usings.cs); jgit add -A; jgit commit -qm jbase4; jb4=$(jgit rev-parse HEAD)
jgit checkout -q -B globalusing "$jb4"; (cd "$mj" && jtest $jft/Binary/NewTest.cs $jns.Binary); jgit add -A; jgit commit -qm globalusing
expect "J33 mutation: a project with a global using of one of its test namespaces selects every shard for any test file" 0 "^shards=$jfilt$" jsel pull_request develop "$jb4" "$jfilt"
jchange rootbinary "jtest $jft/RootHelper.cs $jns.Binary"
expect "J34 mutation: a file in the project's root folder selects every shard, whatever namespace it declares" 0 "^shards=$jfilt$" jsel pull_request develop "$jbase" "$jfilt"
jchange inbinary2 "jtest $jft/Binary/NewTest.cs $jns.Binary"
expect "J35 mutation: the log names the test files a shard's filter ruled out" 0 "^mf-white-list-flat-file-day-directory: its test-case-filter runs no test these files can change: $jft/Binary/NewTest\.cs$" jsel pull_request develop "$jbase" "$jfilt"

# Groups of `&` clauses joined by `|` (#554): `&` binds tighter, and an exclude clause that names a class or some of its tests
# leaves the namespace's other tests.
# jfilter <base branch> <filter>: a base whose -archive shard has that filter; sets jb5
jfilter() {
  jgit checkout -q -B "$1" "$jbase"
  python3 -c "import json,sys; p,f=sys.argv[1:]; d=json.load(open(p)); d['stryker-config']['test-case-filter']=f; json.dump(d, open(p,'w'), indent=2)" "$mj/tests/Mutation/stryker-mf-white-list-flat-file-archive.json" "$2"
  jgit add -A; jgit commit -qm "$1"; jb5=$(jgit rev-parse HEAD)
}
# jmixed <branch> <folder>: a new test file in that folder, from jb5
jmixed() { jgit checkout -q -B "$1" "$jb5"; (cd "$mj" && jtest "$jft/$2/NewTest.cs" "$jns.$2"); jgit add -A; jgit commit -qm "$1"; }
fqn=FullyQualifiedName; jarchive=mf-white-list-flat-file-archive
jfilter jbase5 "$fqn~$jns.Json.|$fqn~$jns.Stores.ATest.&$fqn!~$jns.Stores.ATest.Replace_&$fqn!~$jns.Json."
jmixed mixedstores Stores
expect "J37 mutation: a filter that excludes only some tests of a class still selects its shard for the class's folder" 0 "^shards=$jarchive$" jsel pull_request develop "$jb5" "$jarchive"
jmixed mixedjson Json
expect "J38 mutation: ... an exclude clause counts only in its own group of & clauses" 0 "^shards=$jarchive$" jsel pull_request develop "$jb5" "$jarchive"
jmixed mixedbinary Binary
expect "J39 mutation: ... and a folder no group names selects no shard" 0 "^shards=$" jsel pull_request develop "$jb5" "$jarchive"
jfilter jbase6 "$fqn~$jns.Json.|$fqn~$jns.Stores.&$fqn!~$jns.Stores."
jmixed mixedout Stores
expect "J40 mutation: a group whose exclude clause names the whole folder rules it out" 0 "^shards=$" jsel pull_request develop "$jb5" "$jarchive"
jfilter jbase7 "($fqn~$jns.Json.|$fqn~$jns.Stores.)&$fqn!~$jns.Json.ATest."
jmixed mixedparentheses Binary
expect "J41 mutation: | and & mixed with parentheses isn't read, so any test file selects the shard" 0 "^shards=$jarchive$" jsel pull_request develop "$jb5" "$jarchive"

# A C# file changed on both sides goes through the Roslyn comparison (it needs the .NET SDK, as on the runner image).
if command -v dotnet >/dev/null 2>&1; then
  jgit checkout -q -B csbase "$jbase"; mkdir -p "$mj/src/Http/Infrastructure"
  printf 'namespace P;\n\ninternal static class Probe\n{\n    // a comment\n    internal static int F(int a)\n    {\n        // Stryker disable once all\n        var x = a + 1;\n        var y = a - 1;\n        return x + y;\n    }\n}\n' > "$mj/src/Http/Infrastructure/Probe.cs"
  jgit add -A; jgit commit -qm csbase; jcs=$(jgit rev-parse HEAD)
  # jcsedit <branch> <python replacement pair>: a branch from csbase whose one commit edits Probe.cs
  jcsedit() { jgit checkout -q -B "$1" "$jcs" && python3 -c "import sys; p=sys.argv[1]; s=open(p).read(); assert sys.argv[2] in s; open(p,'w').write(s.replace(sys.argv[2], sys.argv[3]))" "$mj/src/Http/Infrastructure/Probe.cs" "$2" "$3" && jgit add -A && jgit commit -qm "$1"; }
  jcsedit cscomment "// a comment" "/// <summary>Changed docs.</summary>"
  expect "J15 mutation: a C# change only in comments selects no shard" 0 "^shards=$" jsel pull_request develop "$jcs" "http http-netstandard"
  expect "J15b mutation: ... and says which file had only comment changes" 0 "Only comments or whitespace changed in: src/Http/Infrastructure/Probe\.cs" jsel pull_request develop "$jcs" "http http-netstandard"
  jcsedit cscode "a + 1" "a + 2"
  expect "J16 mutation: a code change in the same file selects its shards" 0 "^shards=http http-netstandard$" jsel pull_request develop "$jcs" "http http-netstandard"
  jcsedit csstryker "        // Stryker disable once all
        var x = a + 1;
        var y = a - 1;" "        var x = a + 1;
        // Stryker disable once all
        var y = a - 1;"
  expect "J17 mutation: moving a Stryker comment selects its shards" 0 "^shards=http http-netstandard$" jsel pull_request develop "$jcs" "http http-netstandard"
  mkdir -p "$work/jbad"; printf '#!/bin/sh\nexit 1\n' > "$work/jbad/dotnet"; chmod +x "$work/jbad/dotnet"
  jcsedit cscomment2 "// a comment" "// another comment"
  expect "J18 mutation: when the comparison fails, every changed file counts, with a warning" 0 "can't compare the C# files' code" env PATH="$work/jbad:$PATH" bash -c "$(declare -f jsel); mj='$mj' sel='$sel'; jsel pull_request develop '$jcs' 'http http-netstandard'"
  expect "J18b mutation: ... and the shards run" 0 "^shards=http http-netstandard$" env PATH="$work/jbad:$PATH" bash -c "$(declare -f jsel); mj='$mj' sel='$sel'; jsel pull_request develop '$jcs' 'http http-netstandard'"
else
  echo "edge-tests: no dotnet on PATH, so the Roslyn comparison cases (J15-J18) don't run" >&2
fi

# On Linux a test app that references the hang-dump extension throws at startup under a Stryker shard's deep TMPDIR (#586): every Stryker run sets
# OPEN_URZEDNIK_MUTATION_RUN=true, and tests/Directory.Build.props leaves the extension out of the builds that see it.
expect "J36 mutation: a Stryker run's environment sets OPEN_URZEDNIK_MUTATION_RUN=true and its own temp folder" 0 "" python3 -I -B -c 'import importlib.util, sys
from pathlib import Path
spec = importlib.util.spec_from_file_location("run", sys.argv[1]); run = importlib.util.module_from_spec(spec); sys.modules["run"] = run; spec.loader.exec_module(run)
env = run.stryker_env(Path("/x/tmp"))
sys.exit(0 if env["OPEN_URZEDNIK_MUTATION_RUN"] == "true" and env["TEMP"] == env["TMP"] == env["TMPDIR"] == str(Path("/x/tmp")) else 1)' "$repo/tests/Mutation/run.py"
if command -v dotnet >/dev/null 2>&1; then
  # Evaluation only (-getItem runs no target): nothing is restored or written in the checkout.
  jproj="$repo/tests/OpenUrzednik.Core.Tests/OpenUrzednik.Core.Tests.csproj"
  expect "J36b mutation: with OPEN_URZEDNIK_MUTATION_RUN=true a test project leaves out Microsoft.Testing.Extensions.HangDump, without it keeps it" 0 "" bash -c "
    kept=\$(env -u OPEN_URZEDNIK_MUTATION_RUN dotnet msbuild '$jproj' -getItem:PackageReference) && left=\$(OPEN_URZEDNIK_MUTATION_RUN=true dotnet msbuild '$jproj' -getItem:PackageReference) &&
    grep -q '\"Microsoft.Testing.Extensions.HangDump\"' <<< \"\$kept\" && grep -q '\"xunit.v3\"' <<< \"\$left\" && ! grep -q HangDump <<< \"\$left\""
else
  echo "edge-tests: no dotnet on PATH, so J36b (the hang-dump extension left out of Stryker's builds) doesn't run" >&2
fi

# ---------- K: .github/scripts/package_guard.py, on generated repositories ----------
pg="$repo/.github/scripts/package_guard.py"
kgit() { git -C "$1" -c user.name=t -c user.email=t@t "${@:2}"; }
# kversion <dir> <version>: sets version.json's version (python, not sed -i, which differs between GNU and BSD)
kversion() { python3 -I -c 'import json, sys; p = sys.argv[1] + "/version.json"; d = json.load(open(p)); d["version"] = sys.argv[2]; json.dump(d, open(p, "w"), indent=2)' "$1" "$2"; }
# kbaseline <dir> <version>: sets src/Directory.Build.props' PackageValidationBaselineVersion
kbaseline() { python3 -I -c 'import re, sys; p = sys.argv[1] + "/src/Directory.Build.props"; s = open(p).read(); open(p, "w").write(re.sub(r"<PackageValidationBaselineVersion>[^<]*<", "<PackageValidationBaselineVersion>" + sys.argv[2] + "<", s))' "$1" "$2"; }
# kg <name> -> a repository with the real root and src props, Directory.Packages.props, nuget.config and key, and a package
# src/P that v1.0.0 shipped, referencing the logging abstraction, with a caller-only interface IPClient (ADR-0029). The version and
# the baseline are set here, not taken from the checkout, so the cases hold on every branch (a release PR, a back-merge, a
# hotfix): the first commit is v1.0.0 (tagged), the second develop after it (1.1.0-preview, baseline 1.0.0).
kg() {
  local d="$work/k-$1"; rm -rf "$d"; mkdir -p "$d/src/P"
  cp "$repo/Directory.Build.props" "$repo/Directory.Packages.props" "$repo/nuget.config" "$repo/OpenUrzednik.snk" "$d/"; cp "$repo/src/Directory.Build.props" "$d/src/"
  printf '{\n  "version": "1.0.0",\n  "assemblyVersion": { "precision": "major" }\n}\n' > "$d/version.json"; kbaseline "$d" 1.0.0
  printf '<Project Sdk="Microsoft.NET.Sdk">\n  <ItemGroup>\n    <PackageReference Include="Microsoft.Extensions.Logging.Abstractions" />\n  </ItemGroup>\n</Project>\n' > "$d/src/P/P.csproj"
  kiface "$d/src/P/IPClient.cs" OpenUrzednik.P IPClient '[CallerOnlyInterface]'
  kgit "$d" init -q; kgit "$d" add -A; kgit "$d" commit -qm release; kgit "$d" tag v1.0.0
  kversion "$d" '1.1.0-preview.{height}'; kgit "$d" add -A; kgit "$d" commit -qm develop
  echo "$d"
}
# kretag <dir>: the current state becomes v1.0.0 (version 1.0.0), then develop goes on to 1.1.0-preview, as kg does
kretag() { kversion "$1" 1.0.0; kcommit "$1"; kgit "$1" tag -f v1.0.0 >/dev/null; kversion "$1" '1.1.0-preview.{height}'; kcommit "$1"; }
# kiface <file> <namespace> <interface> [attribute line]: a C# file declaring a public interface, with an XML doc comment and the
# attribute line (if any) above it
kiface() { printf 'namespace %s;\n\n/// <summary>An interface.</summary>\n%s\npublic interface %s\n{\n}\n' "$2" "${4:-}" "$3" > "$1"; }
# kcommit <dir>: commits whatever a case changed, since the guard reads tracked files only
kcommit() { kgit "$1" add -A; kgit "$1" commit -qm change --allow-empty; }
guard() { (cd "$1" && python3 -I "$pg"); }
# ksup <dir> <diagnostic> <target> [IsBaselineSuppression]: a CompatibilitySuppressions.xml for src/P
ksup() {
  printf '<?xml version="1.0" encoding="utf-8"?>\n<Suppressions xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance" xmlns:xsd="http://www.w3.org/2001/XMLSchema">\n  <Suppression>\n    <DiagnosticId>%s</DiagnosticId>\n    <Target>%s</Target>\n    <Left>lib/net10.0/P.dll</Left>\n    <Right>lib/net10.0/P.dll</Right>\n    <IsBaselineSuppression>%s</IsBaselineSuppression>\n  </Suppression>\n</Suppressions>\n' \
    "$2" "$3" "${4:-true}" > "$1/src/P/CompatibilitySuppressions.xml"
}
# kprop <file> <xml>: adds a PropertyGroup with the given content to an MSBuild file
kprop() { python3 -I -c 'import sys; p = sys.argv[1]; s = open(p).read(); i = s.rindex("</Project>"); open(p, "w").write(s[:i] + "  <PropertyGroup>\n    " + sys.argv[2] + "\n  </PropertyGroup>\n" + s[i:])' "$1" "$2"; }
# kedit <file> <regex> <replacement>: a regex replacement (python's re.sub, multiline); a regex that matches nothing leaves
# "kedit: no match" as the file's content, so the case fails instead of testing the unchanged file.
kedit() { python3 -I -c 'import re, sys; p = sys.argv[1]; s = open(p, encoding="utf-8").read(); t, n = re.subn(sys.argv[2], sys.argv[3], s, flags=re.M | re.S); open(p, "w", encoding="utf-8").write(t if n else "kedit: no match\n")' "$1" "$2" "$3"; }

d=$(kg ok)
expect "K1 guard: the repository's own props, Directory.Packages.props, nuget.config and key pass" 0 "Package guard: OK .*latest release v1.0.0" guard "$d"
d=$(kg cp1); ksup "$d" CP0001 T:OpenUrzednik.P.Removed; kcommit "$d"
expect "K2 guard: a suppression other than CP0006 fails" 1 "only CP0006 for a new member of an interface marked" guard "$d"
d=$(kg cp6); ksup "$d" CP0006 "M:OpenUrzednik.P.IPClient.GetAsync(System.Threading.CancellationToken)"; kcommit "$d"
expect "K3 guard: CP0006 for a new member of a marked client interface passes" 0 "Package guard: OK" guard "$d"
d=$(kg cp6nonclient); ksup "$d" CP0006 "M:OpenUrzednik.P.IPOptions.Get"; kcommit "$d"
expect "K3b guard: CP0006 on an unmarked interface fails" 1 "only CP0006" guard "$d"
d=$(kg cp6notbaseline); ksup "$d" CP0006 "M:OpenUrzednik.P.IPClient.GetAsync" false; kcommit "$d"
expect "K3c guard: CP0006 that isn't a baseline suppression fails" 1 "only CP0006" guard "$d"
d=$(kg cp6unmarkedclient); kiface "$d/src/P/IPClient.cs" OpenUrzednik.P IPClient; ksup "$d" CP0006 "M:OpenUrzednik.P.IPClient.GetAsync(System.Threading.CancellationToken)"; kcommit "$d"
expect "K3d guard: CP0006 on an I...Client interface without the mark fails (the name no longer counts)" 1 "only CP0006" guard "$d"
d=$(kg cp6verifier); kiface "$d/src/P/IPVerifier.cs" OpenUrzednik.P IPVerifier '[OpenUrzednik.CallerOnlyInterface()]'; ksup "$d" CP0006 "M:OpenUrzednik.P.IPVerifier.CheckAsync(System.Threading.CancellationToken)"; kcommit "$d"
expect "K3e guard: CP0006 on a marked interface of any name passes (qualified attribute with parentheses)" 0 "Package guard: OK" guard "$d"
d=$(kg cp6generic); ksup "$d" CP0006 'M:OpenUrzednik.P.IPClient.GetAsync``1(``0,System.Threading.CancellationToken)'; kcommit "$d"
expect "K3f guard: CP0006 on a generic method of a marked interface passes" 0 "Package guard: OK" guard "$d"
d=$(kg cp6members); ksup "$d" CP0006 "P:OpenUrzednik.P.IPClient.Item(System.Int32)"; kcommit "$d"
expect "K3k guard: CP0006 on an indexer of a marked interface passes" 0 "Package guard: OK" guard "$d"
d=$(kg cp6event); ksup "$d" CP0006 "E:OpenUrzednik.P.IPClient.Changed"; kcommit "$d"
expect "K3l guard: CP0006 on an event of a marked interface passes" 0 "Package guard: OK" guard "$d"
d=$(kg cp6genericiface); printf 'namespace OpenUrzednik.P\n{\n    [CallerOnlyInterfaceAttribute]\n    public interface IPReader<T>\n    {\n    }\n}\n' > "$d/src/P/IPReader.cs"; ksup "$d" CP0006 'M:OpenUrzednik.P.IPReader`1.GetAsync(`0)'; kcommit "$d"
expect "K3m guard: CP0006 on a marked generic interface in a block namespace passes (attribute with its Attribute suffix)" 0 "Package guard: OK" guard "$d"
d=$(kg cp6commented); kiface "$d/src/P/IPVerifier.cs" OpenUrzednik.P IPVerifier '// [CallerOnlyInterface]'; ksup "$d" CP0006 "M:OpenUrzednik.P.IPVerifier.CheckAsync"; kcommit "$d"
expect "K3g guard: a commented-out mark doesn't count" 1 "only CP0006" guard "$d"
d=$(kg cp6otherns); kiface "$d/src/P/IPVerifier.cs" OpenUrzednik.Q IPVerifier '[CallerOnlyInterface]'; ksup "$d" CP0006 "M:OpenUrzednik.P.IPVerifier.CheckAsync"; kcommit "$d"
expect "K3h guard: a mark on a same-named interface in another namespace doesn't count" 1 "only CP0006" guard "$d"
d=$(kg cp6outsidesrc); mkdir -p "$d/tests/T"; kiface "$d/tests/T/IPVerifier.cs" OpenUrzednik.P IPVerifier '[CallerOnlyInterface]'; ksup "$d" CP0006 "M:OpenUrzednik.P.IPVerifier.CheckAsync"; kcommit "$d"
expect "K3i guard: a mark outside src/ doesn't count" 1 "only CP0006" guard "$d"
d=$(kg cp6untracked); kiface "$d/src/P/IPVerifier.cs" OpenUrzednik.P IPVerifier '[CallerOnlyInterface]'; ksup "$d" CP0006 "M:OpenUrzednik.P.IPVerifier.CheckAsync"; kgit "$d" add src/P/CompatibilitySuppressions.xml; kgit "$d" commit -qm change
expect "K3j guard: a mark in an untracked file doesn't count" 1 "only CP0006" guard "$d"
d=$(kg hotfix); kversion "$d" 1.0.1; ksup "$d" CP0006 "M:OpenUrzednik.P.IPClient.GetAsync"; kcommit "$d"
expect "K4 guard: a hotfix (patch) adding CP0006 fails" 1 "a patch version adds no public API" guard "$d"
d=$(kg hotfixkeep); ksup "$d" CP0006 "M:OpenUrzednik.P.IPClient.GetAsync"; kretag "$d"; kversion "$d" 1.0.1; kcommit "$d"
expect "K4b guard: a hotfix keeping a CP0006 its release tag has passes" 0 "Package guard: OK" guard "$d"
d=$(kg major); kversion "$d" 2.0.0-preview.{height}; ksup "$d" CP0002 M:OpenUrzednik.P.Old.Get; kcommit "$d"
expect "K5 guard: a baseline suppression while version.json carries an unreleased major passes" 0 "Package guard: OK" guard "$d"
d=$(kg badxml); printf '<Suppressions>' > "$d/src/P/CompatibilitySuppressions.xml"; kcommit "$d"
expect "K5b guard: an unreadable suppression file fails" 1 "not valid XML" guard "$d"
d=$(kg nowarn); kprop "$d/src/P/P.csproj" '<NoWarn>$(NoWarn);CS1591;CP0002</NoWarn>'; kcommit "$d"
expect "K6 guard: NoWarn with a CP code fails" 1 "NoWarn lists a package-validation code" guard "$d"
d=$(kg apicompat); kprop "$d/src/P/P.csproj" '<ApiCompatSuppressionFile>x.xml</ApiCompatSuppressionFile>'; kcommit "$d"
expect "K6b guard: an ApiCompat property fails" 1 "ApiCompatSuppressionFile changes how package validation" guard "$d"
d=$(kg disable); kprop "$d/src/P/P.csproj" '<EnablePackageValidation>false</EnablePackageValidation>'; kcommit "$d"
expect "K6c guard: EnablePackageValidation in a project fails" 1 "EnablePackageValidation is set only in" guard "$d"
d=$(kg srcoff); python3 -I -c 'import sys; p = sys.argv[1] + "/src/Directory.Build.props"; s = open(p).read(); open(p, "w").write(s.replace("<EnablePackageValidation>true<", "<EnablePackageValidation>false<"))' "$d"; kcommit "$d"
expect "K6f guard: package validation turned off in src/Directory.Build.props fails" 1 "EnablePackageValidation must be set once, to true \(false\)" guard "$d"
d=$(kg condition); python3 -I -c 'import sys; p = sys.argv[1] + "/src/Directory.Build.props"; s = open(p).read(); open(p, "w").write(s.replace("<EnablePackageValidation>", "<EnablePackageValidation Condition=\"\x27$(CI)\x27 == \x27true\x27\">"))' "$d"; kcommit "$d"
expect "K6g guard: a Condition on a guarded property fails" 1 "EnablePackageValidation has a Condition" guard "$d"
d=$(kg otherprops); mkdir -p "$d/tests"; printf '<Project>\n  <PropertyGroup>\n    <PackageValidationBaselineVersion>1.0.0</PackageValidationBaselineVersion>\n  </PropertyGroup>\n</Project>\n' > "$d/tests/Directory.Build.props"; kcommit "$d"
expect "K6h guard: a baseline set in another props file fails" 1 "PackageValidationBaselineVersion is set only in" guard "$d"
d=$(kg uncommitted); kprop "$d/src/P/P.csproj" '<NoWarn>CP0002</NoWarn>'
expect "K6d guard: an uncommitted change to a tracked file is read (the working tree, as locally)" 1 "NoWarn lists a package-validation code" guard "$d"
d=$(kg untracked); mkdir -p "$d/src/Q"; printf '<Project>\n  <PropertyGroup>\n    <NoWarn>CP0002</NoWarn>\n  </PropertyGroup>\n</Project>\n' > "$d/src/Q/Q.csproj"
expect "K6e guard: an untracked file isn't read (only tracked files are)" 0 "Package guard: OK" guard "$d"
d=$(kg snk); printf 'x' >> "$d/OpenUrzednik.snk"; kcommit "$d"
expect "K7 guard: a changed key fails" 1 "OpenUrzednik.snk: missing or changed" guard "$d"
d=$(kg delaysign); kprop "$d/src/P/P.csproj" '<DelaySign>true</DelaySign>'; kcommit "$d"
expect "K7b guard: DelaySign in a project fails" 1 "DelaySign: only the root" guard "$d"
d=$(kg precision); python3 -I -c 'import json, sys; p = sys.argv[1] + "/version.json"; d = json.load(open(p)); d["assemblyVersion"]["precision"] = "minor"; json.dump(d, open(p, "w"))' "$d"; kcommit "$d"
expect "K7c guard: assemblyVersion.precision other than major fails" 1 "precision is 'minor'" guard "$d"
d=$(kg baseline); kbaseline "$d" 0.9.0; kcommit "$d"
expect "K8 guard: a baseline that isn't the latest release fails" 1 "PackageValidationBaselineVersion must be set once, to 1.0.0 \(0.9.0\)" guard "$d"
d=$(kg newrelease); kgit "$d" tag v1.1.0
expect "K8b guard: a newer release merged but the baseline not raised fails" 1 "must be set once, to 1.1.0" guard "$d"
expect "K8c guard: ... and the preview not raised above it fails" 1 "isn't above v1.1.0" guard "$d"
d=$(kg rerun); kversion "$d" 1.1.0; kcommit "$d"; kgit "$d" tag v1.1.0
expect "K9 guard: a re-run of the 1.1.0 release (its own tag on HEAD) passes" 0 "Package guard: OK .*latest release v1.0.0" guard "$d"
d=$(kg notags); kgit "$d" tag -d v1.0.0 >/dev/null
expect "K10 guard: no tags fetched but a baseline set exits 2" 2 "fetch the tags" guard "$d"
d=$(kg shipped); kprop "$d/src/P/P.csproj" '<PackageValidationBaselineVersion></PackageValidationBaselineVersion>'; kcommit "$d"
expect "K11 guard: an empty baseline override on a package v1.0.0 shipped fails" 1 "shipped it; remove the override" guard "$d"
d=$(kg newpkg); mkdir -p "$d/src/Q"; printf '<Project Sdk="Microsoft.NET.Sdk">\n  <PropertyGroup>\n    <PackageValidationBaselineVersion></PackageValidationBaselineVersion>\n  </PropertyGroup>\n</Project>\n' > "$d/src/Q/Q.csproj"; kcommit "$d"
expect "K11b guard: an empty baseline override on a package not released yet passes" 0 "Package guard: OK" guard "$d"
d=$(kg notpackable); kprop "$d/src/P/P.csproj" '<IsPackable>false</IsPackable>'; kretag "$d"
python3 -I -c 'import sys; p = sys.argv[1] + "/src/P/P.csproj"; s = open(p).read(); open(p, "w").write(s.replace("<IsPackable>false</IsPackable>", "<PackageValidationBaselineVersion></PackageValidationBaselineVersion>"))' "$d"; kcommit "$d"
expect "K11d guard: an empty baseline override on a package v1.0.0 had as not packable passes" 0 "Package guard: OK" guard "$d"
d=$(kg ownbaseline); kprop "$d/src/P/P.csproj" '<PackageValidationBaselineVersion>1.0.0</PackageValidationBaselineVersion>'; kcommit "$d"
expect "K11c guard: a project setting its own baseline version fails" 1 "doesn't set its own baseline version" guard "$d"
d="$work/k-nogit"; mkdir -p "$d"
expect "K12 guard: outside a git repository exits 2" 2 "can't check the repository" guard "$d"
d=$(kg nojson); printf '{' > "$d/version.json"; kcommit "$d"
expect "K12b guard: an unreadable version.json exits 2" 2 "can't check the repository" guard "$d"

d=$(kg apistable); kversion "$d" 1.0.1; printf '#nullable enable\nOpenUrzednik.P.New() -> void\n' > "$d/src/P/PublicAPI.Unshipped.txt"; : > "$d/src/P/PublicAPI.Shipped.txt"; kcommit "$d"
expect "K13 guard: unshipped API entries on a stable version (a hotfix) fail" 1 "1 unshipped API entry on a stable version" guard "$d"
d=$(kg apiheader); kversion "$d" 1.0.1; printf '#nullable enable\n' > "$d/src/P/PublicAPI.Unshipped.txt"; kcommit "$d"
expect "K13b guard: an unshipped file with only its header passes on a stable version" 0 "Package guard: OK" guard "$d"
d=$(kg apipreview); printf '#nullable enable\nOpenUrzednik.P.New() -> void\n' > "$d/src/P/PublicAPI.Unshipped.txt"; kcommit "$d"
expect "K13c guard: unshipped entries on a preview version pass" 0 "Package guard: OK" guard "$d"
d=$(kg apinet); kversion "$d" 1.0.1; mkdir -p "$d/src/P/PublicAPI/net"; printf '#nullable enable\nOpenUrzednik.P.NetOnly() -> void\n\n' > "$d/src/P/PublicAPI/net/PublicAPI.Unshipped.txt"; kcommit "$d"
expect "K13d guard: entries in a .NET-only unshipped file count too" 1 "PublicAPI/net/PublicAPI.Unshipped.txt: 1 unshipped" guard "$d"
d=$(kg apinotpackable); kversion "$d" 1.0.1; kprop "$d/src/P/P.csproj" '<IsPackable>false</IsPackable>'
printf '#nullable enable\nOpenUrzednik.P.New() -> void\n' > "$d/src/P/PublicAPI.Unshipped.txt"; mkdir -p "$d/src/P/PublicAPI/net"
printf '#nullable enable\nOpenUrzednik.P.NetOnly() -> void\n' > "$d/src/P/PublicAPI/net/PublicAPI.Unshipped.txt"; kcommit "$d"
expect "K13e guard: a package that isn't packable yet keeps its unshipped entries, .NET-only ones too" 0 "Package guard: OK" guard "$d"

# Dependency versions (dependencies.md). kdeps <dir> <abstraction version> [net8.0 overrides, default 8.0.x; "" none] [more
# rows]: generated Directory.Packages.props on targets net8.0;net10.0, so the cases don't depend on the checkout's versions.
K_NET8=$'  <ItemGroup Condition="\'$(TargetFramework)\' == \'net8.0\'">\n    <PackageVersion Update="Microsoft.Extensions.Http" Version="8.0.1" />\n    <PackageVersion Update="Microsoft.Extensions.Options" Version="8.0.2" />\n  </ItemGroup>\n'
kdeps() {
  kedit "$1/Directory.Build.props" '<TargetFrameworks>[^<]*<' '<TargetFrameworks>net8.0;net10.0<'
  printf '<Project>\n  <ItemGroup>\n    <PackageVersion Include="Microsoft.Extensions.Logging.Abstractions" Version="%s" />\n    <PackageVersion Include="Microsoft.Extensions.Http" Version="10.0.1" />\n    <PackageVersion Include="Microsoft.Extensions.Options" Version="10.0.1" />\n%s  </ItemGroup>\n%s</Project>\n' \
    "$2" "${4:-}" "${3-$K_NET8}" > "$1/Directory.Packages.props"
}
d=$(kg deps); kdeps "$d" 8.0.0; kcommit "$d"
expect "K14 guard: an abstraction at x.0.0 of the oldest target and 8.0.x overrides pass" 0 "Package guard: OK" guard "$d"
d=$(kg abspatch); kdeps "$d" 8.0.1; kcommit "$d"
expect "K14b guard: an abstraction a src/ project references above x.0.0 fails" 1 "Microsoft.Extensions.Logging.Abstractions 8.0.1: an abstraction .*stays at 8.0.0" guard "$d"
d=$(kg absunused); kdeps "$d" 10.0.3; printf '<Project Sdk="Microsoft.NET.Sdk">\n</Project>\n' > "$d/src/P/P.csproj"; kcommit "$d"
expect "K14c guard: an abstraction no src/ project references (tests only) isn't held to x.0.0" 0 "Package guard: OK" guard "$d"
d=$(kg absoldest); kdeps "$d" 8.0.0; kedit "$d/Directory.Build.props" '<TargetFrameworks>[^<]*<' '<TargetFrameworks>net10.0;net9.0<'; kcommit "$d"
expect "K14d guard: the oldest .NET target of the root props sets the abstraction's version, in any order" 1 "Logging.Abstractions 8.0.0: .*stays at 9.0.0" guard "$d"
d=$(kg absupdate); kdeps "$d" 8.0.0 "$K_NET8"$'  <ItemGroup Condition="\'$(TargetFramework)\' == \'net10.0\'">\n    <PackageVersion Update="Microsoft.Extensions.Logging.Abstractions" Version="10.0.0" />\n  </ItemGroup>\n'; kcommit "$d"
expect "K14e guard: an abstraction raised in a conditioned Update row fails too" 1 "Logging.Abstractions 10.0.0: an abstraction" guard "$d"
d=$(kg nonet); kdeps "$d" 8.0.0; kedit "$d/Directory.Build.props" '<TargetFrameworks>[^<]*<' '<TargetFrameworks>netstandard2.0<'; kcommit "$d"
expect "K14f guard: root props without a netX.0 target fails" 1 "TargetFrameworks has no netX.0" guard "$d"
# kadvisory <dir> <comment>: a comment right above the abstraction's row
kadvisory() { kedit "$1/Directory.Packages.props" '(    <PackageVersion Include="Microsoft.Extensions.Logging.Abstractions")' "    <!-- $2 -->\n\\1"; }
d=$(kg absadvisory); kdeps "$d" 8.0.1; kadvisory "$d" "GHSA-abcd-12ef-wxyz: vulnerable up to 8.0.0, fixed in 8.0.1"; kcommit "$d"
expect "K14g guard: an abstraction raised to an x.0.N patch with an advisory comment above its row passes" 0 "Package guard: OK" guard "$d"
d=$(kg abscve); kdeps "$d" 8.0.2; kadvisory "$d" "Fixes CVE-2026-12345."; kcommit "$d"
expect "K14h guard: ... a CVE id counts as the advisory too" 0 "Package guard: OK" guard "$d"
d=$(kg absnoid); kdeps "$d" 8.0.1; kadvisory "$d" "raised by hand for a vulnerability"; kcommit "$d"
expect "K14i guard: a comment that names no advisory doesn't allow the patch" 1 "Logging.Abstractions 8.0.1: an abstraction" guard "$d"
d=$(kg absminor); kdeps "$d" 8.1.0; kadvisory "$d" "GHSA-abcd-12ef-wxyz: fixed in 8.1.0"; kcommit "$d"
expect "K14j guard: a minor raise fails even with an advisory comment" 1 "Logging.Abstractions 8.1.0: an abstraction" guard "$d"
d=$(kg absfar); kdeps "$d" 8.0.1 "$K_NET8"$'  <!-- GHSA-abcd-12ef-wxyz -->\n'; kcommit "$d"
expect "K14k guard: an advisory comment elsewhere in the file doesn't count" 1 "Logging.Abstractions 8.0.1: an abstraction" guard "$d"
d=$(kg net10only); kdeps "$d" 10.0.0; kedit "$d/Directory.Build.props" '<TargetFrameworks>[^<]*<' '<TargetFrameworks>net10.0<'; kcommit "$d"
expect "K14l guard: the 2.0 shape (net10.0 only, abstraction 10.0.0, 10.0.x rows, a leftover net8.0 override) passes" 0 "Package guard: OK" guard "$d"
d=$(kg nooverride); kdeps "$d" 8.0.0 ""; kcommit "$d"
expect "K15 guard: missing net8.0 overrides of Microsoft.Extensions.Http and .Options fail" 1 "Microsoft.Extensions.Options needs one PackageVersion Update conditioned on '\\$\(TargetFramework\)' == 'net8.0' with version 8.0.x \(missing\)" guard "$d"
d=$(kg override10); kdeps "$d" 8.0.0 "${K_NET8/8.0.1/10.0.1}"; kcommit "$d"
expect "K15b guard: a net8.0 override on another line than 8.0.x fails" 1 "Microsoft.Extensions.Http needs one .*\(10.0.1\)" guard "$d"
d=$(kg overridetfm); kdeps "$d" 8.0.0 "${K_NET8/net8.0/net10.0}"; kcommit "$d"
expect "K15c guard: overrides conditioned on another target don't count" 1 "Microsoft.Extensions.Http needs one .*\(missing\)" guard "$d"
d=$(kg overridesame); kdeps "$d" 8.0.0 ""; kedit "$d/Directory.Packages.props" '"10\.0\.1"' '"8.0.5"'; kcommit "$d"
expect "K15d guard: no override is needed while the row is on the oldest target's major" 0 "Package guard: OK" guard "$d"
d=$(kg twoincludes); kdeps "$d" 8.0.0 "$K_NET8" $'    <PackageVersion Include="Polly.Core" Version="8.0.0" Condition="\'$(TargetFramework)\' == \'net8.0\'" />\n    <PackageVersion Include="polly.core" Version="8.1.0" Condition="\'$(TargetFramework)\' != \'net8.0\'" />\n'; kcommit "$d"
expect "K16 guard: two conditioned Include rows of one package (any case) fail" 1 "Polly.Core has 2 conditioned Include rows" guard "$d"
d=$(kg nopackages); kgit "$d" rm -q Directory.Packages.props; kcommit "$d"
expect "K17 guard: no Directory.Packages.props fails" 1 "Directory.Packages.props: missing" guard "$d"
d=$(kg badpackages); printf '<Project>' > "$d/Directory.Packages.props"; kcommit "$d"
expect "K17b guard: an unreadable Directory.Packages.props fails" 1 "Directory.Packages.props: not valid XML" guard "$d"
d=$(kg noclear); kedit "$d/nuget.config" '<packageSources>\s*<clear />' '<packageSources>'; kcommit "$d"
expect "K18 guard: nuget.config without <clear /> in packageSources fails" 1 "packageSources has no <clear />" guard "$d"
d=$(kg othersource); kedit "$d/nuget.config" '(<add key="nuget.org"[^>]*/>)' '\1\n    <add key="local feed" value="/tmp/feed" />'; kcommit "$d"
expect "K18b guard: a second package source fails" 1 "packageSources lists nuget.org=.*, local feed=/tmp/feed" guard "$d"
d=$(kg nostar); kedit "$d/nuget.config" '<package pattern="\*" />' '<package pattern="OpenUrzednik.*" />'; kcommit "$d"
expect "K18c guard: a mapping without * fails" 1 "packageSourceMapping must map" guard "$d"
d=$(kg othermapping); kedit "$d/nuget.config" '</packageSourceMapping>' '  <packageSource key="local">\n      <package pattern="Foo" />\n    </packageSource>\n  </packageSourceMapping>'; kcommit "$d"
expect "K18d guard: a mapping to another source fails" 1 "packageSourceMapping must map" guard "$d"
d=$(kg nonuget); kgit "$d" rm -q nuget.config; kcommit "$d"
expect "K18e guard: no nuget.config fails" 1 "nuget.config: missing at the repository root" guard "$d"
d=$(kg nugetcase); kgit "$d" mv nuget.config NuGet.Config; kcommit "$d"
expect "K18f guard: nuget.config spelled NuGet.Config passes" 0 "Package guard: OK" guard "$d"

# Package README links (docs.md, ADR-0009). Links in code, to other hosts, mailto: and anchors are left alone.
k_url="https://github.com/milten89/OpenUrzednik.NET"
kreadme() { mkdir -p "$(dirname "$1/$2")"; printf '%s\n' "$3" > "$1/$2"; kcommit "$1"; }   # kreadme <dir> <path> <text>
d=$(kg readme); kreadme "$d" src/P/README.md "# P
[![NuGet](https://img.shields.io/nuget/v/P.svg)](https://www.nuget.org/packages/P) [repo]($k_url) [docs]($k_url/blob/main/docs/x.md)
[folder]($k_url/tree/main/samples/) [issue]($k_url/issues/1) [mail](mailto:a@b.c) [here](#p) ['quoted' title]($k_url/blob/main/a.md \"t\")
\`[code](../x.md)\` and
\`\`\`
[fenced](../../docs/x.md)
\`\`\`
[ref]: $k_url/blob/main/CONTRIBUTING.md"
kreadme "$d" README.md "# Root
[relative](docs/x.md) [develop]($k_url/blob/develop/docs/x.md)"
expect "K19 guard: package README links through main, to other hosts, anchors and code pass; the root README is no package README" 0 "Package guard: OK" guard "$d"
d=$(kg relative); kreadme "$d" src/P/README.md "# P
See [the ADR](../../docs/adr/0009-documentation-language.md)."
expect "K19b guard: a relative link in a package README fails" 1 "src/P/README.md:2: ../../docs/adr/0009-documentation-language.md: a relative link" guard "$d"
d=$(kg relimage); kreadme "$d" src/P/README.pl.md "# P
[![logo](icon.png)]($k_url)"
expect "K19c guard: a relative image inside a link, in README.pl.md, fails" 1 "src/P/README.pl.md:2: icon.png: a relative link" guard "$d"
d=$(kg develop); kreadme "$d" src/P/README.md "# P
[a]($k_url/blob/develop/docs/a.md) [b]($k_url/tree/release/1.x/docs)"
expect "K19d guard: blob/develop and tree/<other branch> links fail" 1 "links through 'develop'.*links through 'release'" bash -c "$(declare -f guard); pg='$pg'; guard '$d' | tr '\n' ' '; exit \${PIPESTATUS[0]}"
d=$(kg refdef); kreadme "$d" src/P/README.md "# P
See [the guide][g].

[g]: ../../CONTRIBUTING.md"
expect "K19e guard: a relative reference definition fails" 1 "src/P/README.md:4: ../../CONTRIBUTING.md: a relative link" guard "$d"

# Anchors of README.pl.md links: GitHub's slugs (inline code kept, punctuation dropped, -1 for a repeated heading, Unicode).
d=$(kg anchors); kreadme "$d" src/P/README.md "# P
## Usage
## The proof of a check (\`requestId\`)
## Dates & .NET Framework
## Usage
## Zażółć gęślą
## 🚀 Quick start
## \`_camelCase\` fields and _emphasis_
<a name=\"custom\"></a>
\`\`\`
## not a heading
\`\`\`"
kreadme "$d" src/P/README.pl.md "# P
## Instalacja
[a]($k_url/blob/main/src/P/README.md#usage) [b]($k_url/blob/main/src/P/README.md#usage-1)
[c]($k_url/blob/main/src/P/README.md#the-proof-of-a-check-requestid) [d]($k_url/blob/main/src/P/README.md#dates--net-framework)
[e]($k_url/blob/main/src/P/README.md#zażółć-gęślą) [f]($k_url/blob/main/src/P/README.md#custom) [g](#instalacja)
[h]($k_url/blob/main/src/Other/README.md#not-tracked) [i](https://example.com/README.md#elsewhere)
[j]($k_url/blob/main/src/P/README.md#-quick-start) [k]($k_url/blob/main/src/P/README.md#_camelcase-fields-and-emphasis)
[l]($k_url/blob/main/src/P/README.md#za%C5%BC%C3%B3%C5%82%C4%87-g%C4%99%C5%9Bl%C4%85)"
kreadme "$d" README.md "# Root
## Supported platforms"
kreadme "$d" README.pl.md "# Root
[a](README.md#supported-platforms) [b](src/P/README.md#usage) [c](./src/P/../P/README.md#dates--net-framework)"
expect "K20 guard: README.pl.md anchors that the target's headings have pass (inline code, emoji, Unicode, percent-encoded)" 0 "Package guard: OK" guard "$d"
kreadme "$d" src/P/README.pl.md "# P
[a]($k_url/blob/main/src/P/README.md#not-a-heading) [b](#brak)"
expect "K20b guard: a missing anchor in the English README, and a missing same-file anchor, fail" 1 "README.md has no heading with the anchor #not-a-heading.*README.pl.md has no heading with the anchor #brak" \
  bash -c "$(declare -f guard); pg='$pg'; guard '$d' | tr '\n' ' '; exit \${PIPESTATUS[0]}"
d=$(kg rootanchor); kreadme "$d" README.md "# Root
## Tests"
kreadme "$d" README.pl.md "# Root
[a](README.md#testy) [b](README.md)"
expect "K20c guard: the root README.pl.md's relative link to a missing anchor fails" 1 "README.pl.md:2: README.md#testy: README.md has no heading with the anchor #testy" guard "$d"
d=$(kg fenced); kreadme "$d" src/P/README.md "# P"
kreadme "$d" src/P/README.pl.md "# P
\`\`\`
[x]($k_url/blob/main/src/P/README.md#in-code)
\`\`\`
\`[y](#inline)\`"
expect "K20d guard: anchors in code blocks and inline code aren't checked" 0 "Package guard: OK" guard "$d"

# ---------- M: .claude/skills/prepare-release/scripts/ship_public_api.py ----------
ship="$repo/.claude/skills/prepare-release/scripts/ship_public_api.py"
# m <name> -> a folder with src/P (shipped A, B; unshipped C and *REMOVED*B) and src/Q R (a space) with a .NET-only folder
m() {
  local d="$work/m $1"; rm -rf "$d"; mkdir -p "$d/src/P" "$d/src/Q R/PublicAPI/net"
  printf '#nullable enable\nP.A() -> void\nP.B() -> void\n' > "$d/src/P/PublicAPI.Shipped.txt"
  printf '#nullable enable\nP.C() -> void\n*REMOVED*P.B() -> void\n' > "$d/src/P/PublicAPI.Unshipped.txt"
  printf '#nullable enable\n' > "$d/src/Q R/PublicAPI.Shipped.txt"; printf '#nullable enable\n' > "$d/src/Q R/PublicAPI.Unshipped.txt"
  printf '#nullable enable\nQ.Old() -> void\n' > "$d/src/Q R/PublicAPI/net/PublicAPI.Shipped.txt"
  printf '#nullable enable\nQ.NetOnly(System.DateOnly date) -> void\n' > "$d/src/Q R/PublicAPI/net/PublicAPI.Unshipped.txt"
  echo "$d"
}
d=$(m ok)
expect "M1 ship: entries move, *REMOVED* ones leave the shipped list, unshipped keeps its header" 0 "" bash -c "python3 -I -B '$ship' '$d' >/dev/null &&
  [ \"\$(cat '$d/src/P/PublicAPI.Shipped.txt')\" = \"\$(printf '#nullable enable\nP.A() -> void\nP.C() -> void')\" ] &&
  [ \"\$(cat '$d/src/P/PublicAPI.Unshipped.txt')\" = '#nullable enable' ]"
expect "M2 ship: the .NET-only folder and a folder name with a space are handled" 0 "" bash -c "
  [ \"\$(cat '$d/src/Q R/PublicAPI/net/PublicAPI.Shipped.txt')\" = \"\$(printf '#nullable enable\nQ.NetOnly(System.DateOnly date) -> void\nQ.Old() -> void')\" ] &&
  [ \"\$(cat '$d/src/Q R/PublicAPI/net/PublicAPI.Unshipped.txt')\" = '#nullable enable' ]"
expect "M3 ship: a second run moves nothing" 0 "0 moved to shipped" python3 -I -B "$ship" "$d"
d=$(m noshipped); rm "$d/src/P/PublicAPI.Shipped.txt"
expect "M4 ship: an unshipped file without a shipped one fails" 1 "no PublicAPI.Shipped.txt next to it" python3 -I -B "$ship" "$d"
expect "M4b ship: ... and writes nothing, in any package" 0 "" bash -c "grep -q 'NetOnly' '$d/src/Q R/PublicAPI/net/PublicAPI.Unshipped.txt'"
d=$(m badremove); printf '#nullable enable\n*REMOVED*P.Z() -> void\n' > "$d/src/P/PublicAPI.Unshipped.txt"
expect "M5 ship: a removed entry the shipped list doesn't have fails" 1 "REMOVED\\* P.Z\\(\\) -> void isn't in" python3 -I -B "$ship" "$d"
d=$(m bom); printf '\xef\xbb\xbf#nullable enable\nP.A() -> void\n' > "$d/src/P/PublicAPI.Shipped.txt"; printf '#nullable enable\r\nP.D() -> void\r\n\r\n' > "$d/src/P/PublicAPI.Unshipped.txt"
expect "M6 ship: a BOM and CRLF line ends are read, and LF without a BOM is written" 0 "" bash -c "python3 -I -B '$ship' '$d' >/dev/null &&
  [ \"\$(od -An -c -N3 '$d/src/P/PublicAPI.Shipped.txt' | tr -d ' ')\" = '#nu' ] && ! grep -q \$'\\r' '$d/src/P/PublicAPI.Shipped.txt' &&
  grep -qx 'P.D() -> void' '$d/src/P/PublicAPI.Shipped.txt'"
d="$work/m none"; mkdir -p "$d/src"
expect "M7 ship: no unshipped file at all is nothing to do" 0 "0 unshipped file\\(s\\), 0 moved" python3 -I -B "$ship" "$d"
d=$(m notpackable); printf '<Project Sdk="Microsoft.NET.Sdk">\n  <PropertyGroup>\n    <IsPackable>False</IsPackable>\n  </PropertyGroup>\n</Project>\n' > "$d/src/Q R/Q.csproj"
expect "M8 ship: a project that isn't packable keeps its entries, its .NET-only ones too" 0 "kept \\(not packable\\)" bash -c "python3 -I -B '$ship' '$d' &&
  grep -q 'NetOnly' '$d/src/Q R/PublicAPI/net/PublicAPI.Unshipped.txt' && grep -qx 'P.C() -> void' '$d/src/P/PublicAPI.Shipped.txt'"

# ---------- L: mutation.yml "Add the summary", "Check every shard" and the Windows leg ----------
sum_step="$(step mutation.yml shard "Add the summary")"
check_step="$(step mutation.yml mutation "Check every shard")"
l() { local d="$work/l-$1"; rm -rf "$d"; mkdir -p "$d"; echo "$d"; }
d=$(l report); mkdir -p "$d/artifacts/mutation"; echo "| http | pass |" > "$d/artifacts/mutation/summary.md"
expect "L1 summary: the shards' summary goes into the job summary" 0 "GITHUB_STEP_SUMMARY.*|\| http \| pass \|" run-step --workspace "$d" --env SHARDS=http --env SELECTED=http --env SELECTION=success "$sum_step"
d=$(l none)
expect "L2 summary: no affected shard says so" 0 "No shard of this job is affected by the PR's changes \(http http-netstandard\)" run-step --workspace "$d" --env "SHARDS=http http-netstandard" --env SELECTED= --env SELECTION=success "$sum_step"
expect "L3 summary: a failed selection doesn't claim no shard was affected" 0 "" bash -c "! run-step --workspace '$d' --env SHARDS=http --env SELECTED= --env SELECTION=failure '$sum_step' | grep -q 'No shard'"
expect "L4 check: every shard passed" 0 "" run-step --workspace "$d" --env RESULT=success "$check_step"
for r in failure cancelled skipped ""; do
  expect "L5 check: shard result '$r' fails" 1 "didn't pass" run-step --workspace "$d" --env "RESULT=$r" "$check_step"
done

# The Windows leg (#503): the shard list (on ubuntu, the default shell) and the summary (Git Bash on Windows: `shell: bash`).
win_list_step="$(step mutation.yml windows-shards "List the Windows shards")"
win_sum_step="$(step mutation.yml shard-windows "Add the summary")"
# The workflow's own pattern, read from the file: L6 checks that it selects the flat-file shards (#503), so a change of the
# pattern (to every shard, say) changes L6 with it.
win_pattern="$(yq '.jobs.windows-shards.steps[] | select(.name == "List the Windows shards") | .env.WINDOWS_SHARDS' "$repo/.github/workflows/mutation.yml")"
flat_json="$(jq -c '[.shards | keys_unsorted[] | select(startswith("mf-white-list-flat-file"))]' "$repo/tests/Mutation/shards.json")"
all_count="$(jq '.shards | length' "$repo/tests/Mutation/shards.json")"
expect "L6 windows list: the workflow lists exactly the flat-file shards of shards.json, as JSON" 0 "" bash -c "
  out=\$(run-step --workspace '$repo' --env 'WINDOWS_SHARDS=$win_pattern' '$win_list_step') &&
  [ \"\$(sed -n 's/^shards=//p' <<< \"\$out\" | jq -c .)\" = '$flat_json' ] && [ '$flat_json' != '[]' ]"
expect "L6b windows list: '*' lists every shard" 0 "" bash -c "
  out=\$(run-step --workspace '$repo' --env 'WINDOWS_SHARDS=*' '$win_list_step') &&
  [ \"\$(sed -n 's/^shards=//p' <<< \"\$out\" | jq length)\" = '$all_count' ]"
expect "L6c windows list: one exact name lists only that shard" 0 '^shards=\["nbp"\]$' run-step --workspace "$repo" --env "WINDOWS_SHARDS=nbp" "$win_list_step"
expect "L7 windows list: a pattern no shard matches fails the step" 1 "No shard of tests/Mutation/shards.json matches 'nothing-\*'" run-step --workspace "$repo" --env "WINDOWS_SHARDS=nothing-*" "$win_list_step"
expect "L7b windows list: an empty pattern matches nothing and fails" 1 "matches ''" run-step --workspace "$repo" --env "WINDOWS_SHARDS=" "$win_list_step"
d=$(l no-runpy)
expect "L7c windows list: run.py failing (here missing) fails the step and writes no output" 0 "" bash -c "
  out=\$(run-step --workspace '$d' --env 'WINDOWS_SHARDS=*' '$win_list_step'); code=\$?
  [ \$code -ne 0 ] && ! grep -q '^shards=' <<< \"\$out\""
d=$(l win-report); mkdir -p "$d/artifacts/mutation"; echo "| mf-white-list-flat-file | ✅ pass |" > "$d/artifacts/mutation/summary.md"
expect "L8 windows summary: the shard's summary goes into the job summary" 0 "^\| mf-white-list-flat-file \| ✅ pass \|$" run-step --shell bash --workspace "$d" --env SHARD=mf-white-list-flat-file "$win_sum_step"
d=$(l win-none)
expect "L9 windows summary: a missing summary says the job stopped before run.py wrote one" 0 "No mutation summary for mf-white-list-flat-file-json on Windows" run-step --shell bash --workspace "$d" --env SHARD=mf-white-list-flat-file-json "$win_sum_step"


# ---------- N: .github/scripts/check.py (tiers from --list; runs of --fast with a stub dotnet) ----------
chk="$repo/.github/scripts/check.py"
# Its logs, status file and durations go here, not into the repository a real check.py run (--full) may be writing.
export CHECK_PY_OUTPUT="$work/check-output"
nlist() { CHECK_PY_PLATFORM="$1" python3 -I -B "$chk" --list "${@:2}"; }
expect "N1 check: --fast runs build, test, format and the stale-names check, on net10.0 only" 0 "" bash -c "out=\$(CHECK_PY_PLATFORM=linux python3 -I -B '$chk' --list --fast) &&
  [ \"\$(grep -c '^RUN ' <<< \"\$out\")\" = 4 ] && grep -q '^RUN   format' <<< \"\$out\" && grep -q '^RUN   stale names' <<< \"\$out\" && ! grep -qE 'pack|package_guard' <<< \"\$out\""
expect "N2 check: the default tier adds package_guard, the analyzer rule list, the agent-config checker and the pack, nothing of --full" 0 "" bash -c "out=\$(CHECK_PY_PLATFORM=linux python3 -I -B '$chk' --list) &&
  grep -q '^RUN   package_guard' <<< \"\$out\" && grep -q '^RUN   analyzer globalconfig$' <<< \"\$out\" && grep -q 'analyzer_globalconfig.py --check$' <<< \"\$out\" && grep -q '^RUN   agent config' <<< \"\$out\" && grep -q '^RUN   pack' <<< \"\$out\" && ! grep -qE 'net8.0|net472|aot|edge|zizmor|mutation' <<< \"\$out\""
expect "N3 check: --full on Linux skips net472" 0 "^SKIP  test net472  \(.NET Framework runs on Windows only" nlist linux --full
expect "N3b check: --full on Linux runs the edge tests" 0 "^RUN   edge tests" nlist linux --full
# A stub uvx logs its calls to n-calls and exits 13 (a zizmor finding) when ZFAIL is set; it stands in for a real uvx on PATH.
mkdir -p "$work/zbin"
printf '#!/usr/bin/env bash\necho "uvx $*" >> "%s/n-calls"\n[ -n "${ZFAIL:-}" ] && exit 13\nexit 0\n' "$work" > "$work/zbin/uvx"; chmod +x "$work/zbin/uvx"
zpin=$(sed -n 's/^ *ZIZMOR_VERSION: *"\{0,1\}\([0-9][^" ]*\)"\{0,1\}.*/\1/p' "$repo/.github/workflows/scripts.yml")
expect "N3c check: --full runs zizmor through uvx with the scripts job's pin (${zpin:-none found})" 0 "^        uvx zizmor==${zpin:-none} --offline \.github/$" \
  env PATH="$work/zbin:$PATH" CHECK_PY_PLATFORM=linux python3 -I -B "$chk" --list --full
expect "N3d check: --full without uvx on PATH skips zizmor, with the reason" 0 "^SKIP  zizmor  \(uvx isn't on PATH" \
  env PATH=/nonexistent CHECK_PY_PLATFORM=linux "$(command -v python3)" -I -B "$chk" --list --full
expect "N4 check: --full on Windows runs net472 per test project, without TestCommon and AotSmoke" 0 "" bash -c "out=\$(CHECK_PY_PLATFORM=win32 python3 -I -B '$chk' --list --full) &&
  grep -q '^RUN   test net472' <<< \"\$out\" && grep -q 'OpenUrzednik.Architecture.Tests.csproj --framework net472' <<< \"\$out\" &&
  ! grep -qE '(TestCommon|AotSmoke).csproj --framework net472' <<< \"\$out\" && grep -q 'AotSmoke.exe' <<< \"\$out\""
expect "N4c check: --full on Windows also builds the benchmarks for net472, before the test run" 0 "" bash -c "out=\$(CHECK_PY_PLATFORM=win32 python3 -I -B '$chk' --list --full) &&
  grep -q 'benchmarks/OpenUrzednik.Benchmarks/OpenUrzednik.Benchmarks.csproj --framework net472' <<< \"\$out\" &&
  [ \"\$(grep -n 'OpenUrzednik.Benchmarks.csproj --framework net472' <<< \"\$out\" | cut -d: -f1)\" -lt \"\$(grep -n 'test-modules' <<< \"\$out\" | cut -d: -f1)\" ]"
expect "N4d check: --full on Windows builds every net472 project with TreatWarningsAsErrors, as CI does" 0 "" bash -c "out=\$(CHECK_PY_PLATFORM=win32 python3 -I -B '$chk' --list --full) &&
  [ \"\$(grep -c 'dotnet build .* --framework net472' <<< \"\$out\")\" -gt 1 ] &&
  ! grep 'dotnet build .* --framework net472' <<< \"\$out\" | grep -qv -- '-p:TreatWarningsAsErrors=true'"
expect "N4e check: the net10.0 test run takes a hang dump after 10 minutes, into the output folder (#586)" 0 \
  "^        dotnet test OpenUrzednik.slnx --framework net10.0 --no-build --results-directory $work/check-output/test-results --hangdump --hangdump-timeout 10m --hangdump-type Heap$" \
  nlist linux --fast
expect "N4f check: --full on Windows: the net472 test run takes the same hang dump" 0 \
  "^        dotnet test --test-modules tests/\*/bin/Debug/net472/OpenUrzednik\.\*Tests\.exe --results-directory $work/check-output/test-results --hangdump --hangdump-timeout 10m --hangdump-type Heap$" \
  nlist win32 --full
expect "N4b check: --full on Windows skips the edge tests with a pointer to WSL 2" 0 "^SKIP  edge tests  \(needs Linux or macOS.*WSL 2" nlist win32 --full
expect "N5 check: --base reaches the mutation selection" 0 "run.py --changed-since upstream/develop --all" nlist linux --full --base upstream/develop
expect "N5b check: an empty --base is a usage error" 2 "needs a ref" nlist linux --full --base ""
expect "N6 check: --fast and --full together are a usage error" 2 "not allowed with" nlist linux --fast --full
expect "N6b check: an unknown option is a usage error" 2 "unrecognized arguments" nlist linux --quick
# A stub dotnet logs its calls, fails the command named in NFAIL (build, test, format) and lists the runtimes in NRUNTIMES.
mkdir -p "$work/nbin"
printf '#!/usr/bin/env bash\nif [ "$1" = build ] && [ -n "${NTOUCH:-}" ]; then echo moved >> "$NTOUCH"; fi\nif [ "$1" = --list-runtimes ]; then for r in ${NRUNTIMES-10.0.0}; do echo "Microsoft.NETCore.App $r [/x]"; done; exit 0; fi\necho "$*" >> "%s/n-calls"\n[ "$1" = "${NFAIL:-}" ] && exit 3\nexit 0\n' "$work" > "$work/nbin/dotnet"; chmod +x "$work/nbin/dotnet"
nrun() { rm -f "$work/n-calls"; PATH="$work/nbin:$PATH" NFAIL="${1:-}" NRUNTIMES="${2-10.0.0}" python3 -I -B "$chk" --fast --base HEAD; }   # nrun [fail] [runtimes]
expect "N7 check: every step passes" 0 "4 passed, 0 failed, 0 skipped" nrun
expect "N7b check: a re-run gives the same result" 0 "4 passed, 0 failed, 0 skipped" nrun
expect "N7c check: ... and the test run's dotnet call carries the hang-dump options" 0 "" bash -c "grep -qx -- 'test OpenUrzednik.slnx --framework net10.0 --no-build --results-directory $work/check-output/test-results --hangdump --hangdump-timeout 10m --hangdump-type Heap' '$work/n-calls'"
expect "N8 check: a failed build skips the tests and the format check that need it" 1 "SKIP  test net10.0 +needs a passing 'build net10.0'" nrun build
expect "N8b check: ... and the summary counts it" 1 "1 passed, 1 failed, 2 skipped" nrun build
expect "N9 check: a failed test run still runs the format check" 1 "PASS  format" nrun test
expect "N9b check: ... and names the failed command" 1 "FAIL  test net10.0 .*exit code 3: dotnet test" nrun test
expect "N11 check: tests of a target whose runtime isn't installed are skipped, not failed" 0 "SKIP  test net10.0 +the .NET 10 runtime isn't installed" nrun "" "8.0.0 11.0.1"
expect "N11b check: ... and nothing runs the tests" 0 "" bash -c "! grep -q '^test' '$work/n-calls'"
# n12 <name> -> a git repo with check.py and passing stubs of the scripts and the AOT app it calls, everything committed
n12() {
  local d="$work/n12 $1"; rm -rf "$d"; mkdir -p "$d/.github/scripts" "$d/tests/Mutation" "$d/tests/Scripts" "$d/artifacts/aot"
  cp "$chk" "$d/.github/scripts/"
  for f in .github/scripts/package_guard.py .github/scripts/stale_names.py .github/scripts/analyzer_globalconfig.py .github/scripts/agent_config_check.py .github/scripts/codeql_local.py tests/Mutation/run.py; do echo 'print("stub")' > "$d/$f"; done
  printf 'echo stub\n' > "$d/tests/Scripts/edge-tests.sh"
  printf '#!/usr/bin/env bash\nexit 0\n' > "$d/artifacts/aot/OpenUrzednik.AotSmoke"; chmod +x "$d/artifacts/aot/OpenUrzednik.AotSmoke"
  mkdir -p "$d/.github/workflows"; printf 'jobs:\n  scripts:\n    env:\n      ZIZMOR_VERSION: "9.9.9"\n' > "$d/.github/workflows/scripts.yml"
  printf 'artifacts/\n' > "$d/.gitignore"
  git -C "$d" init -q && git -C "$d" -c user.name=t -c user.email=t@t add -A && git -C "$d" -c user.name=t -c user.email=t@t commit -qm base
  echo "$d"
}
nfull() { PATH="$work/nbin:$work/zbin:$PATH" NRUNTIMES="8.0.0 10.0.0" CHECK_PY_PLATFORM=linux python3 -I -B "$1/.github/scripts/check.py" --full; }
d=$(n12 clean)
expect "N12 check: --full with a clean tree passes the mutation step without a note" 0 "PASS  mutation \(changed shards\) +[0-9]+s$" nfull "$d"
d=$(n12 dirty); echo "change" > "$d/uncommitted.txt"
expect "N12b check: with uncommitted changes the mutation step says they weren't selected" 0 "PASS  mutation \(changed shards\) .*committed changes only: commit first" nfull "$d"
d=$(n12 zizmor)
expect "N12c check: --full runs zizmor offline on .github/ with the pinned version" 0 "" bash -c "$(declare -f nfull); work='$work'; rm -f '$work/n-calls'; nfull '$d' >/dev/null && grep -qx 'uvx zizmor==9.9.9 --offline .github/' '$work/n-calls'"
expect "N12d check: a zizmor finding (exit 13) fails the step" 1 "FAIL  zizmor .*exit code 13: uvx zizmor==9.9.9" env ZFAIL=1 bash -c "$(declare -f nfull); work='$work'; nfull '$d'"
printf 'jobs:\n  scripts:\n    env:\n      ZIZMOR_VERSION: 1.2.3   # bump by hand\n' > "$d/.github/workflows/scripts.yml"
expect "N12e check: an unquoted pin with a comment is read" 0 "uvx zizmor==1\.2\.3 --offline" env PATH="$work/zbin:$PATH" CHECK_PY_PLATFORM=linux python3 -I -B "$d/.github/scripts/check.py" --list --full
printf 'jobs:\n  scripts:\n    steps: []\n' > "$d/.github/workflows/scripts.yml"
expect "N12f check: no ZIZMOR_VERSION pin fails the step without calling uvx" 1 "FAIL  zizmor .*no ZIZMOR_VERSION pin in \.github/workflows/scripts\.yml" \
  bash -c "$(declare -f nfull); work='$work'; rm -f '$work/n-calls'; nfull '$d'; code=\$?; if grep -q '^uvx' '$work/n-calls'; then exit 99; fi; exit \$code"
rm -f "$d/.github/workflows/scripts.yml"
expect "N12g check: no scripts.yml lists the zizmor step as failed" 0 "^FAIL  zizmor  \(no ZIZMOR_VERSION pin" env PATH="$work/zbin:$PATH" CHECK_PY_PLATFORM=linux python3 -I -B "$d/.github/scripts/check.py" --list --full
nfast() { PATH="$work/nbin:$PATH" NFAIL="${NFAIL:-}" NRUNTIMES="10.0.0" python3 -I -B "$1/.github/scripts/check.py" --fast "${@:2}"; }
d=$(n12 skip)
expect "N13 check: a passing run records the tree, so --skip-if-passed runs nothing" 0 "fast tier already passed for this working tree" bash -c "$(declare -f nfast); work='$work'; nfast '$d' >/dev/null && nfast '$d' --skip-if-passed"
echo "edit" > "$d/changed.txt"
expect "N13b check: a changed tree runs again" 0 "4 passed, 0 failed" nfast "$d" --skip-if-passed
d=$(n12 failed)
expect "N13c check: a failed run records nothing, so --skip-if-passed runs again" 1 "1 passed, 1 failed, 2 skipped" bash -c "$(declare -f nfast); work='$work'; NFAIL=build nfast '$d' >/dev/null; NFAIL=build nfast '$d' --skip-if-passed"
d=$(n12 higher)
expect "N13d check: a passed higher tier covers --fast" 0 "full tier already passed" bash -c "$(declare -f nfull nfast); work='$work'; nfull '$d' >/dev/null; nfast '$d' --skip-if-passed"
expect "N13e check: --skip-if-passed outside git runs the checks" 0 "3 passed, 0 failed" bash -c "mkdir -p '$work/n13 nogit/.github/scripts' && cp '$chk' '$repo/.github/scripts/stale_names.py' '$work/n13 nogit/.github/scripts/' && PATH='$work/nbin':\$PATH NRUNTIMES=10.0.0 GIT_CEILING_DIRECTORIES='$work' python3 -I -B '$work/n13 nogit/.github/scripts/check.py' --fast --skip-if-passed"
d=$(n12 locked); mkdir -p "$d/.git/openurzednik-check"; echo "$$" > "$d/.git/openurzednik-check/lock"
expect "N14 check: a live run's lock makes --skip-if-passed skip instead of building alongside" 0 "SKIP  another check.py run \(pid $$\)" nfast "$d" --skip-if-passed
expect "N14b check: ... and a run without --skip-if-passed fail" 1 "FAIL  another check.py run" nfast "$d"
echo 999999 > "$d/.git/openurzednik-check/lock"
expect "N14c check: a dead run's lock is taken over" 0 "4 passed, 0 failed" nfast "$d"
expect "N14d check: ... and released after the run" 0 "" test ! -e "$d/.git/openurzednik-check/lock"
: > "$d/.git/openurzednik-check/lock"
expect "N14e check: an empty lock (a run that created it and hasn't written its pid yet) is read again, not taken over at once" 1 "FAIL  another check.py run \(pid $$\)" bash -c "$(declare -f nfast); work='$work'; (sleep 0.3; echo $$ > '$d/.git/openurzednik-check/lock') & nfast '$d'"
: > "$d/.git/openurzednik-check/lock"
expect "N14f check: ... and one that stays empty counts as a dead run's and is taken over" 0 "4 passed, 0 failed" nfast "$d"
# take_over: two runs that both found a lock dead must not each remove it (the second would remove the first one's new lock).
expect "N14g check: take_over removes a dead lock only while it still holds what was judged dead, and a fresh guard holds it off" 0 "^ok$" python3 -I -B -c '
import importlib.util, os, sys, tempfile, time
from pathlib import Path
spec = importlib.util.spec_from_file_location("check", sys.argv[1]); check = importlib.util.module_from_spec(spec); sys.modules["check"] = check; spec.loader.exec_module(check)
lock = Path(tempfile.mkdtemp()) / "lock"; guard = lock.with_name("lock.takeover")
lock.write_text("123\n"); check.take_over(lock, "999"); assert lock.read_text().strip() == "123", "a lock retaken meanwhile was removed"
guard.touch(); check.take_over(lock, "123"); assert lock.exists(), "removed while another run held the guard"
old = time.time() - 60; os.utime(guard, (old, old)); check.take_over(lock, "123"); assert not guard.exists(), "a dead run'"'"'s guard stayed"
check.take_over(lock, "123"); assert not lock.exists() and not guard.exists(), "the dead lock stayed"
print("ok")' "$chk"
d=$(n12 readonly-lock); mkdir -p "$d/.git/openurzednik-check"; echo 999999 > "$d/.git/openurzednik-check/lock"
if [ "$(id -u)" = 0 ]; then
  skipped=$((skipped+1)); results+=("SKIP  N14h check: a dead lock it can't remove (root can write any folder)")
else
  chmod a-w "$d/.git/openurzednik-check"
  expect "N14h check: a dead run's lock in a folder it can't write (the unlink fails) never raises: the run goes on" 0 "4 passed, 0 failed" bash -c "$(declare -f nfast); work='$work'; out=\$(nfast '$d' 2>&1); code=\$?; echo \"\$out\"; ! grep -q Traceback <<< \"\$out\" && exit \$code"
  chmod u+w "$d/.git/openurzednik-check"
fi
d=$(n12 moving)
expect "N15 check: a tree that changes during the run isn't recorded" 0 "4 passed, 0 failed" bash -c "$(declare -f nfast); work='$work'; NTOUCH='$d/new.txt' nfast '$d' >/dev/null && nfast '$d' --skip-if-passed"
d=$(n12 ignored)
expect "N16 check: a new file in an ignored folder keeps the pass" 0 "fast tier already passed" bash -c "$(declare -f nfast); work='$work'; nfast '$d' >/dev/null && mkdir -p '$d/artifacts/out' && echo x > '$d/artifacts/out/build.dll' && nfast '$d' --skip-if-passed"
d=$(n12 codeql)
expect "N17 check: --full runs the local CodeQL step" 0 "PASS  codeql " nfull "$d"
echo 'raise SystemExit(3)' > "$d/.github/scripts/codeql_local.py"
expect "N17b check: the CodeQL step's exit 3 (no bundle) is a SKIP with the reason, not a failure" 0 "SKIP  codeql +the network is unreachable, so the CodeQL bundle couldn't be downloaded" nfull "$d"
echo 'raise SystemExit(1)' > "$d/.github/scripts/codeql_local.py"
expect "N17c check: an unsuppressed CodeQL result (exit 1) fails the step" 1 "FAIL  codeql .*exit code 1" nfull "$d"
echo 'print("stub")' > "$d/.github/scripts/codeql_local.py"
echo 'raise SystemExit(3)' > "$d/.github/scripts/analyzer_globalconfig.py"
expect "N17d check: the analyzer rule list's exit 3 (packages not restored) is a SKIP with the reason" 0 "SKIP  analyzer globalconfig +the pinned analyzer packages aren't restored" nfull "$d"
echo 'raise SystemExit(1)' > "$d/.github/scripts/analyzer_globalconfig.py"
expect "N17e check: a .globalconfig that differs (exit 1) fails the step" 1 "FAIL  analyzer globalconfig .*exit code 1" nfull "$d"
expect "N17f check: ... and it is the only failure" 1 "passed, 1 failed," nfull "$d"
expect "N10 check: no dotnet on PATH fails the steps that need it, without a traceback" 1 "FAIL  build net10.0 .*dotnet not found on PATH" env PATH=/nonexistent "$(command -v python3)" -I -B "$chk" --fast
expect "N18 check: each step prints a start line with its number and log, and a result line" 0 "^\[1/4\] PASS build net10\.0" bash -c "PATH='$work/nbin':\$PATH NRUNTIMES=10.0.0 python3 -I -B '$chk' --fast | grep -E '^\[1/4\] build net10\.0 · started .* · log ' >/dev/null && PATH='$work/nbin':\$PATH NRUNTIMES=10.0.0 python3 -I -B '$chk' --fast"
expect "N18b check: --status prints the last run's steps" 0 "^  \[3/4\] PASS format" python3 -I -B "$chk" --status
expect "N18c check: a run with recorded durations has an ETA" 0 "^check\.py fast tier: 4 steps · started [0-9:]+ · ETA [0-9]{2}:[0-9]{2} " bash -c "PATH='$work/nbin':\$PATH NRUNTIMES=10.0.0 python3 -I -B '$chk' --fast"
expect "N18d check: a failed step prints the end of its log" 1 '^      \| \$ dotnet build OpenUrzednik\.slnx' bash -c "PATH='$work/nbin':\$PATH NFAIL=build NRUNTIMES=10.0.0 python3 -I -B '$chk' --fast"
expect "N18e check: --verbose streams the output as before" 0 "^=== build net10\.0: dotnet build" bash -c "PATH='$work/nbin':\$PATH NRUNTIMES=10.0.0 python3 -I -B '$chk' --fast --verbose"
expect "N18f check: --status without a recorded run says so" 1 "No check\.py run recorded" env CHECK_PY_OUTPUT="$work/no-check-output" python3 -I -B "$chk" --status
expect "N19 check: --quiet prints no start, ETA or PASS line, only the summary" 0 "^4 passed, 0 failed, 0 skipped" bash -c "out=\$(PATH='$work/nbin':\$PATH NRUNTIMES=10.0.0 python3 -I -B '$chk' --fast --quiet --base HEAD) && ! grep -qE 'started|ETA|^\[[0-9]+/[0-9]+\]|running' <<< \"\$out\" && grep -q '^=== Summary' <<< \"\$out\" && grep -q '^PASS  format' <<< \"\$out\" && echo \"\$out\""
expect "N19b check: --quiet still prints a failed step's result line" 1 "^\[1/4\] FAIL build net10\.0" bash -c "PATH='$work/nbin':\$PATH NFAIL=build NRUNTIMES=10.0.0 python3 -I -B '$chk' --fast --quiet"
expect "N19c check: ... and the end of its log" 1 '^      \| \$ dotnet build OpenUrzednik\.slnx' bash -c "PATH='$work/nbin':\$PATH NFAIL=build NRUNTIMES=10.0.0 python3 -I -B '$chk' --fast --quiet"
expect "N19d check: --quiet and --verbose together are a usage error" 2 "not allowed with" python3 -I -B "$chk" --fast --quiet --verbose
expect "N19e check: --quiet keeps the status file, so --status shows the run" 0 "^  \[3/4\] PASS format" bash -c "PATH='$work/nbin':\$PATH NRUNTIMES=10.0.0 python3 -I -B '$chk' --fast --quiet >/dev/null && python3 -I -B '$chk' --status"


# ---------- O: .github/scripts/agent_config_check.py (vendored; the repo and generated roots, as build.yml runs it) ----------
acc="$repo/.github/scripts/agent_config_check.py"
o() { # o <name> -> a root with a short CLAUDE.md and one valid skill
  local d="$work/o $1"; rm -rf "$d"; mkdir -p "$d/.claude/skills/ok" "$d/.github"
  printf '# CLAUDE.md\n\nShort.\n' > "$d/CLAUDE.md"
  printf -- '---\nname: ok\ndescription: A valid skill. Use when testing.\n---\n\nBody.\n' > "$d/.claude/skills/ok/SKILL.md"
  echo "$d"
}
ocheck() { python3 -I -B "$acc" --root "$1" --profile project "${@:2}"; }
if python3 -I -c 'import yaml, tomllib' 2>/dev/null; then
  expect "O1 config: the repository passes in strict mode" 0 "0 error\(s\), 0 warning\(s\)" ocheck "$repo" --strict
  d=$(o clean)
  expect "O2 config: a clean generated root passes" 0 "0 error\(s\), 0 warning\(s\)" ocheck "$d" --strict
  d=$(o badyaml); printf -- '---\nname: bad\ndescription: Breaks: here, with a colon.\n---\n' > "$d/.claude/skills/ok/SKILL.md"
  expect "O3 config: unquoted ': ' in a skill description is invalid YAML" 1 "ERROR .*skill-frontmatter-start" ocheck "$d"
  d=$(o noreason); printf '[[allow]]\nrule = "claude-md-lines"\npath = "CLAUDE.md"\nreason = ""\n' > "$d/.github/agent-config-allowlist.toml"
  expect "O4 config: an allowlist entry without a reason fails" 1 "allowlist-reason" ocheck "$d"
  d=$(o stale); printf '[[allow]]\nrule = "claude-md-lines"\npath = "CLAUDE.md"\nreason = "x"\n' > "$d/.github/agent-config-allowlist.toml"
  expect "O5 config: an unused allowlist entry is a warning" 0 "WARN .*allowlist-stale" ocheck "$d"
  expect "O5b config: ... which fails in strict mode" 1 "allowlist-stale" ocheck "$d" --strict
  d=$(o long); for i in $(seq 1 210); do echo "line $i"; done >> "$d/CLAUDE.md"
  expect "O6 config: a CLAUDE.md over 200 lines fails in strict mode" 1 "claude-md-lines" ocheck "$d" --strict
  expect "O7 config: an unknown option is a usage error" 2 "" ocheck "$d" --nope
  # Without PyYAML (-S leaves out the system and site packages), the checker says what it needs, as the CI step would.
  expect "O8 config: no PyYAML is a clear usage error, no traceback" 2 "needs PyYAML" python3 -I -S -B "$acc" --root "$d"
else
  skipped=$((skipped+1)); results+=("SKIP  O config: python3 has no PyYAML or tomllib (install python3-yaml, Python 3.11+)")
fi


# ---------- P: .claude/hooks/checks.py (the Claude Code hooks), in a git repo with stub check scripts and dotnet ----------
hooks_py="$repo/.claude/hooks/checks.py"
# A stub check.py logs its arguments, prints $TREE for --tree-hash, and exits with $CHECK_EXIT; the config check and dotnet stubs
# exit with $CFG_EXIT and $DN_EXIT.
p() { # p <name> -> a committed repo with the stubs
  local d="$work/p $1"; rm -rf "$d"; mkdir -p "$d/.claude/hooks" "$d/.github/scripts" "$d/src" "$d/tests/Scripts" "$d/pbin"
  cp "$hooks_py" "$d/.claude/hooks/"
  cat > "$d/.github/scripts/check.py" <<'STUB'
import os, sys
open(os.path.join(os.path.dirname(__file__), "calls"), "a").write(" ".join(sys.argv[1:]) + "\n")
if "--tree-hash" in sys.argv:
    print(os.environ.get("TREE", "t1"))
    sys.exit(0)
if os.environ.get("CHECK_OUT"):
    print(os.environ["CHECK_OUT"].replace("\\n", "\n"))
print("STUB SUMMARY", *sys.argv[1:])
sys.exit(int(os.environ.get("CHECK_EXIT", "0")))
STUB
  printf 'import os, sys\nprint("CONFIG STUB")\nsys.exit(int(os.environ.get("CFG_EXIT", "0")))\n' > "$d/.github/scripts/agent_config_check.py"
  printf '#!/bin/sh\necho "DOTNET STUB $*"\nexit "${DN_EXIT:-0}"\n' > "$d/pbin/dotnet"; chmod +x "$d/pbin/dotnet"
  echo "class A {}" > "$d/src/A.cs"; echo "x" > "$d/tests/Scripts/t.sh"; echo "# C" > "$d/CLAUDE.md"; echo "calls" > "$d/.gitignore"
  git -C "$d" init -q && git -C "$d" -c user.name=t -c user.email=t@t add -A && git -C "$d" -c user.name=t -c user.email=t@t commit -qm base
  echo "$d"
}
phook() { # phook <repo> <subcommand> <json>: uv isn't on the runner, so the config check runs with the same python3
  PATH="$1/pbin:$PATH" CLAUDE_PROJECT_DIR="$1" python3 -I -B "$1/.claude/hooks/checks.py" "$2" <<< "$3"
}
pcalls() { cat "$1/.github/scripts/calls" 2>/dev/null; }
pr_create="gh pr""create"; pr_create="${pr_create/pr/pr }"   # spelled apart, so this file never contains the command itself
d=$(p clean)
expect "P1 hooks stop: no build input changed runs nothing" 0 "" bash -c "$(declare -f phook pcalls); phook '$d' stop '{}' && [ -z \"\$(pcalls '$d')\" ]"
echo "change" >> "$d/tests/Scripts/t.sh"
expect "P1b hooks stop: a change only under tests/Scripts runs nothing" 0 "" bash -c "$(declare -f phook pcalls); phook '$d' stop '{}' && [ -z \"\$(pcalls '$d')\" ]"
d=$(p pass); echo "class B {}" >> "$d/src/A.cs"
expect "P2 hooks stop: a changed src that passes check.py lets the turn end" 0 "" bash -c "$(declare -f phook pcalls); phook '$d' stop '{}' && pcalls '$d' | grep -qx -- '--fast --skip-if-passed'"
d=$(p fail); echo "class B {}" >> "$d/src/A.cs"
expect "P3 hooks stop: a failing check blocks the stop with its summary" 0 "\"decision\": \"block\".*STUB SUMMARY --fast --skip-if-passed" env CHECK_EXIT=1 bash -c "$(declare -f phook); phook '$d' stop '{\"stop_hook_active\":false}'"
expect "P4 hooks stop: the same failing tree at the next stop doesn't block again" 0 "systemMessage.*still fails" env CHECK_EXIT=1 bash -c "$(declare -f phook); phook '$d' stop '{\"stop_hook_active\":true}'"
expect "P5 hooks stop: a changed failing tree blocks again" 0 "\"decision\": \"block\".*fails on the changed files" env CHECK_EXIT=1 TREE=t2 bash -c "$(declare -f phook); phook '$d' stop '{\"stop_hook_active\":true}'"
expect "P5b hooks stop: a tree that can't be hashed at the next stop doesn't block again" 0 "systemMessage.*still fails" env CHECK_EXIT=1 TREE= bash -c "$(declare -f phook); phook '$d' stop '{\"stop_hook_active\":true}'"
diag='/w/repo/tests/X.Tests/Y.cs(7,9): error CA2000: '"$(printf 'long text %.0s' {1..30})"' [/w/repo/tests/X.Tests/X.Tests.csproj::TargetFramework=net10.0]'
d3=$(p short); echo "class D {}" >> "$d3/src/A.cs"
expect "P5g hooks stop: a build diagnostic shows once, with its repository path and a cut text, without the project path" 0 "" env CHECK_EXIT=1 CHECK_OUT="  P -> p.dll\\n$diag\\nBuild FAILED.\\n$diag\\n=== Summary\\nFAIL  build net10.0" bash -c "$(declare -f phook); out=\$(phook '$d3' stop '{}'); [ \$(grep -o 'Y.cs(7,9)' <<< \"\$out\" | wc -l) -eq 1 ] && grep -q 'tests/X.Tests/Y.cs(7,9): error CA2000: long text' <<< \"\$out\" && grep -q '=== Summary' <<< \"\$out\" && ! grep -q 'csproj\\|p.dll\\|/w/repo' <<< \"\$out\""
d2=$(p other); echo "class C {}" >> "$d2/src/A.cs"
expect "P5c hooks stop: the event's cwd picks the repository to check, not CLAUDE_PROJECT_DIR" 0 "" bash -c "$(declare -f phook pcalls); rm -f '$d/.github/scripts/calls'; CHECK_EXIT=0 phook '$d' stop '{\"cwd\":\"$d2/src\"}' && pcalls '$d2' | grep -qx -- '--fast --skip-if-passed' && [ -z \"\$(pcalls '$d')\" ]"
# A work tree of a ref older than check.py (#428): checking CLAUDE_PROJECT_DIR instead would say nothing about it.
d3=$(p old); rm "$d3/.github/scripts/check.py" "$d3/.github/scripts/agent_config_check.py"; echo "class D {}" >> "$d3/src/A.cs"
expect "P5d hooks stop: a cwd in a work tree without check.py runs nothing in CLAUDE_PROJECT_DIR and says why" 0 "" bash -c "$(declare -f phook pcalls); rm -f '$d/.github/scripts/calls'; out=\$(CHECK_EXIT=1 phook '$d' stop '{\"cwd\":\"$d3/src\"}') && echo \"\$out\" | grep -q 'systemMessage.*has no .github/scripts/check.py' && ! echo \"\$out\" | grep -q decision && [ -z \"\$(pcalls '$d')\" ]"
expect "P5e hooks stop: a cwd outside any git work tree falls back to CLAUDE_PROJECT_DIR" 0 "" bash -c "$(declare -f phook pcalls); rm -f '$d2/.github/scripts/calls'; mkdir -p '$work/p nogit'; CHECK_EXIT=0 phook '$d2' stop '{\"cwd\":\"$work/p nogit\"}' && pcalls '$d2' | grep -qx -- '--fast --skip-if-passed'"
d=$(p bash)
expect "P6 hooks pre-bash: dotnet format without --verify-no-changes is denied" 0 "\"permissionDecision\": \"deny\".*only with .--verify-no-changes." phook "$d" pre-bash '{"tool_input":{"command":"dotnet format OpenUrzednik.slnx"}}'
expect "P6b hooks pre-bash: ... after && and in whitespace fix mode too" 0 "\"permissionDecision\": \"deny\"" phook "$d" pre-bash '{"tool_input":{"command":"cd x && dotnet  format whitespace . --folder"}}'
expect "P6c hooks pre-bash: dotnet format --verify-no-changes is allowed" 0 "" phook "$d" pre-bash '{"tool_input":{"command":"dotnet format OpenUrzednik.slnx --verify-no-changes"}}'
expect "P6d hooks pre-bash: a command that only mentions it (echo, a quoted string) is allowed" 0 "" phook "$d" pre-bash '{"tool_input":{"command":"echo \"dotnet format OpenUrzednik.slnx\""}}'
expect "P7 hooks pre-bash: a PR with a failing default tier is denied" 0 "\"permissionDecision\": \"deny\".*PR isn.t opened.*STUB SUMMARY --skip-if-passed" env CHECK_EXIT=1 bash -c "$(declare -f phook); phook '$d' pre-bash '{\"tool_input\":{\"command\":\"$pr_create --base develop --title x\"}}'"
expect "P7b hooks pre-bash: ... and is opened when the tier passes" 0 "" phook "$d" pre-bash "{\"tool_input\":{\"command\":\"cd /x && $pr_create --base develop\"}}"
expect "P7d hooks pre-bash: a PR command after cd <other repo> checks that repo, not the cwd's" 0 "" bash -c "$(declare -f phook pcalls); rm -f '$d/.github/scripts/calls' '$d2/.github/scripts/calls'; CHECK_EXIT=0 phook '$d' pre-bash '{\"cwd\":\"$d\",\"tool_input\":{\"command\":\"cd \\\"$d2\\\" && $pr_create --base develop\"}}' && pcalls '$d2' | grep -qx -- '--skip-if-passed' && [ -z \"\$(pcalls '$d')\" ]"
expect "P7e hooks pre-bash: ... a quoted relative cd resolves against the cwd" 0 "" bash -c "$(declare -f phook pcalls); rm -f '$d/.github/scripts/calls' '$d2/.github/scripts/calls'; CHECK_EXIT=0 phook '$d' pre-bash '{\"cwd\":\"$d/src\",\"tool_input\":{\"command\":\"cd \\\"../../p other\\\"; $pr_create\"}}' && pcalls '$d2' | grep -qx -- '--skip-if-passed' && [ -z \"\$(pcalls '$d')\" ]"
expect "P7f hooks pre-bash: ... a cd to a missing path falls back to the cwd" 0 "" bash -c "$(declare -f phook pcalls); rm -f '$d/.github/scripts/calls' '$d2/.github/scripts/calls'; CHECK_EXIT=0 phook '$d' pre-bash '{\"cwd\":\"$d\",\"tool_input\":{\"command\":\"cd /nonexistent/x && $pr_create\"}}' && pcalls '$d' | grep -qx -- '--skip-if-passed' && [ -z \"\$(pcalls '$d2')\" ]"
expect "P7g hooks pre-bash: ... a cd to ~ of a missing user, a closed subshell's cd and a piped cd fall back to the cwd" 0 "" bash -c "$(declare -f phook pcalls); for c in 'cd ~nosuchuser_xyz && ' 'cd ~nosuchuser_xyz/x; ' \"(cd \\\"$d2\\\" && git status); \" \"cd \\\"$d2\\\" | cat; \" \"cd \\\"$d2\\\" | \"; do rm -f '$d/.github/scripts/calls' '$d2/.github/scripts/calls'; json=\$(python3 -c 'import json,sys; print(json.dumps({\"cwd\": sys.argv[1], \"tool_input\": {\"command\": sys.argv[2]}}))' '$d' \"\${c}$pr_create\"); out=\$(CHECK_EXIT=0 phook '$d' pre-bash \"\$json\" 2>&1) || { echo \"exit for: \$c\"; exit 1; }; echo \"\$out\" | grep -q Traceback && { echo \"traceback for: \$c\"; exit 1; }; pcalls '$d' | grep -qx -- '--skip-if-passed' && [ -z \"\$(pcalls '$d2')\" ] || { echo \"wrong tree for: \$c\"; exit 1; }; done"
expect "P7h hooks pre-bash: ... a cd inside the PR command's own subshell counts" 0 "" bash -c "$(declare -f phook pcalls); rm -f '$d/.github/scripts/calls' '$d2/.github/scripts/calls'; json=\$(python3 -c 'import json,sys; print(json.dumps({\"cwd\": sys.argv[1], \"tool_input\": {\"command\": sys.argv[2]}}))' '$d' \"(cd '$d2' && $pr_create)\"); CHECK_EXIT=0 phook '$d' pre-bash \"\$json\" && pcalls '$d2' | grep -qx -- '--skip-if-passed' && [ -z \"\$(pcalls '$d')\" ]"
expect "P7c hooks pre-bash: a PR from a work tree without check.py runs nothing in CLAUDE_PROJECT_DIR and isn't denied" 0 "" bash -c "$(declare -f phook pcalls); rm -f '$d/.github/scripts/calls'; out=\$(CHECK_EXIT=1 phook '$d' pre-bash '{\"cwd\":\"$d3\",\"tool_input\":{\"command\":\"$pr_create --base main\"}}') && echo \"\$out\" | grep -q 'systemMessage.*pre-PR check' && ! echo \"\$out\" | grep -q deny && [ -z \"\$(pcalls '$d')\" ]"
rm -f "$d/.github/scripts/calls"
expect "P8 hooks pre-bash: any other command, or one that only mentions it, runs nothing" 0 "" bash -c "$(declare -f phook pcalls); phook '$d' pre-bash '{\"tool_input\":{\"command\":\"git status\"}}' && CHECK_EXIT=1 phook '$d' pre-bash '{\"tool_input\":{\"command\":\"cat <<EOF\\nexpect \\\\\"$pr_create\\\\\"\\nEOF\"}}' && [ -z \"\$(pcalls '$d')\" ]"
expect "P9 hooks post-edit: a CLAUDE.md edit with a failing config check is reported" 0 "\"decision\": \"block\".*CONFIG STUB" env CFG_EXIT=1 bash -c "$(declare -f phook); phook '$d' post-edit '{\"tool_input\":{\"file_path\":\"$d/CLAUDE.md\"}}'"
expect "P9b hooks post-edit: ... and is silent when it passes" 0 "" phook "$d" post-edit "{\"tool_input\":{\"file_path\":\"$d/.claude/rules/x.md\"}}"
expect "P10 hooks post-edit: a workflow edit with failing list tests is reported" 0 "\"decision\": \"block\".*DOTNET STUB test tests/OpenUrzednik.Architecture.Tests" env DN_EXIT=1 bash -c "$(declare -f phook); phook '$d' post-edit '{\"tool_input\":{\"file_path\":\"$d/.github/workflows/build.yml\"}}'"
expect "P10b hooks post-edit: a csproj edit runs the list tests too" 0 "ProjectListsTest or RequiredChecksTest fails after editing src/X/X.csproj" env DN_EXIT=1 bash -c "$(declare -f phook); phook '$d' post-edit '{\"tool_input\":{\"file_path\":\"$d/src/X/X.csproj\"}}'"
expect "P10c hooks post-edit: an edit inside .claude/worktrees runs nothing in the main tree" 0 "" bash -c "$(declare -f phook); [ -z \"\$(CFG_EXIT=1 phook '$d' post-edit '{\"tool_input\":{\"file_path\":\"$d/.claude/worktrees/x/CLAUDE.md\"}}')\" ]"
expect "P11 hooks post-edit: other files and files outside the repo run nothing" 0 "" bash -c "$(declare -f phook); out=\$(DN_EXIT=1 CFG_EXIT=1 phook '$d' post-edit '{\"tool_input\":{\"file_path\":\"$d/src/A.cs\"}}'; DN_EXIT=1 CFG_EXIT=1 phook '$d' post-edit '{\"tool_input\":{\"file_path\":\"/tmp/CLAUDE.md\"}}'); [ -z \"\$out\" ]"
expect "P11b hooks post-edit: a config or list file in a work tree without check.py is not blocked and says why" 0 "" bash -c "$(declare -f phook); out=\$(DN_EXIT=1 CFG_EXIT=1 phook '$d' post-edit '{\"tool_input\":{\"file_path\":\"$d3/CLAUDE.md\"}}'; DN_EXIT=1 phook '$d' post-edit '{\"tool_input\":{\"file_path\":\"$d3/version.json\"}}') && [ \"\$(echo \"\$out\" | grep -c 'systemMessage.*has no .github/scripts/check.py')\" = 2 ] && ! echo \"\$out\" | grep -q decision"
expect "P12 hooks: malformed input never blocks" 0 "" bash -c "$(declare -f phook); [ -z \"\$(phook '$d' stop 'not json')\" ] && [ -z \"\$(phook '$d' pre-bash '[]')\" ]"
# Without git on PATH (only the stubs' folder), every subcommand exits 0 with no traceback and no block (#432).
expect "P12d hooks: no git on PATH never blocks and prints no traceback" 0 "" bash -c "py=\$(command -v python3); out=\$(for sub in stop pre-bash post-edit; do PATH='$d/pbin' CLAUDE_PROJECT_DIR='$d' CHECK_EXIT=0 \"\$py\" -I -B '$d/.claude/hooks/checks.py' \$sub <<< '{\"cwd\":\"$d/src\",\"tool_input\":{\"command\":\"$pr_create\",\"file_path\":\"$d/CLAUDE.md\"}}' 2>&1 || echo \"exit \$?\"; done); ! echo \"\$out\" | grep -qE 'Traceback|exit [0-9]|decision|deny'"
expect "P12b hooks: an unknown subcommand exits 1, which Claude Code doesn't treat as a block" 1 "usage: checks.py" phook "$d" nope '{}'
expect "P12c hooks: settings.json turns a failing launcher into exit 1, never 2 (a block)" 0 "" bash -c "python3 -I -c 'import json, sys; cmds = [h[\"command\"] for e in json.load(open(sys.argv[1]))[\"hooks\"].values() for g in e for h in g[\"hooks\"] if \"checks.py\" in h[\"command\"]]; sys.exit(0 if cmds and all(c.endswith(\"|| exit 1\") for c in cmds) else 1)' '$repo/.claude/settings.json'"

# The implementer's done-gate (#565): the work tree to check is the one the agent edited (from its transcript's Edit calls), not
# the cwd. ptrans <transcript> <edited file> writes a one-line transcript; pgate <repo> <subcommand> <agent_type> <agent id>
# <transcript> <cwd> runs the hook for that subagent event in <repo>'s hooks (CLAUDE_PROJECT_DIR).
ptrans() { printf '{"type":"assistant","message":{"content":[{"type":"tool_use","name":"Edit","input":{"file_path":"%s"}}]}}\n' "$2" > "$1"; }
pgate() {
  local json; json=$(python3 -c 'import json,sys; print(json.dumps({"agent_type": sys.argv[1], "agent_id": sys.argv[2], "agent_transcript_path": sys.argv[3], "cwd": sys.argv[4]}))' "$3" "$4" "$5" "$6")
  phook "$1" "$2" "$json"
}
d=$(p gate-main); g=$(p gate-tree); ptrans "$work/gate.jsonl" "$g/src/A.cs"
rm -f "$g/.github/scripts/calls"; echo "class G {}" >> "$g/src/A.cs"
expect "P13 hooks subagent-stop: another agent type is never gated" 0 "" bash -c "$(declare -f phook pgate pcalls); out=\$(CHECK_EXIT=1 pgate '$d' subagent-stop reviewer r1 '$work/gate.jsonl' '$d') && [ -z \"\$out\" ] && [ -z \"\$(pcalls '$g')\" ]"
ptrans "$work/gate-clean.jsonl" "$d/src/A.cs"
expect "P13b hooks subagent-stop: an implementer whose work tree has no changed build input runs nothing" 0 "" bash -c "$(declare -f phook pgate pcalls); out=\$(CHECK_EXIT=1 pgate '$d' subagent-stop implementer i0 '$work/gate-clean.jsonl' '$d') && [ -z \"\$out\" ] && [ -z \"\$(pcalls '$d')\" ]"
expect "P13c hooks subagent-stop: a failing check blocks the stop, in the work tree the agent edited and not the cwd's" 0 "" bash -c "$(declare -f phook pgate pcalls); out=\$(CHECK_EXIT=1 pgate '$d' subagent-stop implementer i1 '$work/gate.jsonl' '$d') && grep -q '\"decision\": \"block\"' <<< \"\$out\" && grep -q 'STUB SUMMARY --fast --skip-if-passed --quiet' <<< \"\$out\" && grep -qx -- '--fast --skip-if-passed --quiet' <(pcalls '$g') && [ -z \"\$(pcalls '$d')\" ]"
expect "P13d hooks subagent-stop: the same failing tree at the next stop ends the loop (a message, no block)" 0 "systemMessage.*done-gate still fails" env CHECK_EXIT=1 bash -c "$(declare -f phook pgate); pgate '$d' subagent-stop implementer i1 '$work/gate.jsonl' '$d'"
expect "P13f hooks subagent-stop: a changing failing tree is sent back three times, then the fourth stop ends the loop" 0 "" bash -c "$(declare -f phook pgate); for t in t1 t2 t3; do out=\$(CHECK_EXIT=1 TREE=\$t pgate '$d' subagent-stop implementer i3 '$work/gate.jsonl' '$d') && grep -q '\"decision\": \"block\"' <<< \"\$out\" || exit 1; done; out=\$(CHECK_EXIT=1 TREE=t4 pgate '$d' subagent-stop implementer i3 '$work/gate.jsonl' '$d') && ! grep -q decision <<< \"\$out\" && grep -q 'done-gate still fails' <<< \"\$out\""
expect "P13g hooks subagent-stop: a passing check lets the agent stop, silently" 0 "" bash -c "$(declare -f phook pgate); out=\$(CHECK_EXIT=0 pgate '$d' subagent-stop implementer i4 '$work/gate.jsonl' '$d') && [ -z \"\$out\" ]"
g2=$(p gate-cwd); echo "class H {}" >> "$g2/src/A.cs"; echo '{"type":"user","message":{"content":"x"}}' > "$work/gate-none.jsonl"
expect "P13h hooks subagent-stop: a transcript with no edit (or an unreadable one) checks nothing, whatever the cwd's work tree holds" 0 "" bash -c "$(declare -f phook pgate pcalls); g2='$g2'; for t in '$work/no-such.jsonl' '$work/gate-none.jsonl'; do out=\$(CHECK_EXIT=1 pgate '$d' subagent-stop implementer i5 \"\$t\" \"\$g2/src\") && [ -z \"\$out\" ] || exit 1; done; [ -z \"\$(pcalls \"\$g2\")\" ]"
g3=$(p gate-old); rm "$g3/.github/scripts/check.py"; echo "class I {}" >> "$g3/src/A.cs"; ptrans "$work/gate-old.jsonl" "$g3/src/A.cs"
expect "P13i hooks subagent-stop: a work tree without check.py is not blocked and says why" 0 "systemMessage.*has no .github/scripts/check.py" env CHECK_EXIT=1 bash -c "$(declare -f phook pgate); pgate '$d' subagent-stop implementer i6 '$work/gate-old.jsonl' '$d'"
# The CodeQL part: for a .cs change once check.py passes, run codeql_local.py (a stub that logs and exits $CQ_EXIT), once per tree.
cq() { # cq <name> -> a repo with a stub codeql_local.py and a changed .cs file, and its transcript at $work/cq-<name>.jsonl
  local r; r=$(p "cq-$1"); printf 'import os, sys\nopen(os.path.join(os.path.dirname(__file__), "cq-calls"), "a").write("x\\n")\nprint("CODEQL STUB")\nsys.exit(int(os.environ.get("CQ_EXIT", "0")))\n' > "$r/.github/scripts/codeql_local.py"
  echo "class J {}" >> "$r/src/A.cs"; ptrans "$work/cq-$1.jsonl" "$r/src/A.cs"; echo "$r"
}
c=$(cq a)
expect "P13j hooks subagent-stop: a C# change with an unsuppressed CodeQL result (exit 1) blocks with its output" 0 "\"decision\": \"block\".*codeql_local.py. reports an unsuppressed result.*CODEQL STUB" env CQ_EXIT=1 bash -c "$(declare -f phook pgate); pgate '$d' subagent-stop implementer j1 '$work/cq-a.jsonl' '$d'"
c=$(cq b)
expect "P13k hooks subagent-stop: ... a clean CodeQL run passes, and runs once for the same tree" 0 "" bash -c "$(declare -f phook pgate); for n in 1 2; do out=\$(pgate '$d' subagent-stop implementer j2 '$work/cq-b.jsonl' '$d') && [ -z \"\$out\" ] || exit 1; done; [ \"\$(wc -l < '$c/.github/scripts/cq-calls')\" = 1 ]"
c=$(cq c)
expect "P13l hooks subagent-stop: CodeQL's exit 3 (no bundle, offline) is not a failure" 0 "" env CQ_EXIT=3 bash -c "$(declare -f phook pgate); out=\$(pgate '$d' subagent-stop implementer j3 '$work/cq-c.jsonl' '$d') && [ -z \"\$out\" ]"
c=$(cq d); git -C "$c" checkout -q -- src/A.cs; echo "# changed" >> "$c/Directory.Build.props"
expect "P13m hooks subagent-stop: a build input change without a .cs file doesn't run CodeQL" 0 "" env CQ_EXIT=1 bash -c "$(declare -f phook pgate); out=\$(pgate '$d' subagent-stop implementer j4 '$work/cq-d.jsonl' '$d') && [ -z \"\$out\" ] && [ ! -e '$c/.github/scripts/cq-calls' ]"
c=$(cq e)
expect "P13n hooks subagent-stop: a failing check.py blocks before CodeQL runs" 0 "STUB SUMMARY" env CHECK_EXIT=1 bash -c "$(declare -f phook pgate); pgate '$d' subagent-stop implementer j5 '$work/cq-e.jsonl' '$d'; [ ! -e '$c/.github/scripts/cq-calls' ]"
# CodeQL's exit 4: the agent's own codeql_local.py run holds the worktree's CodeQL lock, so the gate's run started nothing (#614).
c=$(cq f)
expect "P13q hooks subagent-stop: CodeQL's exit 4 (the agent's own run holds the lock) blocks, telling it to wait, and records no pass" 0 "" env CQ_EXIT=4 bash -c "$(declare -f phook pgate); out=\$(pgate '$d' subagent-stop implementer j6 '$work/cq-f.jsonl' '$d') && grep -q '\"decision\": \"block\"' <<< \"\$out\" && grep -q 'Your own .codeql_local.py. run is still going' <<< \"\$out\" && ! grep -q 'unsuppressed result' <<< \"\$out\" && [ ! -e '$c/.git/openurzednik-check/codeql' ]"
expect "P13r hooks subagent-stop: ... the same tree is blocked again while that run goes on (waiting isn't a failure to fix), then checked once it ends" 0 "" bash -c "$(declare -f phook pgate); out=\$(CQ_EXIT=4 pgate '$d' subagent-stop implementer j6 '$work/cq-f.jsonl' '$d') && grep -q '\"decision\": \"block\"' <<< \"\$out\" && grep -q 'Your own .codeql_local.py. run is still going' <<< \"\$out\" && out=\$(CQ_EXIT=0 pgate '$d' subagent-stop implementer j6 '$work/cq-f.jsonl' '$d') && [ -z \"\$out\" ] && [ \"\$(wc -l < '$c/.github/scripts/cq-calls')\" = 3 ]"
# The handback gate has only the common agent_id: post-edit records the work trees an implementer edited, per agent_id, and the gate looks
# the agent up there (an unknown id, or an agent that edited nothing, is never checked, and never in the cwd).
pedit() { phook "$1" post-edit "{\"agent_id\":\"$2\",\"agent_type\":\"$3\",\"tool_input\":{\"file_path\":\"$4\"}}"; }
pback() { phook "$1" subagent-handback "{\"agent_type\":\"implementer\",\"agent_id\":\"$2\",\"cwd\":\"$1\"}"; }
d4=$(p gate-reg); g4=$(p gate-reg-tree); echo "class K {}" >> "$g4/src/A.cs"
expect "P16 hooks subagent-handback: an agent_id nobody recorded edits for passes, without running anything" 0 "" bash -c "$(declare -f phook pback pcalls); out=\$(CHECK_EXIT=1 pback '$d4' unknown1) && [ -z \"\$out\" ] && [ -z \"\$(pcalls '$d4')\" ] && [ -z \"\$(pcalls '$g4')\" ]"
expect "P16b hooks post-edit: only the implementer's edits are recorded" 0 "" bash -c "$(declare -f phook pedit pback pcalls); pedit '$d4' r1 reviewer '$g4/src/A.cs'; pedit '$d4' '' implementer '$g4/src/A.cs'; out=\$(CHECK_EXIT=1 pback '$d4' r1) && [ -z \"\$out\" ] && [ -z \"\$(pcalls '$g4')\" ]"
expect "P16c hooks subagent-handback: a recorded agent is checked in the work tree it edited, not the cwd's, and a failure denies the report" 0 "" bash -c "$(declare -f phook pedit pback pcalls); pedit '$d4' h1 implementer '$g4/src/A.cs'; out=\$(CHECK_EXIT=1 pback '$d4' h1) && grep -q '\"permissionDecision\": \"deny\"' <<< \"\$out\" && grep -q 'STUB SUMMARY --fast --skip-if-passed --quiet' <<< \"\$out\" && grep -qx -- '--fast --skip-if-passed --quiet' <(pcalls '$g4') && [ -z \"\$(pcalls '$d4')\" ]"
expect "P16d hooks subagent-handback: a fourth deny never happens: three, then the report goes through with a message" 0 "" bash -c "$(declare -f phook pedit pback); pedit '$d4' h2 implementer '$g4/src/A.cs'; for t in t1 t2 t3; do out=\$(CHECK_EXIT=1 TREE=\$t pback '$d4' h2) && grep -q '\"permissionDecision\": \"deny\"' <<< \"\$out\" || exit 1; done; out=\$(CHECK_EXIT=1 TREE=t4 pback '$d4' h2) && ! grep -q 'deny' <<< \"\$out\" && grep -q 'done-gate still fails' <<< \"\$out\""
expect "P16e hooks: the handback and stop gates share one count of blocks per agent" 0 "" bash -c "$(declare -f phook pedit pback pgate); pedit '$d4' h3 implementer '$g4/src/A.cs'; out=\$(CHECK_EXIT=1 TREE=t1 pback '$d4' h3) && grep -q deny <<< \"\$out\" && out=\$(CHECK_EXIT=1 TREE=t2 pback '$d4' h3) && grep -q deny <<< \"\$out\" && out=\$(CHECK_EXIT=1 TREE=t3 pgate '$d4' subagent-stop implementer h3 '' '$d4') && grep -q '\"decision\": \"block\"' <<< \"\$out\" && out=\$(CHECK_EXIT=1 TREE=t4 pback '$d4' h3) && ! grep -q deny <<< \"\$out\" && grep -q 'done-gate still fails' <<< \"\$out\""
expect "P16f hooks subagent-handback: a passing check lets the report through silently; another agent type is never gated" 0 "" bash -c "$(declare -f phook pedit pback pgate); pedit '$d4' h4 implementer '$g4/src/A.cs'; out=\$(CHECK_EXIT=0 pback '$d4' h4) && [ -z \"\$out\" ] && out=\$(CHECK_EXIT=1 phook '$d4' subagent-handback '{\"agent_type\":\"reviewer\",\"agent_id\":\"h4\"}') && [ -z \"\$out\" ]"
# A held lock: `check.py --skip-if-passed` prints "SKIP  another check.py run" and exits 0 without checking, which isn't a pass.
lockout='SKIP  another check.py run (pid 1): not started, so the two builds do not collide'
expect "P16g hooks subagent-handback: a work tree whose check.py run holds the lock isn't passed: the report is denied until it ends" 0 "" bash -c "$(declare -f phook pedit pback); pedit '$d4' h5 implementer '$g4/src/A.cs'; out=\$(CHECK_EXIT=0 CHECK_OUT='$lockout' pback '$d4' h5) && grep -q '\"permissionDecision\": \"deny\"' <<< \"\$out\" && grep -q 'Another .check.py. run is still going' <<< \"\$out\""
expect "P16h hooks: ... the same tree again is denied again (waiting isn't a failure to fix), up to the three attempts" 0 "" bash -c "$(declare -f phook pedit pback pgate); pedit '$d4' h6 implementer '$g4/src/A.cs'; for n in 1 2 3; do out=\$(CHECK_EXIT=0 CHECK_OUT='$lockout' pback '$d4' h6) && grep -q deny <<< \"\$out\" || exit 1; done; out=\$(CHECK_EXIT=0 CHECK_OUT='$lockout' pgate '$d4' subagent-stop implementer h6 '' '$d4') && ! grep -q 'decision' <<< \"\$out\" && grep -q 'done-gate still fails' <<< \"\$out\""
expect "P16i hooks subagent-stop: ... and a stop in the same state is blocked, not passed" 0 "\"decision\": \"block\".*Another .check.py. run is still going" env CHECK_EXIT=0 CHECK_OUT="$lockout" bash -c "$(declare -f phook pgate); pgate '$d4' subagent-stop implementer h7 '$work/gate.jsonl' '$d4'; true"
# The read-only agents' Bash guard (the reviewer, the designer; #571 renamed it from reviewer-bash): read-only git, the issue
# (project.py show --json by its relative path from the project root, #640; gh issue view) and a GET of a dotnet/ file at a commit or a docs page pass; everything else is denied.
# pguard <repo> <command> [cwd]: the guard's answer to the command, with the event's cwd (no cwd in the event without one)
pguard() { phook "$1" read-only-bash "$(python3 -I -c 'import json, sys; print(json.dumps({"tool_input": {"command": sys.argv[1]}, **({"cwd": sys.argv[2]} if len(sys.argv) > 2 else {})}))' "${@:2}")"; }
sha=$(printf 'a%.0s' {1..40})
dg=$(p guard); git -C "$dg" worktree add -q -b reviewed "$work/p guard-wt"; git -C "$dg" worktree add -q -b nested "$dg/.claude/worktrees/nested"; ln -s "$dg" "$work/p guard-link"; mkdir "$work/no-repo"
# $gw: a worktree whose path has no space (the guard takes no quotes); $gw/evil: a bare repository's layout, as a reviewed branch can bring it
gw="$work/guard-root"; git -C "$dg" worktree add -q -b guard-root "$gw"; git init -q "$work/guard-main"; ln -s "$gw" "$work/guard-root-link"; ln -s "$gw/evil" "$work/guard-evil-link"
git -C "$dg" update-ref refs/remotes/origin/develop HEAD; git -C "$dg" tag blob-tag "$(git -C "$dg" rev-parse HEAD:CLAUDE.md)"; echo "untracked" > "$gw/local.txt"
mkdir -p "$gw/evil/objects" "$gw/evil/refs" "$gw/evil/sub"; echo "ref: refs/heads/main" > "$gw/evil/HEAD"; printf '[core]\n\trepositoryformatversion = 0\n' > "$gw/evil/config"
for cmd in "uv run .github/scripts/project.py show 565 --json" "uv run .github/scripts/project.py show 565 --json --repo milten89/OpenUrzednik.NET" "git diff origin/develop...HEAD" "git log --oneline -5" "git show HEAD:src/A.cs" "git status --short" "git merge-base HEAD origin/develop" "git fetch origin" "git -C $gw diff origin/develop...feature/x" "git -C $gw fetch origin" "gh issue view 565 --comments" "gh issue view 565 -R milten89/OpenUrzednik.NET" "gh issue view 565 -R milten89/OpenUrzednik.NET --comments" "gh issue view 565 --comments -R milten89/OpenUrzednik.NET" "git log --oneline --no-ext-diff" "git -C $gw diff origin/develop...HEAD --stat" "git diff --diff-filter=A --output-indicator-new=x" "git log --format=%H --reverse" "git log --format=%gd" "git show origin/develop:./src/A.cs" "git show --cc HEAD" "git rev-parse --show-toplevel" "git branch --show-current" "git -C $gw branch --show-current" "curl -s https://code.claude.com/docs/en/hooks.md" "curl -sL https://learn.microsoft.com/dotnet/api/system.index" "curl -s https://raw.githubusercontent.com/dotnet/runtime/$sha/src/libraries/X.cs" "curl -s https://raw.githubusercontent.com/dotnet/runtime/$sha/src/.config/System.Index..Range.Tests.cs" "curl -s https://learn.microsoft.com/dotnet/api/system.index.-ctor" "curl -s https://code.claude.com/docs/en/a%20b..c.md"; do
  expect "P14 hooks read-only-bash: allows $cmd" 0 "\"permissionDecision\": \"allow\"" pguard "$d" "$cmd" "$d"
done
for cmd in "curl -s https://raw.githubusercontent.com/dotnet/runtime/$sha/../../../o/r/main/x" "curl -s https://raw.githubusercontent.com/dotnet/runtime/$sha/src/./x" "curl -s https://raw.githubusercontent.com/dotnet/runtime/$sha/src/.." "curl -s https://raw.githubusercontent.com/dotnet/../$sha/x" "curl -s https://code.claude.com/docs/../x" "curl -s https://learn.microsoft.com/a/%2e%2E/b" "curl -s https://learn.microsoft.com/a/.%2e/b" "curl -s https://learn.microsoft.com/a/%2e/b" "curl -s https://learn.microsoft.com/a/..%2fb" "curl -s https://learn.microsoft.com/a/..%5Cb" "curl -s https://learn.microsoft.com/a/%252e%252e/b" "uv run .github/scripts/project.py show 565" "uv run .github/scripts/project.py status 565 Done --json" "uv run .github/scripts/project.py note 565 --file x" "uv run .github/scripts/project.py triage 565 --json" "uv run .github/scripts/project.py show 565 --json --project o/1" "uv run .github/scripts/project.py show 565 --json --repo o/r --dry-run" "uv run .github/scripts/project.py show 565 --json --repo --help/x" "uv run .github/scripts/project.py show x --json" "uv run --with evil .github/scripts/project.py show 565 --json" "uv run .github/scripts/project.py show 565 --json; id" "uv run .github/scripts/project.py show 565 --json && id" "uv run .github/scripts/project.py show 565 --json > x" "uv run .github/scripts/project.py show 565 --json"$'\n'"id" "uv run /w/repo/.github/scripts/project.py show 565 --json" "uv run ../wt/.github/scripts/project.py show 565 --json" "uv run --directory /w/repo .github/scripts/project.py show 565 --json" "cd /w/repo && uv run .github/scripts/project.py show 565 --json" "uv run .github/scripts/projectXpy show 565 --json" "python .github/scripts/project.py show 565 --json" "rm -rf src" "git diff > x.patch" "git diff && rm x" "git diff; ls" "git diff --output=x" "git push origin HEAD" "git checkout main" "git -c core.pager=x log" "git log \$(id)" "git diff \`id\`" "git fetch origin main" "curl -s https://example.com/x" "curl -s -o x https://raw.githubusercontent.com/dotnet/runtime/$sha/x" "curl -s https://raw.githubusercontent.com/dotnet/runtime/main/x" "uv run .github/scripts/check.py" "git status | sh" "git diff --out''put=x" "git diff \"--ext\"-diff" "git diff --outp=x" "git -C $gw diff --output=y" "git log --ext=1" "git diff *" "git diff --outpu?=x" "git diff --outpu[t]=x" "git diff -- src/*.cs" "git -C $gw* log" "git cat-file --filters HEAD:README.md" "git cat-file --filte HEAD:README.md" "git log --show-signature" "git log --show-sig" "git log --format=%GS" "git log --format=%G?" "git log --format=%+GS" "git log --pretty=tformat:%H%-GK" "git diff --help" "git log --hel" "git show --remerge-diff HEAD" "git show --diff-merges=remerge HEAD" "git branch --show-current --no-show-current -D x" "git -C $gw branch --show-current --no-show-current x" "git -C \$(id) log" "git -C -c x log" "cd /w/repo && git log" "git -C $gw push" "gh issue view 565 --web" "gh issue edit 565" "gh issue view 565; id" "curl -s -o x https://learn.microsoft.com/a" "curl https://code.claude.com/docs/en/hooks.md" "curl -s https://code.claude.com.evil.test/docs/x" "curl -s https://learn.microsoft.com/a?x=1&y=2" "curl -s -X POST https://learn.microsoft.com/a"; do
  expect "P14b hooks read-only-bash: denies $cmd" 0 "\"permissionDecision\": \"deny\".*agent is read-only" pguard "$d" "$cmd" "$d"
done
expect "P14j hooks read-only-bash: the deny message says that wildcards aren't allowed and what to use instead" 0 "no quotes, wildcards.*name the folder.*Glob and Grep" pguard "$d" "git diff -- src/*.cs" "$d"
# The known forms that print a file outside the work tree or an untracked one are denied (#651). These cases run with $gw as the root.
expect "P14q git prints an untracked file next to a blob, so git diff takes only commits there" 0 "^.untracked$" git -C "$gw" diff HEAD:CLAUDE.md -- local.txt
expect "P14r git blame quotes the lines of an --ignore-revs-file, so the option is denied" 128 "untracked" git -C "$gw" blame --ignore-revs-file local.txt CLAUDE.md
for args in "" "--stat" "HEAD" "--cached" "-- src" "-- src/A.cs CLAUDE.md" "src" "HEAD -- src/A.cs" "HEAD~0 -- src" "origin/develop -- src/A.cs" "--name-only origin/develop...HEAD -- src" "origin/develop..guard-root -- src" "origin/develop.. -- src" "...origin/develop -- src" "HEAD origin/develop" "--merge-base origin/develop -- src" "--no-indent-heuristic -Sclass HEAD -- src"; do
  expect "P14s hooks read-only-bash: allows git diff $args" 0 "\"permissionDecision\": \"allow\"" pguard "$d" "git diff $args" "$gw"
done
blob=$(git -C "$gw" rev-parse HEAD:CLAUDE.md); git -C "$gw" update-ref refs/tags/-blob "$blob"
expect "P14y git reads a word that starts with - as a revision after --end-of-options and --default" 0 "" bash -c "git -C '$gw' diff --end-of-options -blob -- local.txt | grep -q '^+untracked' && git -C '$gw' diff --default -blob local.txt | grep -q '^+untracked'"
for args in "--no-index CLAUDE.md local.txt" "--no-inde CLAUDE.md local.txt" "CLAUDE.md ../o.txt" "-- CLAUDE.md ../o.txt" "HEAD ../o.txt" "CLAUDE.md /etc/hostname" "-- CLAUDE.md /etc/hostname" "-- CLAUDE.md ~/o.txt" "-- CLAUDE.md C:/o.txt" "-- CLAUDE.md C:o.txt" "-- src/../../o.txt CLAUDE.md" "-- CLAUDE.md .." \
  "HEAD:CLAUDE.md local.txt" "HEAD:CLAUDE.md -- local.txt" ":CLAUDE.md -- local.txt" "HEAD:./CLAUDE.md -- local.txt" "$blob -- local.txt" "^$blob -- local.txt" "$blob..$blob -- local.txt" "blob-tag -- local.txt" "HEAD HEAD:CLAUDE.md -- local.txt" "--not HEAD:CLAUDE.md -- local.txt" "--stat HEAD:CLAUDE.md"$'\t'"-- local.txt" \
  "--tags -- local.txt" "--glob=refs/tags -- local.txt" "--glob refs/tags -- local.txt" "--all -- local.txt" "--indexed-objects -- local.txt" "--end-of-options HEAD:CLAUDE.md -- local.txt" "HEAD local.txt" "no-such-rev -- src" "HEAD..--all -- src" \
  "--end-of-options -x-1-g${blob:0:12} -- local.txt" "--end-of-options -blob -- local.txt" "--default -x-1-g${blob:0:12} -- local.txt" "--default -blob local.txt" "--defau -blob local.txt" \
  "-- 1:x CLAUDE.md" "-- ::x CLAUDE.md" "-- €:x CLAUDE.md" "-- éé:x CLAUDE.md" "-- a=~/x CLAUDE.md" "-- a=b:~/x CLAUDE.md" "--stdin" "--std"; do
  expect "P14t hooks read-only-bash: denies git diff $args" 0 "\"permissionDecision\": \"deny\"" pguard "$d" "git diff $args" "$gw"
done
: > "$gw/blob-tag^{commit}"
expect "P14u hooks read-only-bash: ... also when the branch has a file named like the guard's question to git" 0 "\"permissionDecision\": \"deny\"" pguard "$d" "git diff blob-tag -- local.txt" "$gw"
rm "$gw/blob-tag^{commit}"
# A tracked file with that name: git then resolves HEAD:CLAUDE.md^{commit} and :CLAUDE.md^{commit}, so a revision with a colon never gets to the question.
gf="$work/guard-named"; git -C "$dg" worktree add -q -b guard-named "$gf"; echo "untracked" > "$gf/local.txt"; echo x > "$gf/CLAUDE.md^{commit}"
git -C "$gf" add "CLAUDE.md^{commit}"; git -C "$gf" -c user.name=t -c user.email=t@t commit -qm named
expect "P14z git resolves HEAD:CLAUDE.md^{commit} when the branch tracks a file of that name" 0 "" git -C "$gf" rev-parse "HEAD:CLAUDE.md^{commit}" ":CLAUDE.md^{commit}" --
for args in "HEAD:CLAUDE.md -- local.txt" ":CLAUDE.md -- local.txt" "HEAD..HEAD:CLAUDE.md -- local.txt"; do
  expect "P14aa hooks read-only-bash: ... and denies git diff $args there" 0 "\"permissionDecision\": \"deny\"" pguard "$d" "git diff $args" "$gf"
done
for cmd in "git log --stdin" "git blame --stdin CLAUDE.md" "git log -- ~/x" "git log -- a=~/x" "git status "$'\r'"x" "git status "$'\x01'; do
  expect "P14ab hooks read-only-bash: denies $(printf '%q' "$cmd"): a revision the guard can't see, or text Bash changes after the check" 0 "\"permissionDecision\": \"deny\"" pguard "$d" "$cmd" "$gw"
done
expect "P14v hooks read-only-bash: denies git diff where git rejects the repository's owner and compares plain files, but allows git status" 0 "" env GIT_TEST_ASSUME_DIFFERENT_OWNER=1 GIT_CONFIG_GLOBAL=/dev/null GIT_CONFIG_SYSTEM=/dev/null bash -c "$(declare -f phook pguard); pguard '$d' 'git diff -- CLAUDE.md local.txt' '$gw' | grep -q '\"permissionDecision\": \"deny\"' && pguard '$d' 'git status' '$gw' | grep -q '\"permissionDecision\": \"allow\"'"
for args in "CLAUDE.md" "-w -L1,1 HEAD -- CLAUDE.md" "-s --since=2020-01-01 CLAUDE.md"; do
  expect "P14w hooks read-only-bash: allows git blame $args" 0 "\"permissionDecision\": \"allow\"" pguard "$d" "git blame $args" "$gw"
done
for args in "--contents local.txt CLAUDE.md" "--conten=local.txt CLAUDE.md" "--ignore-revs-file local.txt CLAUDE.md" "--ignore-revs-f=local.txt CLAUDE.md" "-S local.txt CLAUDE.md" "-Slocal.txt CLAUDE.md" "-wSlocal.txt CLAUDE.md"; do
  expect "P14x hooks read-only-bash: denies git blame $args" 0 "\"permissionDecision\": \"deny\"" pguard "$d" "git blame $args" "$gw"
done
# git starts only in a folder with its own .git (#651): elsewhere it can take a folder of the branch for a bare repository and read its config.
expect "P14k git takes a folder of the work tree laid out as a bare repository for the repository, also from below it" 0 "guard-root/evil$" git -c safe.bareRepository=all -C "$gw/evil/sub" rev-parse --absolute-git-dir
expect "P14l git refuses to track a .git entry, so a branch can't bring one" 128 "nvalid path" git -C "$gw" update-index --add --cacheinfo "100644,$(git -C "$gw" rev-parse HEAD:CLAUDE.md),evil/.git"
for path in "$gw" "$gw/" "$gw/evil/.." "$work/guard-main" "$work/guard-root-link"; do
  expect "P14m hooks read-only-bash: allows git -C '${path#"$work/"}', a work tree's root, from any cwd" 0 "\"permissionDecision\": \"allow\"" pguard "$d" "git -C $path status" "$work/no-repo"
done
for path in "$gw/evil" "$gw/evil/sub" "$gw/evil/../evil" "$work/guard-evil-link" "$gw/src" "$work/no-repo" "$work/no-such-folder" "." "../guard-root" "~/x"; do
  expect "P14n hooks read-only-bash: denies git -C '${path#"$work/"}', not the absolute path of a work tree's root" 0 "\"permissionDecision\": \"deny\".*absolute path of a work tree's root" pguard "$d" "git -C $path status" "$gw"
done
for cwd in "$gw/evil" "$gw/evil/sub" "$gw/src" "$work/no-repo" "" "."; do
  # From a root as the process's own cwd, so an empty or relative cwd in the event can't pass by resolving to it.
  expect "P14o hooks read-only-bash: denies git without -C from the cwd '${cwd#"$work/"}'" 0 "\"permissionDecision\": \"deny\"" bash -c "$(declare -f phook pguard); cd '$gw' && pguard '$d' 'git status' '$cwd'"
done
expect "P14p hooks read-only-bash: ... and when the event has no cwd, but allows git -C <root> then" 0 "" bash -c "$(declare -f phook pguard); cd '$gw' && pguard '$d' 'git status' | grep -q '\"permissionDecision\": \"deny\"' && pguard '$d' 'git -C $gw status' | grep -q '\"permissionDecision\": \"allow\"'"
# On Linux //tmp is /tmp, so without the check for network paths these would pass.
for path in "/$gw" "//$gw"; do
  expect "P14ac hooks read-only-bash: denies git -C '${path/"$work/"/…/}', a path that starts like a network share" 0 "\"permissionDecision\": \"deny\".*not on a network share" pguard "$d" "git -C $path status" "$gw"
  expect "P14ad hooks read-only-bash: ... and git without -C from that cwd" 0 "\"permissionDecision\": \"deny\"" pguard "$d" "git status" "$path"
done
# The issue script's path is relative, so it passes only from the root of CLAUDE_PROJECT_DIR's checkout (#640); git passes from any work tree's root and gh from anywhere.
show="uv run .github/scripts/project.py show 565 --json"
expect "P14e hooks read-only-bash: allows the issue script from a symlink to the project root" 0 "\"permissionDecision\": \"allow\"" pguard "$dg" "$show" "$work/p guard-link"
for cwd in "$work/p guard-wt" "$dg/.claude/worktrees/nested" "$work/no-repo" "$dg/src" "$work/no-such-folder" "" "."; do
  # From the project root as the process's own cwd, so an empty or relative cwd in the event can't pass by resolving to it.
  expect "P14f hooks read-only-bash: denies the issue script from the cwd '${cwd#"$work/"}' and names gh issue view" 0 "\"permissionDecision\": \"deny\".*gh issue view <n> --comments" bash -c "$(declare -f phook pguard); cd '$dg' && pguard '$dg' '$show' '$cwd'"
done
expect "P14g hooks read-only-bash: denies the issue script when the event has no cwd" 0 "\"permissionDecision\": \"deny\"" bash -c "$(declare -f phook pguard); cd '$dg' && pguard '$dg' '$show'"
expect "P14h hooks read-only-bash: ... or a cwd that isn't a string" 0 "\"permissionDecision\": \"deny\"" phook "$dg" read-only-bash "{\"tool_input\":{\"command\":\"$show\"},\"cwd\":null}"
expect "P14i hooks read-only-bash: allows gh issue view from another worktree and without a cwd, and git status from another worktree" 0 "" bash -c "$(declare -f phook pguard); gh='gh issue view 565 --comments'; pguard '$dg' \"\$gh\" '$work/p guard-wt' | grep -q '\"permissionDecision\": \"allow\"' && pguard '$dg' \"\$gh\" | grep -q '\"permissionDecision\": \"allow\"' && pguard '$dg' 'git status' '$work/p guard-wt' | grep -q '\"permissionDecision\": \"allow\"'"
expect "P15 hooks: settings.json gates the implementer and the mutation-tester on SubagentStop and on their SubagentHandback; the reviewer's own hook guards its Bash with a timeout and onFailure block" 0 "" bash -c "python3 -I -c 'import json, re, sys, yaml
s = json.load(open(sys.argv[1]))[\"hooks\"]
stop = [h[\"command\"] for g in s[\"SubagentStop\"] if sorted(m.strip() for m in g.get(\"matcher\", \"\").split(\"|\")) == [\"implementer\", \"mutation-tester\"] for h in g[\"hooks\"]]
back = [h[\"command\"] for g in s.get(\"PreToolUse\", []) if g.get(\"matcher\") == \"SubagentHandback\" for h in g[\"hooks\"]]
hook = yaml.safe_load(open(sys.argv[2], encoding=\"utf-8\").read().split(\"---\")[1])[\"hooks\"][\"PreToolUse\"][0][\"hooks\"][0]
ok = len(stop) == 1 and \" subagent-stop \" in stop[0] and len(back) == 1 and \" subagent-handback \" in back[0] and hook.get(\"onFailure\") == \"block\" and 0 < hook.get(\"timeout\", 0) <= 30 and re.search(r\"checks\\.py\\S* read-only-bash \\|\\| \\{ .*exit 2; \\}\", hook[\"command\"])
sys.exit(0 if ok else 1)' '$repo/.claude/settings.json' '$repo/.claude/agents/reviewer.md'"
expect "P14c hooks read-only-bash: input it can't read is denied, not allowed (it fails closed)" 0 "\"permissionDecision\": \"deny\"" phook "$d" read-only-bash 'not json'
expect "P14d hooks: the old name reviewer-bash still runs the guard: it allows a read-only command, denies a write and fails closed" 0 "" bash -c "$(declare -f phook); phook '$d' reviewer-bash '{\"tool_input\":{\"command\":\"git status\"},\"cwd\":\"$d\"}' | grep -q '\"permissionDecision\": \"allow\"' && phook '$d' reviewer-bash '{\"tool_input\":{\"command\":\"git push origin HEAD\"}}' | grep -q '\"permissionDecision\": \"deny\"' && phook '$d' reviewer-bash 'not json' | grep -q '\"permissionDecision\": \"deny\"'"
# fm <agent file> <python expression over the frontmatter `f`>: prints the expression's value (the agents' frontmatter is YAML).
fm() { python3 -I -c 'import sys, yaml; f = yaml.safe_load(open(sys.argv[1], encoding="utf-8").read().split("---")[1]); print(eval(sys.argv[2]))' "$1" "$2"; }
for agent in reviewer designer; do
  expect "P15b hooks: the $agent's hook command exits 2 (a block) when the guard can't run" 2 "Bash guard could not run" bash -c "$(declare -f fm); cmd=\$(fm '$repo/.claude/agents/$agent.md' 'f[\"hooks\"][\"PreToolUse\"][0][\"hooks\"][0][\"command\"]') && CLAUDE_PROJECT_DIR='$work/no-such-project' bash -c \"\$cmd\" < /dev/null"
done
expect "P15c hooks: the designer is read-only: its own hook guards its Bash with read-only-bash, a timeout and onFailure block, and it has no Edit or Write" 0 "^ok$" fm "$repo/.claude/agents/designer.md" '"ok" if (lambda h, tools: f["hooks"]["PreToolUse"][0]["matcher"] == "Bash" and h.get("onFailure") == "block" and 0 < h.get("timeout", 0) <= 30 and __import__("re").search(r"checks\.py\S* read-only-bash \|\| \{ .*exit 2; \}", h["command"]) and not {"Edit", "Write", "MultiEdit", "NotebookEdit"} & tools)(f["hooks"]["PreToolUse"][0]["hooks"][0], {t.strip() for t in f["tools"].split(",")}) else "bad"'
expect "P15d hooks: the mutation-tester's gate is in settings.json, not in its frontmatter (an untrusted folder or a -p session skips frontmatter hooks)" 0 "^ok$" fm "$repo/.claude/agents/mutation-tester.md" '"ok" if "hooks" not in f else "bad"'
# The mutation-tester is gated like the implementer (#571): on SubagentStop from its transcript, and on its handback from the edits post-edit recorded.
expect "P13o hooks subagent-stop: a mutation-tester's failing check blocks the stop, in the work tree it edited" 0 "" bash -c "$(declare -f phook pgate pcalls); rm -f '$g/.github/scripts/calls'; out=\$(CHECK_EXIT=1 TREE=m1 pgate '$d4' subagent-stop mutation-tester m1 '$work/gate.jsonl' '$d4') && grep -q '\"decision\": \"block\"' <<< \"\$out\" && grep -qx -- '--fast --skip-if-passed --quiet' <(pcalls '$g')"
expect "P13p hooks subagent-stop: ... and the same failing tree again ends its loop with a message naming it" 0 "systemMessage.*The mutation-tester's done-gate still fails" env CHECK_EXIT=1 TREE=m1 bash -c "$(declare -f phook pgate); pgate '$d4' subagent-stop mutation-tester m1 '$work/gate.jsonl' '$d4'"
expect "P16j hooks subagent-handback: a mutation-tester's edits are recorded and its report is denied on a failing check" 0 "" bash -c "$(declare -f phook pedit pcalls); pedit '$d4' mt1 mutation-tester '$g4/src/A.cs'; out=\$(CHECK_EXIT=1 TREE=m2 phook '$d4' subagent-handback '{\"agent_type\":\"mutation-tester\",\"agent_id\":\"mt1\",\"cwd\":\"$d4\"}') && grep -q '\"permissionDecision\": \"deny\"' <<< \"\$out\" && grep -qx -- '--fast --skip-if-passed --quiet' <(pcalls '$g4')"

# ---------- Q: .github/scripts/install-hooks.py (the opt-in pre-push hook), in generated git repos ----------
inst="$repo/.github/scripts/install-hooks.py"
q() { local d="$work/q $1"; rm -rf "$d"; mkdir -p "$d/.github/scripts"; cp "$inst" "$d/.github/scripts/"; git -C "$d" init -q; echo "$d"; }
qinst() { python3 -I -B "$1/.github/scripts/install-hooks.py" "${@:2}"; }
d=$(q fresh)
expect "Q1 install-hooks: writes an executable pre-push hook with its marker" 0 "installed .*pre-push" bash -c "$(declare -f qinst); qinst '$d' && [ -x '$d/.git/hooks/pre-push' ] && grep -q 'written by .github/scripts/install-hooks.py' '$d/.git/hooks/pre-push'"
expect "Q2 install-hooks: a re-run updates its own hook" 0 "updated .*pre-push" qinst "$d"
printf 'import sys\nprint("CHECK", *sys.argv[1:])\n' > "$d/.github/scripts/check.py"
expect "Q3 install-hooks: the hook runs check.py --fast --skip-if-passed (python3 when uv is missing)" 0 "CHECK --fast --skip-if-passed" bash -c "cd '$d' && PATH=/usr/bin:/bin sh .git/hooks/pre-push"
d=$(q foreign); printf '#!/bin/sh\necho mine\n' > "$d/.git/hooks/pre-push"
expect "Q4 install-hooks: a foreign pre-push hook is left alone" 1 "wasn.t written by this script" bash -c "$(declare -f qinst); qinst '$d'; code=\$?; grep -q mine '$d/.git/hooks/pre-push' || exit 9; exit \$code"
expect "Q4b install-hooks: ... and --uninstall doesn't remove it" 0 "is not ours" bash -c "$(declare -f qinst); qinst '$d' --uninstall && grep -q mine '$d/.git/hooks/pre-push'"
expect "Q5 install-hooks: --force replaces it" 0 "installed" qinst "$d" --force
expect "Q5b install-hooks: --uninstall removes its own hook" 0 "removed" bash -c "$(declare -f qinst); qinst '$d' --uninstall && [ ! -e '$d/.git/hooks/pre-push' ]"
expect "Q6 install-hooks: outside a git repository fails" 2 "not a git repository" bash -c "mkdir -p '$work/q nogit/.github/scripts' && cp '$inst' '$work/q nogit/.github/scripts/' && GIT_CEILING_DIRECTORIES='$work' python3 -I -B '$work/q nogit/.github/scripts/install-hooks.py'"
expect "Q7 install-hooks: --force and --uninstall together are a usage error" 2 "not allowed with" qinst "$d" --force --uninstall
d=$(q hookspath); mkdir -p "$work/q managed"; printf '#!/bin/sh\necho managed\n' > "$work/q managed/pre-push"; git -C "$d" config core.hooksPath "$work/q managed"
expect "Q8 install-hooks: with core.hooksPath set, writes .git/hooks and leaves that folder alone" 0 "note: core.hooksPath is" bash -c "$(declare -f qinst); qinst '$d' && [ -x '$d/.git/hooks/pre-push' ] && grep -qx 'echo managed' '$work/q managed/pre-push'"

# ---------- R: .github/scripts/codeql_local.py (check.py --full's CodeQL step), with a stub CodeQL CLI and no network ----------
cql="$repo/.github/scripts/codeql_local.py"
rsha=536ab0cf61cdc964bbc218ac93b5274e7c297b2c
# The stub CLI logs its calls to $RLOG, lists the files of --source-root in $RLOG.src, fails `database create` with exit 5 when
# RCREATEFAIL is set, sleeps $RSLEEP seconds in it when set (a run still going), and copies $RSARIF to analyze's --output.
mkdir -p "$work/rbin"
cat > "$work/rbin/codeql" <<'STUB'
#!/usr/bin/env bash
echo "$*" >> "$RLOG"
case "$2" in
  create)
    [ -n "${RCREATEFAIL:-}" ] && exit 5
    [ -n "${RSLEEP:-}" ] && sleep "$RSLEEP"
    for a in "$@"; do case "$a" in --source-root=*) (cd "${a#--source-root=}" && find . -type f | sort) > "$RLOG.src" ;; esac; done
    mkdir -p "$3" ;;
  analyze)
    for a in "$@"; do case "$a" in --output=*) cp "$RSARIF" "${a#--output=}" ;; esac; done ;;
esac
exit 0
STUB
chmod +x "$work/rbin/codeql"
# rsarif <file> <suppressed: 0|1>: a SARIF log with one cs/unsafe-year-construction result at src/A.cs:3
rsarif() {
  local supp=""; [ "$2" = 1 ] && supp=', "suppressions": [{"kind": "inSource"}]'
  printf '{"runs": [{"results": [{"ruleId": "cs/unsafe-year-construction", "message": {"text": "Unsafe year argument"}, "locations": [{"physicalLocation": {"artifactLocation": {"uri": "src/A.cs"}, "region": {"startLine": 3}}}]%s}]}]}\n' "$supp" > "$1"
}
# r <name> -> a git repo with the script (and check.py, whose lock it takes), a workflow pinning codeql-action, the config, a C#
# file and ignored build output
r() {
  local d="$work/r $1"; rm -rf "$d"; mkdir -p "$d/.github/scripts" "$d/.github/workflows" "$d/.github/codeql" "$d/src/bin" "$d/artifacts"
  cp "$cql" "$repo/.github/scripts/check.py" "$d/.github/scripts/"
  printf 'jobs:\n  analyze:\n    steps:\n    - uses: github/codeql-action/init@%s # v4\n' "$rsha" > "$d/.github/workflows/codeql.yml"
  printf 'name: test\n' > "$d/.github/codeql/codeql-config.yml"
  printf 'class A\n{\n}\n' > "$d/src/A.cs"; echo 'built' > "$d/src/bin/Out.cs"; echo 'old' > "$d/artifacts/old.cs"
  printf 'bin/\nartifacts/\n' > "$d/.gitignore"
  git -C "$d" init -q && git -C "$d" -c user.name=t -c user.email=t@t add -A && git -C "$d" -c user.name=t -c user.email=t@t commit -qm base
  echo "untracked" > "$d/src/New.cs"
  echo "$d"
}
# rrun <repo> [env...]: the script with the stub CLI, a cache in the work folder and unreachable download hosts
rrun() { local d="$1"; shift; env CODEQL_LOCAL_CLI="$work/rbin/codeql" CODEQL_LOCAL_CACHE="$work/r cache" RLOG="$work/r-log" \
  CODEQL_LOCAL_RAW_BASE=http://127.0.0.1:9 CODEQL_LOCAL_RELEASE_BASE=http://127.0.0.1:9 "$@" python3 -I -B "$d/.github/scripts/codeql_local.py"; }
rsarif "$work/r-suppressed.sarif" 1; rsarif "$work/r-open.sarif" 0
d=$(r normal)
expect "R1 codeql: a suppressed result passes" 0 "0 unsuppressed, 1 suppressed" rrun "$d" RSARIF="$work/r-suppressed.sarif"
expect "R1b codeql: the database is built without a build, with the shared config and the cached dependency folder" 0 "" bash -c "grep -q -- 'database create .*--language=csharp --build-mode=none .*--codescanning-config=.*codeql-config.yml -O csharp.buildless_dependency_dir=$work/r cache/buildless-dependencies' '$work/r-log'"
expect "R1c codeql: the analysis names no queries, so the config's run" 0 "" bash -c "grep 'database analyze' '$work/r-log' | tail -1 | grep -q -- '--format=sarif-latest --output=.*csharp.sarif --threads=0\$'"
expect "R1d codeql: the copy holds tracked and untracked files, not ignored ones" 0 "" bash -c "grep -qx './src/A.cs' '$work/r-log.src' && grep -qx './src/New.cs' '$work/r-log.src' && ! grep -qE 'bin/Out.cs|artifacts/old.cs' '$work/r-log.src'"
expect "R2 codeql: an unsuppressed result fails and is listed with its place and query" 1 "src/A.cs:3  cs/unsafe-year-construction  Unsafe year argument" rrun "$d" RSARIF="$work/r-open.sarif"
expect "R2b codeql: ... with the way to suppress it" 1 "codeql\[<query id>\] <reason>" rrun "$d" RSARIF="$work/r-open.sarif"
expect "R3 codeql: a re-run over an existing database and copy gives the same result" 0 "0 unsuppressed, 1 suppressed" rrun "$d" RSARIF="$work/r-suppressed.sarif"
expect "R4 codeql: a failing database create fails the step" 1 "FAIL: exit code 5" rrun "$d" RSARIF="$work/r-open.sarif" RCREATEFAIL=1
expect "R5 codeql: offline with an empty cache is exit 3 (SKIP), not a failure" 3 "SKIP: the CodeQL bundle is unavailable" rrun "$d" CODEQL_LOCAL_CLI= CODEQL_LOCAL_CACHE="$work/r empty cache"
# A local HTTP server that answers every GET with the status named by the path's first segment (/404/...), and a defaults.json body.
cat > "$work/rserver.py" <<'PY'
import http.server, sys
class Handler(http.server.BaseHTTPRequestHandler):
    def do_GET(self):
        body = b'{"bundleVersion": "codeql-bundle-v9.9.9"}'
        self.send_response(int(self.path.split("/")[1]))
        self.send_header("Content-Length", str(len(body)))
        self.end_headers()
        self.wfile.write(body)
    def log_message(self, *args):
        pass
server = http.server.HTTPServer(("127.0.0.1", 0), Handler)
open(sys.argv[1], "w").write(str(server.server_address[1]))
server.serve_forever()
PY
rm -f "$work/rport"; python3 -I -B "$work/rserver.py" "$work/rport" & rserver=$!
for _ in $(seq 50); do [ -s "$work/rport" ] && break; sleep 0.1; done
rhost="http://127.0.0.1:$(cat "$work/rport" 2>/dev/null)"
expect "R5b codeql: an HTTP 404 (a missing asset) fails, it isn't SKIP" 1 "FAIL: .*HTTP 404" rrun "$d" CODEQL_LOCAL_CLI= CODEQL_LOCAL_CACHE="$work/r 404 cache" CODEQL_LOCAL_RAW_BASE="$rhost/404"
expect "R5c codeql: an HTTP 5xx fails" 1 "FAIL: .*HTTP 503" rrun "$d" CODEQL_LOCAL_CLI= CODEQL_LOCAL_CACHE="$work/r 503 cache" CODEQL_LOCAL_RAW_BASE="$rhost/503"
mkdir -p "$work/r part cache/defaults-$rsha.json.part"
expect "R5d codeql: a download that can't be written to the cache fails" 1 "FAIL: can't download .*defaults-$rsha.json.part" rrun "$d" CODEQL_LOCAL_CLI= CODEQL_LOCAL_CACHE="$work/r part cache" CODEQL_LOCAL_RAW_BASE="$rhost/200"
echo 'a file' > "$work/r file cache"
expect "R5e codeql: a cache path that can't be a folder fails" 1 "FAIL: .*r file cache" rrun "$d" CODEQL_LOCAL_CLI= CODEQL_LOCAL_CACHE="$work/r file cache"
kill "$rserver" 2>/dev/null; wait "$rserver" 2>/dev/null
# A cache that already holds the defaults and a (stub) bundle for this OS: no download is needed.
case "$(uname -s)" in Linux) rplat=linux64 ;; Darwin) rplat=osx64 ;; *) rplat=win64 ;; esac
mkdir -p "$work/r full cache/codeql-bundle-v9.9.9/$rplat/codeql"
printf '{"bundleVersion": "codeql-bundle-v9.9.9", "cliVersion": "9.9.9"}\n' > "$work/r full cache/defaults-$rsha.json"
cp "$work/rbin/codeql" "$work/r full cache/codeql-bundle-v9.9.9/$rplat/codeql/codeql"
expect "R6 codeql: offline with a filled cache uses the cached bundle of the pinned version" 0 "using the cached codeql-bundle-v9.9.9" rrun "$d" CODEQL_LOCAL_CLI= CODEQL_LOCAL_CACHE="$work/r full cache" RSARIF="$work/r-suppressed.sarif"
printf '{"cliVersion": "9.9.9"}\n' > "$work/r bad cache.json"; mkdir -p "$work/r bad cache"; cp "$work/r bad cache.json" "$work/r bad cache/defaults-$rsha.json"
expect "R7 codeql: a cached defaults.json without bundleVersion fails and is removed for the next run" 1 "has no bundleVersion" bash -c "$(declare -f rrun); work='$work'; rrun '$d' CODEQL_LOCAL_CLI= CODEQL_LOCAL_CACHE='$work/r bad cache'; code=\$?; [ -e '$work/r bad cache/defaults-$rsha.json' ] && exit 9; exit \$code"
d=$(r nopin); printf 'jobs: {}\n' > "$d/.github/workflows/codeql.yml"
expect "R8 codeql: a workflow without a pinned codeql-action fails" 1 "no pinned github/codeql-action/init@<sha>" rrun "$d"
d=$(r broken); printf 'not json' > "$work/r-broken.sarif"
expect "R9 codeql: an unreadable SARIF log fails" 1 "FAIL: can't read" rrun "$d" RSARIF="$work/r-broken.sarif"
expect "R10 codeql: an unknown argument is a usage error" 2 "Usage" python3 -I -B "$d/.github/scripts/codeql_local.py" --nope
# One run at a time in a worktree (#614): the lock openurzednik-codeql/lock in its git directory, with check.py's lock functions.
d=$(r lock); rl="$d/.git/openurzednik-codeql/lock"; mkdir -p "$d/.git/openurzednik-codeql"; echo "$$" > "$rl"
expect "R11 codeql: a live run's lock makes a second run exit 4 at once, naming its pid" 4 "another codeql_local.py run \(pid $$\) is analyzing this working tree" rrun "$d" RLOG="$work/r-lock-log" RSARIF="$work/r-suppressed.sarif"
expect "R11b codeql: ... without touching the CLI, the output folder or the holder's lock" 0 "" bash -c "[ ! -e '$work/r-lock-log' ] && [ ! -e '$d/artifacts/codeql' ] && [ \"\$(cat '$rl')\" = $$ ]"
echo 2147483646 > "$rl"
expect "R11c codeql: a dead run's lock is taken over: the run goes on, and releases the lock after it" 0 "0 unsuppressed, 1 suppressed" bash -c "$(declare -f rrun); work='$work'; rrun '$d' RSARIF='$work/r-suppressed.sarif'; code=\$?; [ -e '$rl' ] && exit 9; exit \$code"
expect "R11d codeql: a second run while the first goes on exits 4; the first finishes and releases the lock" 0 "" bash -c "$(declare -f rrun); work='$work'; rrun '$d' RSARIF='$work/r-suppressed.sarif' RSLEEP=3 > '$work/r-first.out' 2>&1 & first=\$!; for n in \$(seq 50); do [ -e '$rl' ] && break; sleep 0.1; done; out=\$(rrun '$d' RSARIF='$work/r-suppressed.sarif'); code=\$?; wait \$first && [ \$code = 4 ] && grep -q 'another codeql_local.py run' <<< \"\$out\" && grep -q '0 unsuppressed, 1 suppressed' '$work/r-first.out' && [ ! -e '$rl' ]"
expect "R11e codeql: a failing run releases the lock too" 1 "FAIL: exit code 5" bash -c "$(declare -f rrun); work='$work'; rrun '$d' RCREATEFAIL=1; code=\$?; [ -e '$rl' ] && exit 9; exit \$code"
mkdir -p "$d/.git/openurzednik-check"; echo "$$" > "$d/.git/openurzednik-check/lock"
expect "R11f codeql: check.py's own worktree lock doesn't stop it (check.py --full runs it as a step while holding that one)" 0 "0 unsuppressed, 1 suppressed" rrun "$d" RSARIF="$work/r-suppressed.sarif"
rm -f "$d/.git/openurzednik-check/lock"
mkdir -p "$d/artifacts/codeql/csharp-db/log"; echo 'half written' > "$d/artifacts/codeql/csharp-db/log/killed.log"
expect "R11g codeql: the database folder a killed run left is removed before database create" 0 "" bash -c "$(declare -f rrun); work='$work'; rrun '$d' RSARIF='$work/r-suppressed.sarif' > /dev/null && [ ! -e '$d/artifacts/codeql/csharp-db/log/killed.log' ] && [ -d '$d/artifacts/codeql/csharp-db' ]"
d=$(r worktree); git -C "$d" worktree add -q "$work/r worktree-wt" -b other 2>/dev/null; mkdir -p "$d/.git/openurzednik-codeql"; echo "$$" > "$d/.git/openurzednik-codeql/lock"
expect "R11i codeql: the lock is per worktree: a live run in the main tree doesn't stop a run in a linked worktree" 0 "0 unsuppressed, 1 suppressed" rrun "$work/r worktree-wt" RSARIF="$work/r-suppressed.sarif"
dn=$(r nolock); : > "$dn/.git/openurzednik-codeql"
expect "R11h codeql: a lock it can't take (a file where its folder goes) fails before anything runs, never unlocked" 1 "FAIL: can't take the lock .*openurzednik-codeql/lock" bash -c "$(declare -f rrun); work='$work'; rrun '$dn' RLOG='$work/r-nolock-log'; code=\$?; [ -e '$work/r-nolock-log' ] && exit 9; exit \$code"

# ---------- S: .github/scripts/analyzer_globalconfig.py and build.yml "Check the analyzer rule list", with generated packages ----------
agc="$repo/.github/scripts/analyzer_globalconfig.py"
# sdll <file> <string>...: a minimal PE32 .NET assembly whose metadata holds only a #US heap with these string literals.
cat > "$work/sdll.py" <<'PY'
import struct, sys
from pathlib import Path
heap = bytearray(b"\0")
for text in sys.argv[2:]:
    data = text.encode("utf-16-le") + b"\0"
    heap += (bytes([len(data)]) if len(data) < 0x80 else struct.pack(">H", 0x8000 | len(data))) + data
heap += b"\0" * (-len(heap) % 4)
version = b"v4.0.30319\0\0"
metadata = b"BSJB" + struct.pack("<HHII", 1, 1, 0, len(version)) + version + struct.pack("<HH", 0, 1)
metadata += struct.pack("<II", len(metadata) + 12, len(heap)) + b"#US\0" + bytes(heap)
cli = struct.pack("<IHHII", 72, 2, 5, 0x2000 + 72, len(metadata)).ljust(72, b"\0")
body = cli + metadata
optional = bytearray(224); struct.pack_into("<H", optional, 0, 0x10B); struct.pack_into("<II", optional, 96 + 14 * 8, 0x2000, 72)
section = b".text\0\0\0" + struct.pack("<IIII", len(body), 0x2000, len(body), 0x200).ljust(32, b"\0")
head = bytearray(b"MZ".ljust(0x40, b"\0")); struct.pack_into("<I", head, 0x3C, 0x40)
head += b"PE\0\0" + struct.pack("<HHIIIHH", 0x14C, 1, 0, 0, 0, 224, 0x2102) + optional + section
Path(sys.argv[1]).parent.mkdir(parents=True, exist_ok=True)
Path(sys.argv[1]).write_bytes(bytes(head.ljust(0x200, b"\0")) + body)
PY
sdll() { python3 -I -B "$work/sdll.py" "$@"; }
# s <name> -> a repo with the script and Directory.Packages.props pinning the three packages, and a packages folder
# "$work/s <name> packages" with each one's analyzers (rule IDs mixed with other literals, a vb/ assembly and a satellite
# assembly that must be ignored, Meziantou's two roslyn* folders)
s() {
  local d="$work/s $1" pk="$work/s $1 packages"; rm -rf "$d" "$pk"; mkdir -p "$d/.github/scripts"
  cp "$agc" "$d/.github/scripts/"
  printf '<Project>\n  <ItemGroup>\n    <PackageVersion Include="SonarAnalyzer.CSharp" Version="10.1.0.1" />\n    <PackageVersion Include="Meziantou.Analyzer" Version="3.0.1" />\n    <PackageVersion Include="StyleCop.Analyzers" Version="1.2.0-beta.1" />\n  </ItemGroup>\n</Project>\n' > "$d/Directory.Packages.props"
  sdll "$pk/sonaranalyzer.csharp/10.1.0.1/analyzers/SonarAnalyzer.CSharp.dll" S100 S1067 S9999-cpd "Sonar S100 text" S3776
  sdll "$pk/sonaranalyzer.csharp/10.1.0.1/analyzers/vb/SonarAnalyzer.VisualBasic.dll" S7777
  sdll "$pk/meziantou.analyzer/3.0.1/analyzers/dotnet/roslyn5.0/cs/Meziantou.Analyzer.dll" MA0009 MA0051
  sdll "$pk/meziantou.analyzer/3.0.1/analyzers/dotnet/roslyn5.9/cs/Meziantou.Analyzer.dll" MA0009 MA0051 MA0216
  sdll "$pk/stylecop.analyzers/1.2.0-beta.1/analyzers/dotnet/cs/StyleCop.Analyzers.dll" SA1404 SA0002 SA1119 SA1119_p SX1309S SA1404Title
  sdll "$pk/stylecop.analyzers/1.2.0-beta.1/analyzers/dotnet/cs/pl-PL/StyleCop.Analyzers.resources.dll" SA9999
  echo "$d"
}
srun() { local d="$1"; shift; python3 -I -B "$d/.github/scripts/analyzer_globalconfig.py" --packages "$d packages" "$@"; }
d=$(s normal)
expect "S1 globalconfig: writes every package's rule IDs as none" 0 "SonarAnalyzer.CSharp 10.1.0.1 \(3 rules\), Meziantou.Analyzer 3.0.1 \(3 rules\), StyleCop.Analyzers 1.2.0-beta.1 \(5 rules\)" srun "$d"
expect "S1b globalconfig: ... sorted by number, without other literals, vb/ or satellite assemblies" 0 "" bash -c "[ \"\$(grep -o '^dotnet_diagnostic\.[^.]*' '$d/.globalconfig' | cut -d. -f2 | tr '\n' ' ')\" = 'S100 S1067 S3776 MA0009 MA0051 MA0216 SA0002 SA1119 SA1119_p SA1404 SX1309S ' ]"
expect "S1c globalconfig: ... as a global config with each package's heading" 0 "" bash -c "grep -qx 'is_global = true' '$d/.globalconfig' && grep -qx '#### StyleCop.Analyzers 1.2.0-beta.1 (5 rules) ####' '$d/.globalconfig'"
expect "S2 globalconfig: --check passes on what it wrote" 0 "lists exactly the rules of" srun "$d" --check
cp "$d/.globalconfig" "$work/s-first"
expect "S3 globalconfig: a re-run writes the same file" 0 "" bash -c "$(declare -f srun); srun '$d' >/dev/null && cmp -s '$d/.globalconfig' '$work/s-first'"
sdll "$d packages/meziantou.analyzer/3.0.1/analyzers/dotnet/roslyn5.9/cs/Meziantou.Analyzer.dll" MA0009 MA0051 MA0216 MA0217
expect "S4 globalconfig: a rule the package gained fails --check and names it" 1 "missing \(they run at their default severity\): MA0217" srun "$d" --check
expect "S4b globalconfig: ... with the command to run" 1 "Run \`uv run \.github/scripts/analyzer_globalconfig\.py\`" srun "$d" --check
srun "$d" >/dev/null; printf 'dotnet_diagnostic.S2259.severity = none\n' >> "$d/.globalconfig"
expect "S5 globalconfig: a rule no pinned package has is stale" 1 "stale \(no pinned package has them\): S2259" srun "$d" --check
srun "$d" >/dev/null; sed -i 's/Version="3.0.1"/Version="3.0.2"/' "$d/Directory.Packages.props"
expect "S6 globalconfig: a version that isn't restored is exit 3 (SKIP), naming it" 3 "SKIP: Meziantou.Analyzer 3.0.2 isn't in .*restore first" srun "$d" --check
mkdir -p "$d packages/meziantou.analyzer/3.0.2/analyzers/dotnet/roslyn5.9/cs"; cp "$d packages/meziantou.analyzer/3.0.1/analyzers/dotnet/roslyn5.9/cs/Meziantou.Analyzer.dll" "$d packages/meziantou.analyzer/3.0.2/analyzers/dotnet/roslyn5.9/cs/"
expect "S6b globalconfig: a bump with the same rules still fails --check (the heading names the version)" 1 "the same rules, but the header, a package version or the order differs" srun "$d" --check
d=$(s nofolder)
expect "S7 globalconfig: a missing packages folder is exit 3 (SKIP)" 3 "SKIP: SonarAnalyzer.CSharp 10.1.0.1 isn't in .*nowhere" python3 -I -B "$d/.github/scripts/analyzer_globalconfig.py" --packages "$work/nowhere" --check
expect "S7b globalconfig: ... and writes nothing" 0 "" test ! -e "$d/.globalconfig"
expect "S7c globalconfig: NUGET_PACKAGES is the default folder" 0 "lists exactly|Wrote" env NUGET_PACKAGES="$d packages" python3 -I -B "$d/.github/scripts/analyzer_globalconfig.py"
# A stub dotnet: `nuget locals global-packages --list` prints $SDOTNET_FOLDER as NuGet does, or fails when it is unset.
mkdir -p "$work/sbin"
cat > "$work/sbin/dotnet" <<'STUB'
#!/usr/bin/env bash
[ "$*" = "nuget locals global-packages --list" ] && [ -n "${SDOTNET_FOLDER:-}" ] || exit 1
echo "global-packages: $SDOTNET_FOLDER/"
STUB
chmod +x "$work/sbin/dotnet"
expect "S7d globalconfig: without NUGET_PACKAGES, the folder dotnet nuget locals names" 0 "lists exactly|Wrote" env -u NUGET_PACKAGES PATH="$work/sbin:$PATH" SDOTNET_FOLDER="$d packages" python3 -I -B "$d/.github/scripts/analyzer_globalconfig.py"
expect "S7e globalconfig: ... and ~/.nuget/packages when dotnet doesn't answer" 3 "SKIP: SonarAnalyzer.CSharp 10.1.0.1 isn't in .*s home/\.nuget/packages" env -u NUGET_PACKAGES -u SDOTNET_FOLDER PATH="$work/sbin:$PATH" HOME="$work/s home" python3 -I -B "$d/.github/scripts/analyzer_globalconfig.py" --check
d=$(s notdll); printf 'not an assembly' > "$d packages/stylecop.analyzers/1.2.0-beta.1/analyzers/dotnet/cs/StyleCop.Analyzers.dll"
expect "S8 globalconfig: a file that isn't a .NET assembly fails with its path" 1 "StyleCop.Analyzers.dll: not a .NET assembly" srun "$d"
d=$(s noids); sdll "$d packages/sonaranalyzer.csharp/10.1.0.1/analyzers/SonarAnalyzer.CSharp.dll" "no rule here"
expect "S9 globalconfig: an assembly set without a rule ID fails" 1 "no rule ID found in SonarAnalyzer.CSharp.dll" srun "$d"
d=$(s nopin); printf '<Project><ItemGroup><PackageVersion Include="SonarAnalyzer.CSharp" Version="10.1.0.1" /></ItemGroup></Project>\n' > "$d/Directory.Packages.props"
expect "S10 globalconfig: a package without a PackageVersion fails" 1 "no PackageVersion for Meziantou.Analyzer" srun "$d"
d=$(s missingfile); srun "$d" >/dev/null; rm "$d/.globalconfig"
expect "S11 globalconfig: a missing .globalconfig fails --check" 1 "\.globalconfig is missing or empty" srun "$d" --check
expect "S12 globalconfig: an unknown argument is a usage error" 2 "Usage" srun "$d" --nope
d=$(s step); srun "$d" >/dev/null
agc_step="$(step build.yml build "Check the analyzer rule list")"
expect "S13 build.yml step: passes on a matching .globalconfig" 0 "lists exactly the rules" run-step --workspace "$d" --env "NUGET_PACKAGES=$d packages" "$agc_step"
printf 'dotnet_diagnostic.S1.severity = none\n' >> "$d/.globalconfig"
expect "S13b build.yml step: fails on a stale rule" 1 "stale \(no pinned package has them\): S1$" run-step --workspace "$d" --env "NUGET_PACKAGES=$d packages" "$agc_step"
expect "S13c build.yml step: fails (exit 3) when the packages aren't restored" 3 "restore first" run-step --workspace "$d" --env "NUGET_PACKAGES=$work/nowhere" "$agc_step"

# ---------- T: .github/scripts/pr_status.py, with a stub gh ----------
prs="$repo/.github/scripts/pr_status.py"
mkdir -p "$work/tbin"
# The stub answers each gh call from files: $TDIR/checks.json (and $TDIR/checks.exit), $TDIR/alerts.jsonl, $TDIR/log.txt, $TDIR/pr.json.
cat > "$work/tbin/gh" <<'STUB'
#!/usr/bin/env bash
case "$1 $2" in
  "repo view") echo "o/r" ;;
  "pr checks") cat "$TDIR/checks.json"; exit "$(cat "$TDIR/checks.exit" 2>/dev/null || echo 0)" ;;
  "pr view") cat "$TDIR/pr.json" 2>/dev/null ||
    echo '{"number":7,"title":"T","state":"OPEN","isDraft":false,"mergeable":"MERGEABLE","mergeStateStatus":"CLEAN","reviewDecision":"","labels":[{"name":"ci"}],"body":"Closes #6","url":"u","baseRefName":"develop"}' ;;
  "api --paginate") cat "$TDIR/alerts.jsonl" 2>/dev/null || true ;;   # no file: no open alert
  api\ repos/o/r/actions/jobs/*) cat "$TDIR/log.txt" ;;
  *) echo "unexpected gh $*" >&2; exit 9 ;;
esac
STUB
chmod +x "$work/tbin/gh"
tcase() { local d="$work/t-$1"; rm -rf "$d"; mkdir -p "$d"; echo "$d"; }   # tcase <name> -> an empty answers folder
trun() { TDIR="$1" PATH="$work/tbin:$PATH" python3 -I -B "$prs" 7 "${@:2}"; }
codeql_pass='{"name":"CodeQL","bucket":"pass","link":"l"},{"name":"Analyze (csharp)","bucket":"pass","link":"l"}'
d=$(tcase green); echo "[$codeql_pass,{\"name\":\"build\",\"bucket\":\"pass\",\"link\":\"l\"}]" > "$d/checks.json"
expect "T1 pr_status: every check passed and no alert is open" 0 "0 open alert\(s\) on refs/pull/7/merge" trun "$d"
expect "T1b pr_status: ... and the PR line names the labels and the Closes line" 0 "labels ci · body starts with 'Closes #': yes" trun "$d"
d=$(tcase alert); echo "[$codeql_pass]" > "$d/checks.json"
echo '{"number":12,"rule":{"id":"cs/x","severity":"warning"},"tool":{"name":"CodeQL"},"most_recent_instance":{"location":{"path":"src/A.cs","start_line":3},"message":{"text":"Bad  thing"},"category":"/language:csharp"}}' > "$d/alerts.jsonl"
expect "T2 pr_status: an open alert fails, with rule, file:line and message" 1 "#12 cs/x \(warning\) src/A\.cs:3 \[CodeQL \(/language:csharp\)\]" trun "$d"
d=$(tcase pending); echo '[{"name":"CodeQL","bucket":"pending","link":"l"},{"name":"build","bucket":"pass","link":"l"}]' > "$d/checks.json"; echo 8 > "$d/checks.exit"
expect "T3 pr_status: a pending check exits 2 and doesn't read the alerts yet" 2 "CodeQL hasn't finished" trun "$d"
d=$(tcase failed); echo "[$codeql_pass,{\"name\":\"shard (http)\",\"bucket\":\"fail\",\"link\":\"https://github.com/o/r/actions/runs/1/job/42\"}]" > "$d/checks.json"; echo 1 > "$d/checks.exit"
printf '2026-12-26T13:11:45.1Z [13:06:24 WRN] Failed to identify target frameworks\n2026-12-26T13:11:45.2Z - src/Http/X.cs:57 Survived Statement mutation\n2026-12-26T13:11:45.3Z ##[error]Process completed with exit code 1.\n' > "$d/log.txt"
expect "T4 pr_status: a failed job shows the log lines that say why" 1 "^      \| - src/Http/X\.cs:57 Survived Statement mutation$" trun "$d"
expect "T4b pr_status: ... without Stryker's warnings" 0 "" bash -c "! (TDIR='$d' PATH='$work/tbin':\$PATH python3 -I -B '$prs' 7 | grep -q WRN)"
d=$(tcase waitgreen); echo "[$codeql_pass]" > "$d/checks.json"
expect "T5 pr_status: --wait prints a progress line, then the report" 0 "^[0-9]{2}:[0-9]{2} 2 passed$" trun "$d" --wait --interval 0
d=$(tcase nocodeql); echo '[{"name":"Analyze (csharp)","bucket":"pass","link":"l"}]' > "$d/checks.json"
expect "T8 pr_status: passed Analyze jobs without the CodeQL check aren't final yet (exit 2)" 2 "CodeQL hasn't finished" trun "$d"
expect "T6 pr_status: a number that isn't digits is a usage error (exit 3: 2 means pending)" 3 "must be digits" python3 -I -B "$prs" abc
expect "T7 pr_status: no gh on PATH exits 3 without a traceback" 3 "^gh: " env PATH=/nonexistent "$(command -v python3)" -I -B "$prs" 7
d=$(tcase conflict); echo '[{"name":"CodeQL","bucket":"pending","link":"l"}]' > "$d/checks.json"; echo 8 > "$d/checks.exit"
echo '{"number":7,"title":"T","state":"OPEN","isDraft":false,"mergeable":"CONFLICTING","mergeStateStatus":"DIRTY","reviewDecision":"","labels":[],"body":"Closes #6","url":"u","baseRefName":"develop"}' > "$d/pr.json"
expect "T9 pr_status: a conflicting PR exits 4 at once, naming the base, instead of reporting pending checks" 4 "^CONFLICT: the PR conflicts with develop" trun "$d"
expect "T9b pr_status: ... and --wait doesn't wait for checks that won't come" 4 "^CONFLICT: " timeout 20 bash -c "TDIR='$d' PATH='$work/tbin':\$PATH python3 -I -B '$prs' 7 --wait --interval 30"
echo '{"number":7,"title":"T","state":"OPEN","isDraft":false,"mergeable":"UNKNOWN","mergeStateStatus":"DIRTY","reviewDecision":"","labels":[],"body":"","url":"u"}' > "$d/pr.json"
expect "T9c pr_status: merge state DIRTY alone (mergeable not computed yet) is a conflict too, without a base name" 4 "conflicts with its base" trun "$d"

# ---------- U: .github/scripts/stale_names.py, on generated repositories ----------
sn="$repo/.github/scripts/stale_names.py"
# ucase <name> -> a git repo with a package (one shipped type with a member, one unshipped type), a README and an XML doc that name
# them, the base branch `base` at that commit, and the work on `work` after it.
ucase() {
  local d="$work/u-$1"; rm -rf "$d"; mkdir -p "$d/src/P" "$d/docs/adr" "$d/docs/release-notes"
  printf 'P.Old\nP.Old.Name.get -> string!\nP.Old.Old() -> void\nP.Keep\n' > "$d/src/P/PublicAPI.Shipped.txt"
  printf 'P.Fresh\nP.Fresh.Value.get -> int\n' > "$d/src/P/PublicAPI.Unshipped.txt"
  printf '# P\n\nUse `Keep` and Fresh.\n' > "$d/README.md"
  printf '/// <summary>A <see cref="Keep"/>.</summary>\npublic class Keep { }\n' > "$d/src/P/Keep.cs"
  git -C "$d" init -q -b base && git -C "$d" -c user.name=t -c user.email=t@t add -A && git -C "$d" -c user.name=t -c user.email=t@t commit -qm base
  git -C "$d" checkout -q -b work
  echo "$d"
}
ucommit() { git -C "$1" -c user.name=t -c user.email=t@t add -A && git -C "$1" -c user.name=t -c user.email=t@t commit -qm work; }
d=$(ucase clean)
expect "U1 stale_names: a branch that removes nothing passes" 0 "no removed public API name" python3 -I -B "$sn" --root "$d" --base base
d=$(ucase removed)
printf 'P.Keep\n' > "$d/src/P/PublicAPI.Shipped.txt"; printf 'P.Fresh\nP.Fresh.Value.get -> int\n*REMOVED*P.Old\n' > "$d/src/P/PublicAPI.Unshipped.txt"
printf '# P\n\nUse `Old` instead of `Keep`.\n' > "$d/README.md"
printf '/// <summary>Like <see cref="Old"/>.</summary>\npublic class Keep { }\n' > "$d/src/P/Keep.cs"
printf 'The Old type was removed in 2.0.\n' > "$d/docs/release-notes/2.0.md"; printf 'Old was chosen.\n' > "$d/docs/adr/0001-x.md"
ucommit "$d"
expect "U2 stale_names: a removed type named in the README fails, with the file, the line, the name and the fix" 1 "README.md:3: .Old. was removed from the public API of src/P: name what replaces it" python3 -I -B "$sn" --root "$d" --base base
expect "U2b stale_names: ... and in an XML doc line" 1 "src/P/Keep.cs:1: .Old. was removed" python3 -I -B "$sn" --root "$d" --base base
expect "U2c stale_names: ... but not in the ADRs and the release notes, which are history" 0 "" bash -c "! python3 -I -B '$sn' --root '$d' --base base | grep -E 'docs/(adr|release-notes)'"
d=$(ucase member)
printf 'P.Old\nP.Old.Old() -> void\nP.Keep\n' > "$d/src/P/PublicAPI.Shipped.txt"
printf '# P\n\nRead Old.Name, and Fresh.Value, and a Name of your own.\n' > "$d/README.md"
ucommit "$d"
expect "U3 stale_names: a removed member is looked for as Type.Member only" 1 "README.md:3: .Old.Name. was removed" python3 -I -B "$sn" --root "$d" --base base
expect "U3b stale_names: ... and a still declared member isn't stale" 0 "" bash -c "! python3 -I -B '$sn' --root '$d' --base base | grep -q 'Fresh.Value'"
d=$(ucase moved)
printf 'P.Old\nP.Old.Name.get -> string!\nP.Old.Old() -> void\nP.Keep\nP.Fresh\nP.Fresh.Value.get -> int\n' > "$d/src/P/PublicAPI.Shipped.txt"; printf '' > "$d/src/P/PublicAPI.Unshipped.txt"
printf 'Old and Fresh.Value.\n' > "$d/README.md"
ucommit "$d"
expect "U4 stale_names: names moved from the unshipped to the shipped list are not removed" 0 "no removed public API name" python3 -I -B "$sn" --root "$d" --base base
d=$(ucase rename)
git -C "$d" checkout -q base; printf 'P.Keep\nP.Keep.DeleteAsync() -> int\n' > "$d/src/P/PublicAPI.Shipped.txt"
git -C "$d" -c user.name=t -c user.email=t@t commit -qam delete; git -C "$d" checkout -q work; git -C "$d" -c user.name=t -c user.email=t@t merge -q base
printf 'P.Keep\nP.Keep.DeleteDayAsync() -> int\n' > "$d/src/P/PublicAPI.Shipped.txt"
printf 'Call DeleteAsync, then DeleteDayAsync.\n' > "$d/README.md"
ucommit "$d"
expect "U6 stale_names: a renamed member (DeleteAsync to DeleteDayAsync) still named alone in the README fails" 1 "README.md:1: .DeleteAsync. was removed" python3 -I -B "$sn" --root "$d" --base base
expect "U6b stale_names: ... and the new name isn't flagged" 0 "" bash -c "! python3 -I -B '$sn' --root '$d' --base base | grep -q 'DeleteDayAsync. was'"
d=$(ucase moved-package); mkdir -p "$d/src/Q"
printf 'P.Keep\n' > "$d/src/P/PublicAPI.Shipped.txt"; printf 'P.Fresh\nP.Fresh.Value.get -> int\n' > "$d/src/P/PublicAPI.Unshipped.txt"
printf 'Q.Old\nQ.Old.Name.get -> string!\n' > "$d/src/Q/PublicAPI.Unshipped.txt"; : > "$d/src/Q/PublicAPI.Shipped.txt"
printf 'Use Old and Old.Name.\n' > "$d/README.md"
ucommit "$d"
expect "U7 stale_names: a type and member moved to another package aren't removed" 0 "no removed public API name" python3 -I -B "$sn" --root "$d" --base base
d=$(ucase noversion)
expect "U5 stale_names: a missing base is exit 3, not a pass" 3 "no merge base of HEAD and nothere" python3 -I -B "$sn" --root "$d" --base nothere
expect "U5b stale_names: an unknown option is a usage error" 2 "unrecognized arguments" python3 -I -B "$sn" --quick

# ---------- V: tests/Mutation/scoped.py (the mutation-tester's scoped Stryker run), with a stub dotnet ----------
# A repo with run.py, scoped.py, check.py and one shard `demo` (src/Demo; its config leaves out Polyfills/). The stub dotnet logs each
# `stryker` call's arguments to vcalls (and its OPEN_URZEDNIK_MUTATION_RUN to vcalls.env), writes $V_REPORT (unless empty) as the run's report, sleeps $V_SLEEP and exits $V_EXIT; any
# other call (run.py's Roslyn comparison) fails, so every changed file counts.
v() { # v <name> -> the repo
  local d="$work/v $1"; rm -rf "$d"; mkdir -p "$d/tests/Mutation" "$d/.github/scripts" "$d/src/Demo/Polyfills" "$d/src/Other" "$d/vbin"
  cp "$repo/tests/Mutation/run.py" "$repo/tests/Mutation/scoped.py" "$d/tests/Mutation/"; cp "$repo/.github/scripts/check.py" "$d/.github/scripts/"
  printf '{"shards": {"demo": {"workdir": "src/Demo", "config": "tests/Mutation/stryker-demo.json", "strict": ["src/Demo/**"], "break": 100}}}\n' > "$d/tests/Mutation/shards.json"
  printf '{"stryker-config": {"project": "Demo.csproj", "test-projects": [], "mutate": ["**/*.cs", "!**/Polyfills/**"]}}\n' > "$d/tests/Mutation/stryker-demo.json"
  printf '<Project Sdk="Microsoft.NET.Sdk"></Project>\n' > "$d/src/Demo/Demo.csproj"
  echo "class A {}" > "$d/src/Demo/A.cs"; echo "class P {}" > "$d/src/Demo/Polyfills/P.cs"; echo "class B {}" > "$d/src/Other/B.cs"
  cat > "$d/vbin/dotnet" <<'STUB'
#!/usr/bin/env bash
[ "$1" = stryker ] || exit 1
echo "$*" >> "$V_CALLS"
echo "${OPEN_URZEDNIK_MUTATION_RUN:-unset}" >> "$V_CALLS.env"
out=""; prev=""; for a in "$@"; do [ "$prev" = --output ] && out="$a"; prev="$a"; done
if [ -n "${V_REPORT:-}" ]; then mkdir -p "$out/reports"; printf '%s' "$V_REPORT" > "$out/reports/mutation-report.json"; fi
sleep "${V_SLEEP:-0}"
exit "${V_EXIT:-0}"
STUB
  chmod +x "$d/vbin/dotnet"; printf 'artifacts/\nvbin/\nvcalls\nvcalls.env\n' > "$d/.gitignore"
  git -C "$d" init -q -b develop && git -C "$d" -c user.name=t -c user.email=t@t add -A && git -C "$d" -c user.name=t -c user.email=t@t commit -qm base
  echo "$d"
}
vrun() { # vrun <repo> <arguments…>: scoped.py in that repo, with the stub dotnet
  local d="$1"; shift
  (cd "$d" && PATH="$d/vbin:$PATH" V_CALLS="$d/vcalls" python3 -I -B "$d/tests/Mutation/scoped.py" "$@")
}
vreport() { # vreport <status>…: a report of one mutant per status in src/Demo/A.cs
  python3 -c 'import json, sys; print(json.dumps({"files": {"A.cs": {"mutants": [{"id": str(i), "mutatorName": "Equality", "replacement": "a != b", "location": {"start": {"line": 3 + i}}, "status": s} for i, s in enumerate(sys.argv[1:])]}}}))' "$@"
}
d=$(v plain)
expect "V1 scoped: a killed mutant passes, with the shard's config, -m for the file plus the config's exclusions, and -r json" 0 "" bash -c "$(declare -f vrun); out=\$(V_REPORT='$(vreport Killed)' vrun '$d' demo src/Demo/A.cs) && grep -q 'demo: Killed 1, Timeout 0, Survived 0' <<< \"\$out\" && grep -q -- '--config-file ../../tests/Mutation/stryker-demo.json .*-r json .*-m \*\*/Demo/A.cs -m !\*\*/Polyfills/\*\*' '$d/vcalls'"
expect "V1b scoped: -m names the file's folder too, so a same-named file in another folder of the shard stays out" 0 "" bash -c "$(declare -f vrun); mkdir -p '$d/src/Demo/Sub'; echo 'class A3 {}' > '$d/src/Demo/Sub/A.cs'; rm -f '$d/vcalls'; V_REPORT='$(vreport Killed)' vrun '$d' demo src/Demo/Sub/A.cs >/dev/null && grep -q -- '-m \*\*/Sub/A.cs -m' '$d/vcalls' && python3 -I -B -c 'import importlib.util, sys; spec = importlib.util.spec_from_file_location(\"run\", sys.argv[1]); run = importlib.util.module_from_spec(spec); sys.modules[\"run\"] = run; spec.loader.exec_module(run); g = run.glob_to_regex(\"**/Demo/A.cs\"); sys.exit(0 if g.match(\"src/Demo/A.cs\") and not g.match(\"src/Demo/Sub/A.cs\") else 1)' '$d/tests/Mutation/run.py'; code=\$?; rm -rf '$d/src/Demo/Sub'; exit \$code"
expect "V1c scoped: Stryker runs with OPEN_URZEDNIK_MUTATION_RUN=true, which keeps the hang-dump extension out of its builds (#586)" 0 "" bash -c "$(declare -f vrun); unset OPEN_URZEDNIK_MUTATION_RUN; rm -f '$d/vcalls.env'; V_REPORT='$(vreport Killed)' vrun '$d' demo src/Demo/A.cs >/dev/null && [ \"\$(cat '$d/vcalls.env')\" = true ]"
expect "V2 scoped: a survivor and a NoCoverage mutant fail it (exit 1), each listed with file and line" 1 "src/Demo/A.cs:4 Survived Equality.*" bash -c "$(declare -f vrun); out=\$(V_REPORT='$(vreport Killed Survived NoCoverage)' vrun '$d' demo src/Demo/A.cs); code=\$?; echo \"\$out\"; grep -q 'src/Demo/A.cs:5 NoCoverage' <<< \"\$out\" && exit \$code"
expect "V3 scoped: the report before a run (V2's) is kept as previous-mutation-report.json" 0 "" bash -c "$(declare -f vrun); V_REPORT='$(vreport Killed)' vrun '$d' demo src/Demo/A.cs >/dev/null && grep -q NoCoverage '$d/artifacts/mutation/scoped/demo/previous-mutation-report.json'"
expect "V4 scoped: a file the shard doesn't mutate (excluded by its config, or another project's) is refused before Stryker runs" 2 "demo doesn't mutate: src/Demo/Polyfills/P.cs, src/Other/B.cs" bash -c "$(declare -f vrun); rm -f '$d/vcalls'; vrun '$d' demo src/Demo/Polyfills/P.cs src/Other/B.cs; code=\$?; [ ! -e '$d/vcalls' ] && exit \$code"
expect "V4b scoped: an unknown shard, no file, and --changed-since without a commit are usage errors" 0 "" bash -c "$(declare -f vrun); vrun '$d' nope src/Demo/A.cs; [ \$? = 2 ] || exit 1; vrun '$d' demo; [ \$? = 2 ] || exit 1; vrun '$d' --changed-since; [ \$? = 2 ] || exit 1; vrun '$d' --changed-since nosuchref; [ \$? = 2 ]"
expect "V5 scoped: Stryker's non-zero exit fails it (exit 2) with the log's end, and releases the lock" 2 "FAIL dotnet stryker exited with 3" bash -c "$(declare -f vrun); V_EXIT=3 V_REPORT='$(vreport Killed)' vrun '$d' demo src/Demo/A.cs; code=\$?; [ ! -e '$d/.git/openurzednik-stryker/lock' ] && exit \$code"
expect "V5b scoped: a run with no report fails it (exit 2)" 2 "no report at artifacts/mutation/scoped/demo/reports/mutation-report.json" bash -c "$(declare -f vrun); V_REPORT= vrun '$d' demo src/Demo/A.cs"
expect "V5c scoped: a RuntimeError (the test run itself failed) fails it (exit 2)" 2 "RuntimeError: the test run itself failed" bash -c "$(declare -f vrun); V_REPORT='$(vreport Killed RuntimeError)' vrun '$d' demo src/Demo/A.cs"
expect "V5d scoped: a file with no mutant to test passes and says so" 0 "no mutant was tested" bash -c "$(declare -f vrun); V_REPORT='$(vreport Ignored)' vrun '$d' demo src/Demo/A.cs"
# --changed-since: only C# files under src/ that a shard mutates, committed on the branch.
git -C "$d" checkout -q -b work
echo "class A2 {}" >> "$d/src/Demo/A.cs"; echo "class P2 {}" >> "$d/src/Demo/Polyfills/P.cs"; echo "class B2 {}" >> "$d/src/Other/B.cs"; mkdir -p "$d/docs"; echo x > "$d/docs/a.md"
git -C "$d" -c user.name=t -c user.email=t@t add -A && git -C "$d" -c user.name=t -c user.email=t@t commit -qm change
expect "V6 scoped --changed-since: runs the shard on its changed file only (not the excluded one, another project's or a doc), and names the range it compared" 0 "" bash -c "$(declare -f vrun); rm -f '$d/vcalls'; out=\$(V_REPORT='$(vreport Killed)' vrun '$d' --changed-since develop) && grep -q \"Compared [0-9a-f]*...HEAD ([0-9a-f]*) in .*: 3 changed C# file(s) under src/\" <<< \"\$out\" && [ \$(wc -l < '$d/vcalls') = 1 ] && grep -q -- '-m \*\*/Demo/A.cs -m !\*\*/Polyfills/\*\*\$' '$d/vcalls' && ! grep -qF -e /P.cs -e /B.cs '$d/vcalls'"
git -C "$d" checkout -q -b docs-only develop; echo y > "$d/README.md"; git -C "$d" -c user.name=t -c user.email=t@t add -A && git -C "$d" -c user.name=t -c user.email=t@t commit -qm docs
expect "V6b scoped --changed-since: a branch with no mutated src/ change runs nothing and passes" 0 "nothing to run" bash -c "$(declare -f vrun); rm -f '$d/vcalls'; vrun '$d' --changed-since develop; code=\$?; [ ! -e '$d/vcalls' ] && exit \$code"
# One run at a time on the machine: the lock in the git common directory, shared by every worktree.
d=$(v lock)
expect "V7 scoped: a second run in the same worktree waits while the first holds the locks, then runs" 0 "" bash -c "$(declare -f vrun); V_SLEEP=3 V_REPORT='$(vreport Killed)' vrun '$d' demo src/Demo/A.cs > '$work/v-first.out' & first=\$!; for n in \$(seq 50); do [ -e '$d/.git/openurzednik-stryker/lock' ] && break; sleep 0.1; done; out=\$(V_REPORT='$(vreport Killed)' vrun '$d' demo src/Demo/A.cs); code=\$?; wait \$first && [ \$code = 0 ] && grep -q 'waiting for the check.py or scoped run in this worktree of pid' <<< \"\$out\" && [ \$(wc -l < '$d/vcalls') = 2 ] && [ ! -e '$d/.git/openurzednik-stryker/lock' ] && [ ! -e '$d/.git/openurzednik-check/lock' ]"
expect "V7b scoped: a dead run's lock is taken over without waiting" 0 "" bash -c "$(declare -f vrun); mkdir -p '$d/.git/openurzednik-stryker'; echo 2147483646 > '$d/.git/openurzednik-stryker/lock'; out=\$(V_REPORT='$(vreport Killed)' vrun '$d' demo src/Demo/A.cs) && ! grep -q waiting <<< \"\$out\" && [ ! -e '$d/.git/openurzednik-stryker/lock' ]"
dn=$(v nolock); : > "$dn/.git/openurzednik-stryker"
expect "V7d scoped: a lock it can't take (a file where its folder goes) stops the run before Stryker starts, never unlocked" 2 "can't take the lock .*openurzednik-stryker/lock" bash -c "$(declare -f vrun); V_REPORT='$(vreport Killed)' vrun '$dn' demo src/Demo/A.cs; code=\$?; [ ! -e '$dn/vcalls' ] && exit \$code"
# The worktree's own check.py lock: a scoped run and a check.py run (or the done-gate) in one worktree wait for each other.
d8=$(v worktree-lock)
expect "V8 scoped: while a scoped run goes, check.py in the same worktree doesn't start (its lock is held)" 0 "SKIP  another check.py run" bash -c "$(declare -f vrun); V_SLEEP=3 V_REPORT='$(vreport Killed)' vrun '$d8' demo src/Demo/A.cs > /dev/null & first=\$!; for n in \$(seq 50); do [ -e '$d8/.git/openurzednik-stryker/lock' ] && break; sleep 0.1; done; (cd '$d8' && python3 -I -B .github/scripts/check.py --fast --skip-if-passed); wait \$first && [ ! -e '$d8/.git/openurzednik-check/lock' ]"
expect "V8b scoped: ... and a scoped run waits for a check.py run going in its worktree" 0 "waiting for the check.py or scoped run in this worktree of pid" bash -c "$(declare -f vrun); sleep 3 & holder=\$!; mkdir -p '$d8/.git/openurzednik-check'; echo \$holder > '$d8/.git/openurzednik-check/lock'; V_REPORT='$(vreport Killed)' vrun '$d8' demo src/Demo/A.cs"
git -C "$d" worktree add -q "$work/v lock-wt" -b other 2>/dev/null
expect "V7c scoped: a run in another worktree waits for a live holder of the common directory's lock" 0 "waiting for the scoped Stryker run of pid" bash -c "$(declare -f vrun); sleep 3 & holder=\$!; mkdir -p '$d/.git/openurzednik-stryker'; echo \$holder > '$d/.git/openurzednik-stryker/lock'; mkdir -p '$work/v lock-wt/vbin'; cp '$d/vbin/dotnet' '$work/v lock-wt/vbin/'; V_REPORT='$(vreport Killed)' vrun '$work/v lock-wt' demo src/Demo/A.cs"

# ---------- W: .github/scripts/project.py, with a fake gh that keeps the repository, the project and the issues in a file ----------
pj="$repo/.github/scripts/project.py"
mkdir -p "$work/wbin"
printf '#!/usr/bin/env bash\nexec python3 -I -B %q "$@"\n' "$here/fake-gh-project.py" > "$work/wbin/gh"; chmod +x "$work/wbin/gh"
# The state every case starts from: project me/2 of repository o/r, its board in step with the issues' statuses. Todo (and not maintainer-only, in o/r): #7 High 20 (blocked by
# the open #8 and the closed #6), #10 High 30, #9 Medium 15.5, #8 Low 10, #12 without a Priority; #5 (maintainer-only), #6 (closed)
# and #11 (another repository) are Todo too and stay out. The fake answers OpenIssues with every issue of o/r, closed ones too, so
# project.py's own filters are what keeps #1 (Backlog), #3 (Draft), #5 and #6 out.
cat > "$work/w-state.json" <<'STATE'
{"repo": "o/r", "repo_id": "R1",
 "types": {"Task": "IT1", "Bug": "IT2", "Epic": "IT3"},
 "fields": {"Priority": {"id": "FP", "options": {"Urgent": "P0", "High": "P1", "Medium": "P2", "Low": "P3"}},
            "Effort": {"id": "FE", "options": {"XS": "E0", "S": "E1", "M": "E2", "L": "E3"}}},
 "labels": {"area:repo": "L1", "ci": "L2", "maintainer-only": "L3", "bug": "L4", "Ąę label": "L5"},
 "dates": {"Target date": "FD"},
 "milestones": {"2.0.0": "M1"},
 "statuses": {"Draft": "S0", "Backlog": "S1", "Todo": "S2", "In progress": "S3", "In review": "S4", "Done": "S5", "Not planned": "S6", "Duplicate": "S7"},
 "project": {"owner": "me", "number": 2, "id": "PRJ", "seq": "FQ"},
 "issues": {
  "1": {"title": "Epic one", "type": "Epic", "item": "PVTI1", "status": "Backlog", "seq": 1, "fields": {"Priority": "Low"}},
  "2": {"title": "Epic two", "type": "Epic"},
  "3": {"title": "Triaged", "type": "Task", "labels": ["area:repo", "bug"], "item": "PVTI3", "status": "Draft", "fields": {"Priority": "Low"}},
  "4": {"title": "Not in the project", "type": "Bug"},
  "5": {"title": "Maintainer", "labels": ["maintainer-only"], "item": "PVTI5", "status": "Todo", "seq": 5, "fields": {"Priority": "Urgent"}},
  "6": {"title": "Closed", "state": "CLOSED", "item": "PVTI6", "status": "Todo", "seq": 3, "fields": {"Priority": "Urgent"}},
  "7": {"title": "Blocked", "item": "PVTI7", "status": "Todo", "seq": 20, "fields": {"Priority": "High"}, "blockedBy": [8, 6]},
  "8": {"title": "Blocker", "type": "Task", "item": "PVTI8", "status": "Todo", "seq": 10, "fields": {"Priority": "Low", "Effort": "XS"},
        "parent": 1, "milestone": "2.0.0", "labels": ["ci"], "blockedBy": [6]},
  "9": {"title": "Medium one", "item": "PVTI9", "status": "Todo", "seq": 15.5, "fields": {"Priority": "Medium", "Effort": "S"}},
  "10": {"title": "High second", "item": "PVTI10", "status": "Todo", "seq": 30, "fields": {"Priority": "High"}},
  "11": {"title": "Other repository", "item": "PVTI11", "status": "Todo", "seq": 1, "fields": {"Priority": "Urgent"}, "repo": "o/other"},
  "12": {"title": "No priority", "item": "PVTI12", "status": "Todo", "seq": 2}}}
STATE
wcase() { local d="$work/w-$1"; rm -rf "$d"; mkdir -p "$d"; cp "$work/w-state.json" "$d/state.json"; echo "$d"; }   # wcase <name> -> a fresh state
wrun() { WDIR="$1" PATH="$work/wbin:$PATH" python3 -I -B "$pj" "${@:2}" --repo o/r --project me/2; }   # wrun <dir> <command> <args…>
# wwrites <dir>: how many mutations the fake gh received
wwrites() { grep -cE '^(AddItem|SetStatus|SetProjectField|SetIssueField|SetType|SetMilestone|AddLabels|RemoveLabels|SetParent|CreateIssue|AddComment) ' "$1/calls" 2>/dev/null || true; }
# wis <dir> <issue> <Python expression on the issue `i`>: the state file has it
wis() { python3 -I -B -c 'import json, sys; i = json.load(open(sys.argv[1], encoding="utf-8"))["issues"][sys.argv[2]]; sys.exit(0 if eval(sys.argv[3]) else 1)' "$1/state.json" "$2" "$3"; }
# wset <dir> <Python statements on the state `s`>: changes a case's state file
wset() { python3 -I -B -c 'import json, sys; p = sys.argv[1]; s = json.load(open(p, encoding="utf-8")); exec(sys.argv[2]); json.dump(s, open(p, "w", encoding="utf-8"), ensure_ascii=False)' "$1/state.json" "$2"; }
d=$(wcase show)
expect "W1 project show: type, Priority, Effort, Seq, Status, labels, milestone, parent and blockers in two lines" 0 "type Task · Priority Low · Effort XS · Seq 10 · Status Todo" wrun "$d" show 8
expect "W1b project show: ... the second line" 0 "labels ci · milestone 2.0.0 · parent #1 \(open\) · blocked by #6 \(closed\)" wrun "$d" show 8
expect "W1c project show: an issue only in another project of the owner isn't in this one" 0 "Status - \(not in the project\)" wrun "$d" show 4
expect "W1d project show: an issue number that doesn't exist is a usage error" 2 "no issue #99 in o/r" wrun "$d" show 99
expect "W1e project show: a repository gh can't see is a usage error, not a traceback" 2 "no repository o/nope" bash -c "WDIR='$d' PATH='$work/wbin':\$PATH python3 -I -B '$pj' show 8 --repo o/nope"
expect "W2 project ready: Todo issues by Priority (the field's option order), then Seq; maintainer-only and other repositories out" 0 "" bash -c "$(declare -f wrun); work='$work' pj='$pj'; [ \"\$(wrun '$d' ready | awk '{printf \"%s \", \$1}')\" = '#7 #10 #9 #8 #12 ' ]"
expect "W2b project ready: an open blocker is shown, a closed one isn't" 0 "^#7 +High +20 +Blocked  · blocked by #8$" wrun "$d" ready
expect "W2c project ready: a Todo issue whose blockers are all closed shows none" 0 "^#8 +Low +10 +Blocker$" wrun "$d" ready
expect "W2d project show and ready write nothing" 0 "" bash -c "[ \"\$($(declare -f wwrites); wwrites '$d')\" = 0 ]"
d=$(wcase board); wset "$d" 's["issues"]["10"]["board"] = "Backlog"; s["issues"]["3"]["board"] = "Todo"; s["issues"]["4"]["status"] = "Todo"'
expect "W2e project ready: the issue's status counts, not the board's column (#10 is in, #3 out), and a Todo issue outside the project is listed last, marked so" 0 "^#4 +- +- +Not in the project · not in the project$" bash -c "$(declare -f wrun); work='$work' pj='$pj'; out=\$(wrun '$d' ready); echo \"\$out\"; [ \"\$(awk '{printf \"%s \", \$1}' <<< \"\$out\")\" = '#7 #10 #9 #8 #12 #4 ' ]"
# The same board (#3 is a Draft that it shows as Todo, #10 a Todo that it shows as Backlog) for the commands that read one issue.
expect "W2g project show: the issue's status, not the board's column" 0 "· Status Todo$" wrun "$d" show 10
expect "W2h project start: a Draft that the board shows as Todo is refused" 1 "REFUSED: #3 has Status Draft, not Todo" wrun "$d" start 3
expect "W2i project status and triage: a Status that only the board shows is written" 0 "" bash -c "$(declare -f wrun wis); work='$work' pj='$pj'; wrun '$d' status 3 Todo | grep -qx 'set Status Todo' && wis '$d' 3 'i[\"status\"] == \"Todo\"' && wrun '$d' triage 10 --status Backlog | grep -qx 'set Status Backlog' && wis '$d' 10 'i[\"status\"] == \"Backlog\"'"
rm -f "$d/calls"; wset "$d" 's["issues"]["10"].update(status="Todo", board="Backlog")'
expect "W2j project status and triage: ... and one the issue has already isn't, whatever the board shows" 0 "" bash -c "$(declare -f wrun wwrites); work='$work' pj='$pj'; wrun '$d' status 10 todo | grep -qx 'Status Todo already' && wrun '$d' triage 10 --status Todo | grep -qx 'Status Todo already' && [ \"\$(wwrites '$d')\" = 0 ]"
d=$(wcase none); python3 -I -B -c 'import json, sys; p = sys.argv[1]; s = json.load(open(p, encoding="utf-8")); [i.update(status="Backlog") for i in s["issues"].values()]; json.dump(s, open(p, "w", encoding="utf-8"))' "$d/state.json"
expect "W2f project ready: no Todo issue says so" 0 "^no Todo issue without maintainer-only$" wrun "$d" ready
d=$(wcase triage)
expect "W3 project triage: sets every value given, names matched in any case" 0 "^set Status Todo$" wrun "$d" triage 3 --type bug --priority high --effort m --seq 12.25 --label ci --label "Ąę label" --remove-label BUG --parent 1 --milestone 2.0.0 --status todo
expect "W3b project triage: ... and the issue has them" 0 "" wis "$d" 3 'i["type"] == "Bug" and i["fields"] == {"Priority": "High", "Effort": "M"} and i["seq"] == 12.25 and sorted(i["labels"]) == ["area:repo", "ci", "Ąę label"] and i["parent"] == 1 and i["milestone"] == "2.0.0" and i["status"] == "Todo"'
expect "W3c project triage: ... and prints the issue as read back" 0 "type Bug · Priority High · Effort M · Seq 12.25 · Status Todo" wrun "$d" show 3
rm -f "$d/calls"
expect "W3d project triage: a re-run with the same values writes nothing" 0 "^nothing to change$" wrun "$d" triage 3 --type Bug --priority High --effort M --seq 12.25 --label ci --remove-label bug --parent 1 --milestone 2.0.0 --status Todo
expect "W3e project triage: ... no mutation at all" 0 "" bash -c "[ \"\$($(declare -f wwrites); wwrites '$d')\" = 0 ]"
d=$(wcase date)
expect "W3f project triage: --target-date sets the Target date issue field, found by name" 0 "^set Target date 2027-01-15$" wrun "$d" triage 3 --target-date 2027-01-15
expect "W3g project triage: ... show prints it, and a re-run writes nothing" 0 "Target date 2027-01-15 · Seq" bash -c "$(declare -f wrun); work='$work' pj='$pj'; wrun '$d' triage 3 --target-date 2027-01-15 | grep -q '^Target date 2027-01-15 already$' && [ \$(grep -c '^SetIssueDate ' '$d/calls') = 1 ] && wrun '$d' show 3"
expect "W3h project triage: a date that isn't YYYY-MM-DD or doesn't exist is a usage error" 0 "" bash -c "$(declare -f wrun); work='$work' pj='$pj'; for v in 2027-02-30 15.01.2027 2027-1-5; do wrun '$d' triage 3 --target-date \$v; [ \$? = 2 ] || exit 1; done"
d=$(wcase dry)
expect "W4 project triage --dry-run: prints each mutation with its variables" 0 "^would set Priority Urgent: mutation SetIssueField \{\"issueId\": \"I3\", \"fieldId\": \"FP\", \"optionId\": \"P0\"\}$" wrun "$d" triage 3 --priority urgent --status backlog --label ci --dry-run
expect "W4b project triage --dry-run: ... and writes nothing" 0 "" bash -c "[ \"\$($(declare -f wwrites); wwrites '$d')\" = 0 ] && cmp -s '$d/state.json' '$work/w-state.json'"
expect "W4c project triage --dry-run: an issue outside the project would be added first, its new item used after" 0 "^would set Seq 41: mutation SetProjectField .*\"itemId\": \"<id of the new project item>\"" bash -c "$(declare -f wrun); work='$work' pj='$pj'; out=\$(wrun '$d' triage 4 --seq 41 --dry-run); echo \"\$out\"; head -1 <<< \"\$out\" | grep -q '^would add #4 into project me/2: mutation AddItem'"
expect "W4d project status --dry-run: the Status is written on the issue, by name through REST" 0 "^would set Status Backlog: PATCH repos/o/r/issues/8 \{\"status\": \"Backlog\"\}$" wrun "$d" status 8 backlog --dry-run
d=$(wcase refuse)
expect "W5 project: a maintainer-only issue is refused (exit 1): triage" 1 "REFUSED: #5 is labelled maintainer-only" wrun "$d" triage 5 --priority low
expect "W5b project: ... start, status and note too, also on a dry run, with nothing written" 0 "" bash -c "$(declare -f wrun wwrites); work='$work' pj='$pj'; echo x > '$d/note.md'; for c in 'start 5' 'status 5 Backlog' 'note 5 --file $d/note.md' 'triage 5 --status Done --dry-run'; do wrun '$d' \$c; [ \$? = 1 ] || exit 1; done; [ \"\$(wwrites '$d')\" = 0 ]"
expect "W6 project: a closed issue is refused for triage" 1 "REFUSED: #6 is closed" wrun "$d" triage 6 --status Backlog
expect "W7 project start: refused while an open issue blocks it, naming the blocker and leaving the exception to the maintainer" 1 "REFUSED: #7 is blocked by #8 \(open\): start it only when they are closed, or when the maintainer decides it starts anyway$" wrun "$d" start 7
expect "W7b project status: the maintainer's override sets In progress anyway" 0 "^set Status In progress$" wrun "$d" status 7 "in progress"
d=$(wcase done)
expect "W7e project: a Status that closes the issue is refused (exit 1) for status, triage and new, naming who closes it, with nothing written" 1 "REFUSED: agents don't set Status Done, which closes the issue: a merged PR's .Closes #<n>. line closes it, and the maintainer closes an issue by hand" wrun "$d" status 3 done
expect "W7f project: ... Not planned and Duplicate too, and triage and new before anything is written (no CreateIssue)" 0 "" bash -c "$(declare -f wrun wwrites); work='$work' pj='$pj'; echo body > '$d/body.md'; for s in done 'not planned' DUPLICATE; do wrun '$d' status 3 \"\$s\"; [ \$? = 1 ] || exit 1; wrun '$d' triage 3 --priority High --status \"\$s\"; [ \$? = 1 ] || exit 1; wrun '$d' new --title T --body-file '$d/body.md' --status \"\$s\"; [ \$? = 1 ] || exit 1; done; [ \"\$(wwrites '$d')\" = 0 ]"
d=$(wcase renamed); wset "$d" 's["statuses"] = {("Ready" if n == "Todo" else n): i for n, i in s["statuses"].items()}'
expect "W7i project: a status GitHub renamed (a public preview) is an error naming it, not an empty list" 2 "error: o/r has no issue status Todo \(it has Draft, Backlog, Ready, In progress, In review, Done, Not planned, Duplicate\): GitHub changed its statuses" wrun "$d" ready
expect "W7j project: ... for every command, before anything else is read or written" 0 "" bash -c "$(declare -f wrun); work='$work' pj='$pj'; echo body > '$d/body.md'; rm -f '$d/calls'; for c in 'show 8' 'list' 'start 8' 'status 8 Backlog' 'triage 8 --seq 4' 'new --title T --body-file $d/body.md' 'note 8 --file $d/body.md'; do wrun '$d' \$c; [ \$? = 2 ] || exit 1; done; ! grep -vq '^Statuses ' '$d/calls'"
wset "$d" 's["statuses"] = {}'
expect "W7k project: ... and so is a repository without issue statuses" 2 "has no issue status Draft, Backlog, .* \(it has none\)" wrun "$d" ready
d=$(wcase start)
expect "W7g project start: an issue whose Status isn't Todo (Draft, Backlog, none) is refused, leaving it to the maintainer" 1 "REFUSED: #3 has Status Draft, not Todo: only the maintainer decides that it starts$" wrun "$d" start 3
expect "W7h project start: ... Backlog and an issue outside the project too, with nothing written" 0 "" bash -c "$(declare -f wrun wwrites); work='$work' pj='$pj'; rm -f '$d/calls'; wrun '$d' start 1; [ \$? = 1 ] || exit 1; out=\$(wrun '$d' start 4 2>&1); [ \$? = 1 ] && grep -qF 'REFUSED: #4 has Status (none), not Todo' <<< \"\$out\" && [ \"\$(wwrites '$d')\" = 0 ]"
expect "W7c project start: an issue whose only blocker is closed starts" 0 "^set Status In progress$" wrun "$d" start 8
expect "W7d project start: ... and a second start writes nothing" 0 "^Status In progress already$" wrun "$d" start 8
d=$(wcase unknown)
expect "W8 project triage: an unknown Priority is a usage error listing the options" 2 "unknown Priority 'Hgh': one of Urgent, High, Medium, Low" wrun "$d" triage 4 --priority Hgh
expect "W8b project triage: ... an unknown label, milestone, type, Status or parent too, before anything is written (not even the add to the project)" 0 "" bash -c "$(declare -f wrun wwrites); work='$work' pj='$pj'; for o in '--label nope' '--milestone 9.9' '--type Story' '--status Later' '--parent 99' '--parent 4' '--label ci --remove-label CI'; do wrun '$d' triage 4 \$o; [ \$? = 2 ] || exit 1; done; [ \"\$(wwrites '$d')\" = 0 ]"
expect "W8c project: an issue number that isn't digits, a bad Seq and a bad --project are usage errors" 0 "" bash -c "$(declare -f wrun); work='$work' pj='$pj'; wrun '$d' show abc; [ \$? = 2 ] || exit 1; wrun '$d' triage 3 --seq nan; [ \$? = 2 ] || exit 1; WDIR='$d' PATH='$work/wbin':\$PATH python3 -I -B '$pj' show 3 --project me; [ \$? = 2 ]"
d=$(wcase add)
expect "W9 project triage: an issue outside the project is added, then its fields are set on the new item" 0 "^add #4 into project me/2$" wrun "$d" triage 4 --status Todo --seq 40 --settle 0
expect "W9b project triage: ... and has them" 0 "" wis "$d" 4 'i["item"] == "PVTI4" and i["status"] == "Todo" and i["seq"] == 40'
d=$(wcase workflow); : > "$d/workflow"
expect "W9c project triage: Status overwritten by the project's workflow after the add is set again" 0 "^Status Todo didn't hold: setting it again$" wrun "$d" triage 4 --status Todo --settle 0
expect "W9d project triage: ... and holds" 0 "" wis "$d" 4 'i["status"] == "Todo"'
d=$(wcase late); echo 2 > "$d/workflow"
expect "W9g project triage: a newly added issue is read again after --settle, so a workflow Status that comes late is set again too" 0 "^Status Todo didn't hold: setting it again$" wrun "$d" triage 4 --status Todo --settle 0
expect "W9h project triage: ... and holds" 0 "" wis "$d" 4 'i["status"] == "Todo"'
d=$(wcase stuck); echo x > "$d/stuck"
expect "W9e project triage: a value that never holds fails (exit 1) after the retries, naming how often it was set again" 1 "FAILED: Status Todo didn't hold, set again 3 time\(s\)" wrun "$d" triage 3 --status Todo --settle 0
expect "W9f project triage: ... having set it four times" 0 "" bash -c "[ \$(grep -c '^SetStatus ' '$d/calls') = 4 ]"
d=$(wcase failstatus); echo SetStatus > "$d/fail"
expect "W9i project status: a refused write of the Status exits 3 with GitHub's message" 3 "^PATCH repos/o/r/issues/8: gh api failed \(1\): gh: Validation Failed \(HTTP 422\)$" wrun "$d" status 8 Backlog
d=$(wcase new); printf 'The body: ąę\n\nline 3\n' > "$d/body.md"
expect "W10 project new: creates the issue, prints its URL, then triages it" 0 "^https://github.com/o/r/issues/13$" wrun "$d" new --title "Nowe zadanie ąę" --body-file "$d/body.md" --type Task --priority Low --label area:repo --status Todo --settle 0
expect "W10b project new: ... with the title, the body as written, and the fields" 0 "" wis "$d" 13 'i["title"] == "Nowe zadanie ąę" and i["body"] == "The body: ąę\n\nline 3\n" and i["type"] == "Task" and i["fields"] == {"Priority": "Low"} and i["labels"] == ["area:repo"] and i["status"] == "Todo" and i["item"] == "PVTI13"'
expect "W10j project new: ... created as Draft, then set (one that starts as Backlog is made a Draft by the issue-status workflow)" 0 "" bash -c "grep -q '^CreateIssue .*\"statusId\": \"S0\"' '$d/calls' && grep -qx 'SetStatus 13 {\"status\": \"Todo\"}' '$d/calls'"
d=$(wcase newdraft); printf 'Body\n' > "$d/body.md"
expect "W10k project new: without --status the issue is a Draft, with no second write" 0 "^Status Draft already$" wrun "$d" new --title T --body-file "$d/body.md" --settle 0
expect "W10l project new: ... and stays one" 0 "" bash -c "! grep -q '^SetStatus ' '$d/calls' && $(declare -f wis); wis '$d' 13 'i[\"status\"] == \"Draft\" and i[\"item\"] == \"PVTI13\"'"
d=$(wcase newbacklog); printf 'Body\n' > "$d/body.md"
expect "W10m project new --status Backlog: created as Draft too, then Backlog" 0 "" bash -c "$(declare -f wrun wis); work='$work' pj='$pj'; wrun '$d' new --title T --body-file '$d/body.md' --status Backlog --settle 0 && grep -q '^CreateIssue .*\"statusId\": \"S0\"' '$d/calls' && wis '$d' 13 'i[\"status\"] == \"Backlog\"'"
d=$(wcase newrace); printf 'Body\n' > "$d/body.md"; : > "$d/autoadd"; echo 3 > "$d/workflow"
expect "W10f project new: when the auto-add workflow added the issue first, its late Status is still caught by the second read" 0 "^Status Todo didn't hold: setting it again$" wrun "$d" new --title T --body-file "$d/body.md" --status Todo --settle 0
expect "W10g project new: ... no second AddItem, and the Status holds" 0 "" bash -c "! grep -q '^AddItem ' '$d/calls' && $(declare -f wis); wis '$d' 13 'i[\"status\"] == \"Todo\"'"
d=$(wcase newbad); printf 'Body\n' > "$d/body.md"
expect "W10h project new: an unknown label (or another name) is a usage error before the issue is created, so a re-run opens no duplicate" 2 "unknown label 'nope'" wrun "$d" new --title T --body-file "$d/body.md" --label nope
expect "W10i project new: ... no CreateIssue sent, for a missing parent either" 0 "" bash -c "$(declare -f wrun); work='$work' pj='$pj'; wrun '$d' new --title T --body-file '$d/body.md' --parent 99; [ \$? = 2 ] && ! grep -qE '^(CreateIssue|AddItem) ' '$d/calls'"
d=$(wcase newdry); printf 'Body\n' > "$d/body.md"
expect "W10c project new --dry-run: would create, then would add the new issue and set its fields, writing nothing" 0 "^would add the new issue into project me/2: mutation AddItem \{\"projectId\": \"PRJ\", \"contentId\": \"<id of the new issue>\"\}$" wrun "$d" new --title T --body-file "$d/body.md" --priority High --dry-run
expect "W10d project new --dry-run: ... nothing written" 0 "" bash -c "[ \"\$($(declare -f wwrites); wwrites '$d')\" = 0 ] && cmp -s '$d/state.json' '$work/w-state.json'"
: > "$d/empty.md"
expect "W10e project new: a missing or empty body file, or an empty title, is a usage error before anything is written" 0 "" bash -c "$(declare -f wrun wwrites); work='$work' pj='$pj'; wrun '$d' new --title T --body-file '$d/nope.md'; [ \$? = 2 ] || exit 1; wrun '$d' new --title T --body-file '$d/empty.md'; [ \$? = 2 ] || exit 1; wrun '$d' new --title ' ' --body-file '$d/body.md'; [ \$? = 2 ] || exit 1; [ \"\$(wwrites '$d')\" = 0 ]"
d=$(wcase note); printf '## Design note\n\nŻółw: `code`\n' > "$d/note.md"
expect "W11 project note: posts the file as a comment and prints its URL" 0 "^https://github.com/o/r/issues/1#c1$" wrun "$d" note 3 --file "$d/note.md"
expect "W11b project note: ... the file as written" 0 "" wis "$d" 3 'i["comments"] == ["## Design note\n\nŻółw: `code`\n"]'
expect "W11c project note --dry-run: posts nothing" 0 "^would post a comment on #3: mutation AddComment" bash -c "$(declare -f wrun); work='$work' pj='$pj'; wrun '$d' note 3 --file '$d/note.md' --dry-run && python3 -I -B -c 'import json, sys; sys.exit(len(json.load(open(sys.argv[1], encoding=\"utf-8\"))[\"issues\"][\"3\"][\"comments\"]) != 1)' '$d/state.json'"
d=$(wcase parent)
expect "W12 project triage: another parent is replaced (replaceParent), and the output names the old one" 0 "^set parent #2 \(was #1\)$" wrun "$d" triage 8 --parent 2
expect "W12b project triage: ... with replaceParent true" 0 "" bash -c "grep -q '^SetParent .*\"replaceParent\": true' '$d/calls' && $(declare -f wis); wis '$d' 8 'i[\"parent\"] == 2'"
d=$(wcase fail); echo SetIssueField > "$d/fail"
expect "W13 project: a failing gh call exits 3 and names the operation" 3 "^SetIssueField: gh api graphql failed \(1\): gh: SetIssueField failed on purpose$" wrun "$d" triage 3 --priority High
d=$(wcase gone); echo SetIssueField > "$d/notfound"
expect "W13d project: a mutation's NOT_FOUND is an error (exit 3), not a field left empty" 3 "^SetIssueField: gh api graphql failed \(1\): Could not resolve to a node with the global id of 'gone'$" wrun "$d" triage 3 --priority High
d=$(wcase scopes); echo Issue > "$d/error"
expect "W13c project: a GraphQL error that isn't NOT_FOUND (a token without the project scope) exits 3 with GitHub's message, not as an issue outside the project" 3 "^Issue: gh api graphql failed \(1\): Your token has not been granted the required scopes$" wrun "$d" show 3
expect "W13b project: no gh on PATH exits 3 without a traceback" 3 "^gh: " env PATH=/nonexistent "$(command -v python3)" -I -B "$pj" show 3 --repo o/r
# wlist <dir> <list args…>: the issue numbers project.py list prints, in its order, on one line
wlist() { wrun "$@" | awk '/^#[0-9]/ {printf "%s ", $1}'; }
# The list state adds #13 (in the project without a Status, Seq 7), #14 (Draft, maintainer-only, Seq 4), #15 (closed, outside the
# project), #16 (maintainer-only, outside the project), #17 (closed, its board Draft), #18 (closed, Done) and #19 (closed, its board Draft,
# maintainer-only) to #2 and #4 (open, outside the project) and #6 (closed, Todo). The fake answers Items with every
# item and OpenIssues with every issue of o/r, closed ones too, so project.py's own filters are what keeps the others out.
d=$(wcase list); wset "$d" 's["issues"].update({"13": {"title": "No Status", "item": "PVTI13", "seq": 7}, "14": {"title": "Maintainer triage", "labels": ["maintainer-only"], "item": "PVTI14", "status": "Draft", "seq": 4}, "15": {"title": "Closed outside", "state": "CLOSED"}, "16": {"title": "Maintainer outside", "labels": ["maintainer-only"]}, "17": {"title": "Closed triage", "state": "CLOSED", "item": "PVTI17", "status": "Done", "board": "Draft"}, "18": {"title": "Closed done", "state": "CLOSED", "item": "PVTI18", "status": "Done"}, "19": {"title": "Closed maintainer", "state": "CLOSED", "labels": ["maintainer-only"], "item": "PVTI19", "status": "Done", "board": "Draft"}})'
expect "W14 project list --status Draft: Draft, no Status and outside the project, by Seq, then the ones without a Seq by number" 0 "" bash -c "$(declare -f wrun wlist); work='$work' pj='$pj'; [ \"\$(wlist '$d' list --status Draft)\" = '#13 #2 #3 #4 ' ]"
expect "W14b project list: an issue outside the project is marked so, with its labels, milestone and parent" 0 "^#4 +- +- +- +- +Not in the project · not in the project · labels - · milestone - · parent -$" wrun "$d" list --status draft
expect "W14c project list: ... an item without a Status shows -, and a header names the columns" 0 "^#13 +7 +- +- +- +No Status · labels - · milestone - · parent -$" bash -c "$(declare -f wrun); work='$work' pj='$pj'; out=\$(wrun '$d' list --status Draft); echo \"\$out\"; head -1 <<< \"\$out\" | grep -qE '^# +Seq +Status +Priority +Effort +Title$'"
expect "W14d project list --all: maintainer-only issues too, in the project and outside it" 0 "" bash -c "$(declare -f wrun wlist); work='$work' pj='$pj'; [ \"\$(wlist '$d' list --status Draft --all)\" = '#14 #13 #2 #3 #4 #16 ' ]"
expect "W14e project list: no --status lists every open issue of the repository, outside the project too; closed, maintainer-only and other repositories out" 0 "" bash -c "$(declare -f wrun wlist); work='$work' pj='$pj'; [ \"\$(wlist '$d' list)\" = '#1 #12 #13 #8 #9 #7 #10 #2 #3 #4 ' ]"
expect "W14f project list: every field of an issue in one line" 0 "^#8 +10 +Todo +Low +XS +Blocker · labels ci · milestone 2.0.0 · parent #1$" wrun "$d" list
rm -f "$d/calls"
expect "W14g project list --status (repeatable, any case): only those Statuses, no item without one and nothing outside the project" 0 "" bash -c "$(declare -f wrun wlist); work='$work' pj='$pj'; [ \"\$(wlist '$d' list --status todo --status BACKLOG)\" = '#1 #12 #8 #9 #7 #10 ' ]"
expect "W14h project list: an unknown Status is a usage error listing the Statuses" 2 "unknown Status 'Later': one of Draft, Backlog, Todo, In progress, In review, Done, Not planned, Duplicate" wrun "$d" list --status Todo --status Later
expect "W14i project list: no match says so" 0 "^no open issue with Status In progress or Done without maintainer-only$" wrun "$d" list --status "in progress" --status done
expect "W14j project list writes nothing" 0 "" bash -c "[ \"\$($(declare -f wwrites); wwrites '$d')\" = 0 ]"
expect "W14l project list: a last line names the closed issues whose board still shows one of the Statuses asked for (a workflow didn't run)" 0 "^closed, but the board shows an open Status \(the project's Item closed workflow didn't run\): #17 \(Draft\)$" wrun "$d" list --status Draft
expect "W14m project list: ... with no --status, every closed issue whose board isn't Done (not #18, Done; not #15, outside)" 0 "^closed, but the board shows an open Status .*: #6 \(Todo\), #17 \(Draft\)$" wrun "$d" list
expect "W14o project list --all: ... a closed maintainer-only issue too" 0 "^closed, but the board shows an open Status .*: #17 \(Draft\), #19 \(Draft\)$" wrun "$d" list --status Draft --all
expect "W14n project list: ... also after the no-match line, and none for Done or a Status no closed issue has" 0 "" bash -c "$(declare -f wrun); work='$work' pj='$pj'; wrun '$d' list --status todo | tail -1 | grep -qx 'closed, but the board .*: #6 (Todo)' && wrun '$d' list --status 'In progress' | grep -qx 'no open issue with Status In progress without maintainer-only' && ! wrun '$d' list --status Done | grep -q '^closed'"
expect "W14p project list: a board in step with the issues gives no line about it" 0 "" bash -c "$(declare -f wrun); work='$work' pj='$pj'; wrun '$d' list --all > '$d/out' && ! grep -q '^the board shows' '$d/out'"
# The board shows another Status than the issue for #3, #9, #13 (nothing on the issue), #10 (nothing on the board) and #14 (maintainer-only);
# #18 is closed as Not planned on both, #8's board differs in case only, which GitHub's sync ignores. #2 is Todo outside the project.
wset "$d" 'i = s["issues"]; i["3"]["board"] = "Triage"; i["9"]["board"] = "Backlog"; i["13"]["board"] = "In review"; i["10"]["board"] = None; i["14"]["board"] = "Todo"; i["18"].update(status="Not planned", board="Not planned"); i["8"]["board"] = "TODO"; i["2"]["status"] = "Todo"'
expect "W14q project list: the last line names the open issues whose board shows another Status than the issue" 0 "^the board shows another Status than the issue: #3 \(Draft, board Triage\), #9 \(Todo, board Backlog\), #10 \(Todo, board -\), #13 \(-, board In review\)$" bash -c "$(declare -f wrun); work='$work' pj='$pj'; wrun '$d' list | tail -1"
expect "W14r project list --status: ... only those where the issue or the board has one of the Statuses asked for" 0 "^the board shows another Status than the issue: #9 \(Todo, board Backlog\)$" wrun "$d" list --status Backlog
expect "W14s project list --all: ... maintainer-only ones too" 0 "^the board shows .*#13 \(-, board In review\), #14 \(Draft, board Todo\)$" wrun "$d" list --all
expect "W14t project list: the Status column and filter are the issue's: #9 is Todo, and #2, Todo outside the project, is listed by its Status" 0 "^#2 +- +Todo +- +- +Epic two · not in the project · " bash -c "$(declare -f wrun wlist); work='$work' pj='$pj'; wrun '$d' list --status Todo; [ \"\$(wlist '$d' list --status Todo)\" = '#12 #8 #9 #7 #10 #2 ' ] && [ \"\$(wlist '$d' list --status Backlog)\" = '#1 ' ]"
for c in list ready; do
  rm -f "$d/fail"
  expect "W14k project $c: a project gh can't see is a usage error" 2 "^project.py: error: no project me/9$" env WDIR="$d" PATH="$work/wbin:$PATH" python3 -I -B "$pj" "$c" --repo o/r --project me/9
  echo OpenIssues > "$d/fail"
  expect "W14u project $c: a failing gh call exits 3" 3 "^OpenIssues: gh api graphql failed" wrun "$d" "$c"
done
rm -f "$d/fail"
# A new issue the issue-status workflow failed on stays in Backlog, without a Priority: #20, and #21 (maintainer-only).
# #22 is an epic, which may have no Priority.
wset "$d" 's["issues"].update({"20": {"title": "New in Backlog", "item": "PVTI20", "status": "Backlog", "fields": {"Effort": "S"}}, "21": {"title": "Maintainer new", "labels": ["maintainer-only"], "item": "PVTI21", "status": "Backlog"}, "22": {"title": "Epic without a Priority", "type": "Epic", "item": "PVTI22", "status": "Backlog"}})'
expect "W14v project list --status Draft: an issue in Backlog without a Priority is listed too, marked so" 0 "^#20 +- +Backlog +- +S +New in Backlog · in Backlog without a Priority: not sorted yet · labels - · " wrun "$d" list --status Draft
expect "W14w project list --status Draft: ... and not one with a Priority (#1); the maintainer-only one only with --all" 0 "" bash -c "$(declare -f wrun wlist); work='$work' pj='$pj'; out=\$(wlist '$d' list --status draft); all=\$(wlist '$d' list --status Draft --all); [[ \" \$out\" == *' #20 '* && \" \$out\" != *' #1 '* && \" \$out\" != *' #21 '* && \" \$all\" == *' #21 '* ]]"
expect "W14y project list --status Draft: ... and not an epic without a Priority, which --status Backlog lists" 0 "" bash -c "$(declare -f wrun wlist); work='$work' pj='$pj'; out=\$(wlist '$d' list --status Draft --all); backlog=\$(wlist '$d' list --status Backlog); [[ \" \$out\" == *' #20 '* && \" \$out\" != *' #22 '* && \" \$backlog\" == *' #22 '* ]]"
expect "W14x project list: ... without the mark when Draft isn't asked for, with another --status or none" 0 "" bash -c "$(declare -f wrun); work='$work' pj='$pj'; for s in '--status Backlog' ''; do out=\$(wrun '$d' list \$s) || exit 1; grep -q '^#20 ' <<< \"\$out\" && ! grep -q 'not sorted yet' <<< \"\$out\" || exit 1; done"
# Past GitHub's page size of 100 (the #575/#576 miss at 323 items): 250 items (the 10 above and #100…#339,
# #339 the only Draft one, on the third page) and 271 issues of o/r (#340…#359 outside the project, at the end of the third page).
d=$(wcase many); wset "$d" 's["issues"].update({str(n): {"title": f"Item {n}", "item": f"PVTI{n}", "status": "Draft" if n == 339 else "Backlog", "seq": n, "fields": {"Priority": "Low"}} for n in range(100, 340)}); s["issues"].update({str(n): {"title": f"Outside {n}"} for n in range(340, 360)})'
expect "W15 project list: reads every page of items and of the repository's issues, each after the last one's cursor" 0 "" bash -c "$(declare -f wrun wlist); work='$work' pj='$pj'; [ \"\$(wlist '$d' list --status Draft)\" = \"#339 #2 #3 #4 \$(seq -s ' ' -f '#%g' 340 359) \" ] && [ \$(grep -c '^Items ' '$d/calls') = 3 ] && [ \$(grep -c '^OpenIssues ' '$d/calls') = 3 ] && grep -q '^Items .*\"after\": \"200\"' '$d/calls' && grep -q '^OpenIssues .*\"after\": \"200\"' '$d/calls'"
expect "W15b project list: ... and lists all 269 open issues of o/r that aren't maintainer-only without --status" 0 "" bash -c "$(declare -f wrun wlist); work='$work' pj='$pj'; [ \$(wlist '$d' list | wc -w) = 269 ]"
expect "W15c project list writes nothing, also on the path that reads the repository's issues" 0 "" bash -c "[ \"\$($(declare -f wwrites); wwrites '$d')\" = 0 ] && grep -q '^OpenIssues ' '$d/calls'"
wset "$d" 's["issues"]["359"].update(status="Todo", fields={"Priority": "Urgent"})'
expect "W15d project ready: reads every page of the repository's issues (the first one listed is on the third)" 0 "^#359 +Urgent " bash -c "$(declare -f wrun); work='$work' pj='$pj'; wrun '$d' ready | head -1"
# Past 100 labels and open milestones: 155 labels and 121 milestones, the ones asked for on the second page.
d=$(wcase labels)
expect "W16 project triage: up to 100 labels and milestones take no second query" 0 "" bash -c "$(declare -f wrun); work='$work' pj='$pj'; wrun '$d' triage 3 --label ci --milestone 2.0.0 > /dev/null && grep -q '^Repo ' '$d/calls' && ! grep -qE '^(Labels|Milestones) ' '$d/calls'"
d=$(wcase manylabels); wset "$d" 's["labels"].update({f"L {n}": f"LX{n}" for n in range(150)}); s["milestones"].update({f"M {n}": f"MX{n}" for n in range(120)})'
expect "W16b project triage: a label and a milestone past the first 100 are found on the next page" 0 "^set milestone M 119$" wrun "$d" triage 3 --label "l 149" --milestone "M 119"
expect "W16c project triage: ... and set, after one Labels and one Milestones query from Repo's cursor" 0 "" bash -c "$(declare -f wis); wis '$d' 3 '\"L 149\" in i[\"labels\"] and i[\"milestone\"] == \"M 119\"' && [ \$(grep -c '^Labels .*\"after\": \"100\"' '$d/calls') = 1 ] && [ \$(grep -c '^Milestones .*\"after\": \"100\"' '$d/calls') = 1 ]"
# The auto-add workflow adds the issue after project.py read it, so AddItem fails with "Content already exists in this project" (#588).
d=$(wcase lateadd); printf 'Body\n' > "$d/body.md"; : > "$d/lateadd"
expect "W17 project new: when the auto-add workflow adds the issue just before AddItem, its item is used and the run goes on" 0 "^#13 is in project me/2 already \(the auto-add workflow added it\)$" wrun "$d" new --title T --body-file "$d/body.md" --type Task --priority Low --label area:repo --seq 50 --status Todo --settle 0
expect "W17b project new: ... every field set, with one AddItem" 0 "" bash -c "$(declare -f wis); wis '$d' 13 'i[\"item\"] == \"PVTI13\" and i[\"status\"] == \"Todo\" and i[\"seq\"] == 50 and i[\"type\"] == \"Task\" and i[\"fields\"] == {\"Priority\": \"Low\"} and i[\"labels\"] == [\"area:repo\"]' && [ \$(grep -c '^AddItem ' '$d/calls') = 1 ]"
d=$(wcase lateghost); echo ghost > "$d/lateadd"
expect "W17c project triage: that error with the issue still outside the project is gh's failure (exit 3)" 3 "^AddItem: gh api graphql failed \(1\): Content already exists in this project$" wrun "$d" triage 4 --status Backlog --settle 0
# show --json (#640). wjson <dir> <issue> <Python expression on the object `j`>: exit code 0, stdout is one JSON object and nothing else, and it holds.
wjson() ( set -o pipefail; wrun "$1" show "$2" --json | python3 -I -B -c 'import json, sys; j = json.loads(sys.stdin.buffer.read().decode("utf-8")); sys.exit(0 if eval(sys.argv[1]) else 1)' "$3" )
d=$(wcase json); wset "$d" 's["issues"]["4"]["author"] = None; s["issues"]["8"].update(title="Zażółć gęślą jaźń", body="Treść: „ąę”\n\n```\ncode\n```\n", fields={"Priority": "Low", "Effort": "XS", "Target date": "2027-01-15"}, comments=["pierwszy: łódź", {"author": None, "body": "second"}, "third", "fourth", "fifth"])'
expect "W18 project show --json: every field show prints, the blockers and the parent with their state, and the author, date and body" 0 "" wjson "$d" 8 '{k: v for k, v in j.items() if k != "comments"} == {"number": 8, "title": "Zażółć gęślą jaźń", "url": "https://github.com/o/r/issues/8", "state": "OPEN", "author": "me", "date": "2026-12-31T00:00:00Z", "type": "Task", "priority": "Low", "effort": "XS", "otherFields": {"Target date": "2027-01-15"}, "seq": 10, "status": "Todo", "inProject": True, "labels": ["ci"], "milestone": "2.0.0", "parent": {"number": 1, "title": "Epic one", "state": "OPEN"}, "blockers": [{"number": 6, "title": "Closed", "state": "CLOSED"}], "body": "Treść: „ąę”\n\n```\ncode\n```\n"}'
rm -f "$d/calls"
expect "W18b project show --json: every comment across pages (three of two here), in order, with author (null for a deleted account), date and body" 0 "" wjson "$d" 8 '[c["body"] for c in j["comments"]] == ["pierwszy: łódź", "second", "third", "fourth", "fifth"] and [c["author"] for c in j["comments"]] == ["me", None, "me", "me", "me"] and j["comments"][4] == {"author": "me", "date": "2027-01-01T00:00:04Z", "body": "fifth"}'
expect "W18c project show --json: ... each page after the last one's cursor" 0 "^3 1$" bash -c "echo \$(grep -c '^Comments ' '$d/calls') \$(grep -c '^Comments .*\"after\": \"4\"' '$d/calls')"
expect "W18d project show --json: indented, and Polish characters aren't escaped" 0 "^  \"title\": \"Zażółć gęślą jaźń\",$" wrun "$d" show 8 --json
expect "W18e project show --json: an issue outside the project, without a body, comments or fields: null, empty and inProject false" 0 "" wjson "$d" 2 'j["comments"] == [] and j["body"] == "" and j["inProject"] is False and j["status"] is None and j["seq"] is None and j["priority"] is None and j["effort"] is None and j["otherFields"] == {} and j["milestone"] is None and j["parent"] is None and j["blockers"] == [] and j["labels"] == []'
expect "W18j project show --json: an issue opened by an account deleted since has a null author, and exits 0" 0 "" wjson "$d" 4 'j["author"] is None and j["number"] == 4 and j["title"] == "Not in the project"'
rm -f "$d/calls"
expect "W18f project show without --json prints the four lines as before and doesn't read the comments" 0 "" bash -c "$(declare -f wrun); work='$work' pj='$pj'; out=\$(wrun '$d' show 8) && [ \$(wc -l <<< \"\$out\") = 4 ] && ! grep -q '^Comments ' '$d/calls'"
echo Comments > "$d/fail"
expect "W18g project show --json: a comments page that can't be read exits 3 with nothing on stdout, not the issue without them" 0 "^Comments: gh api graphql failed" bash -c "$(declare -f wrun); work='$work' pj='$pj'; out=\$(wrun '$d' show 8 --json); [ \$? = 3 ] && [ -z \"\$out\" ]"
rm "$d/fail"; echo Issue > "$d/error"
expect "W18h project show --json: a token without the project scope exits 3 with GitHub's message and nothing on stdout" 0 "required scopes$" bash -c "$(declare -f wrun); work='$work' pj='$pj'; out=\$(wrun '$d' show 8 --json); [ \$? = 3 ] && [ -z \"\$out\" ]"
rm "$d/error"
expect "W18i project show --json: an unknown issue is a usage error with nothing on stdout" 0 "no issue #99 in o/r" bash -c "$(declare -f wrun); work='$work' pj='$pj'; out=\$(wrun '$d' show 99 --json); [ \$? = 2 ] && [ -z \"\$out\" ]"

# The In progress limit (#640), which an issue In review counts for too. wbusy <name> <PRs of #3 as JSON>: #1, #2 (added to the project) and #3 are In progress, #3 with those
# PRs; #8 and #9 are Todo. wfull <dir> <args…>: refused (exit 1) at the limit with no mutation sent; prints the issues that hold a slot.
wbusy() { local d; d=$(wcase "$1"); wset "$d" "[s['issues'][n].update(status='In progress', item='PVTI' + n) for n in '123']; s['issues']['3']['prs'] = json.loads('$2')"; echo "$d"; }
wfull() { local out; rm -f "$1/calls"; out=$(wrun "$@" 2>&1); [ $? = 1 ] && grep -q '^REFUSED: 3 issues In progress or In review hold a slot, and the limit is 3:$' <<< "$out" && [ "$(wwrites "$1")" = 0 ] && grep '^  #' <<< "$out"; }
d=$(wbusy two '[]'); wset "$d" 's["issues"]["3"]["status"] = "Backlog"'
expect "W19 project start: two issues In progress leave a slot, so the third starts" 0 "^set Status In progress$" wrun "$d" start 8
expect "W19b project start: ... without reading any PR (below the limit)" 0 "" bash -c "grep -q '^Items ' '$d/calls' && ! grep -qE '^(ClosingPrs|PrView|PrChecks|PrAlerts) ' '$d/calls'"
expect "W19c project start: ... and the fourth is refused, naming each issue that holds a slot and why, with nothing written" 0 "^  #8 \(In progress\) Blocker: no open PR closes it$" wfull "$d" start 9
expect "W19d project status: an issue already In progress isn't refused when every slot is taken" 0 "^Status In progress already$" wrun "$d" status 8 "in progress"
expect "W19e project start: ... nor by start" 0 "^Status In progress already$" wrun "$d" start 8
d=$(wbusy none '[]'); printf 'Body\n' > "$d/body.md"
for c in 'start 8' 'start 8 --dry-run' 'status 8 In\ progress' 'status 8 in\ PROGRESS --dry-run' 'triage 8 --status in\ progress' 'triage 4 --status In\ progress' "new --title T --body-file $d/body.md --status in\ progress"; do
  expect "W19f project ${c/"$d/"/}: refused with three issues In progress without a PR, with nothing written" 0 "^  #3 \(In progress\) Triaged: no open PR closes it$" bash -c "$(declare -f wrun wwrites wfull); work='$work' pj='$pj'; wfull '$d' $c"
done
expect "W19g project status and triage: another Status is set with every slot taken, and the items aren't read for it" 0 "" bash -c "$(declare -f wrun); work='$work' pj='$pj'; rm -f '$d/calls'; wrun '$d' status 8 Backlog | grep -qx 'set Status Backlog' && wrun '$d' triage 8 --status Todo | grep -qx 'set Status Todo' && ! grep -q '^Items ' '$d/calls'"
d=$(wbusy green '[{"number": 101, "checks": ["pass", "pass", "skipping"]}]')
expect "W20 project start: three In progress, one with an open, ready and green PR (a skipped check is fine), leave a slot" 0 "^set Status In progress$" wrun "$d" start 8
expect "W20j project start: ... after reading that PR's code-scanning alerts, of which none is open" 0 "" grep -qx 'PrAlerts 101' "$d/calls"
d=$(wbusy green2 '[{"number": 101, "draft": true, "checks": ["pass"]}, {"number": 102, "state": "CLOSED", "checks": ["pass"]}, {"number": 103, "checks": ["pass"]}]')
expect "W20a project status: ... also when that PR is on the second page of the issue's PRs, after a draft and a closed one" 0 "^set Status In progress$" wrun "$d" status 8 "In progress"
while IFS='|' read -r reason prs; do
  d=$(wbusy busy "$prs")
  expect "W20b project start: refused, with nothing written: $reason" 0 "^  #3 \(In progress\) Triaged: $reason$" wfull "$d" start 8
  expect "W20c project status: ... and so is status: $reason" 0 "^  #3 \(In progress\) Triaged: $reason$" wfull "$d" status 8 "In progress"
done <<'CASES'
PR #101 is a draft|[{"number": 101, "draft": true, "checks": ["pass", "pass"]}]
PR #101 isn't green: 1 passed, 1 pending|[{"number": 101, "checks": ["pass", "pending"]}]
PR #101 isn't green: 1 passed, 1 failed|[{"number": 101, "checks": ["pass", "fail"]}]
PR #101 isn't green: 1 passed, 1 cancelled|[{"number": 101, "checks": ["pass", "cancel"]}]
PR #101 isn't green: 2 skipped|[{"number": 101, "checks": ["skipping", "skipping"]}]
PR #101 isn't green: no checks · CodeQL not finished|[{"number": 101, "checks": []}]
PR #101 conflicts with develop|[{"number": 101, "mergeable": "CONFLICTING", "merge_state": "DIRTY", "checks": ["pass", "pass"]}]
PR #101 conflicts with develop|[{"number": 101, "mergeable": "UNKNOWN", "merge_state": "DIRTY", "checks": ["pass"]}]
GitHub doesn't know yet whether PR #101 conflicts with its base .*|[{"number": 101, "mergeable": "UNKNOWN", "merge_state": "UNKNOWN", "checks": ["pass", "pass"]}]
no open PR closes it|[{"number": 101, "state": "MERGED", "checks": ["pass"]}, {"number": 102, "state": "CLOSED", "checks": ["pass"]}]
PR #101 has 1 open code-scanning alert\(s\)|[{"number": 101, "checks": ["pass", "pass"], "alerts": ["cs/x"]}]
PR #101 has 2 open code-scanning alert\(s\); PR #102 is a draft|[{"number": 101, "checks": ["pass"], "alerts": ["cs/x", "zizmor/y"]}, {"number": 102, "draft": true, "checks": ["pass"]}]
PR #101 is a draft; PR #102 isn't green: 1 passed, 1 failed|[{"number": 101, "draft": true, "checks": ["pass"]}, {"number": 102, "checks": ["pass", "fail"]}]
CASES
d=$(wbusy nocodeql '[{"number": 101, "checks": [null, "pass"]}]')
expect "W20d project start: ... a PR whose CodeQL check isn't registered yet (right after a push) isn't green" 0 "^  #3 \(In progress\) Triaged: PR #101 isn't green: 1 passed · CodeQL not finished$" wfull "$d" start 8
d=$(wbusy labels '[]'); wset "$d" 's["issues"]["1"]["status"] = "Backlog"; s["issues"]["5"]["status"] = "In progress"; s["issues"]["4"]["status"] = "In progress"'
expect "W20e project start: an In progress issue outside the project holds a slot too" 0 "^  #4 \(In progress\) Not in the project: no open PR closes it$" wfull "$d" start 8
expect "W20h project start: ... and a maintainer-only one In progress isn't listed in the refusal" 0 "" bash -c "$(declare -f wrun wwrites wfull); work='$work' pj='$pj'; out=\$(wfull '$d' start 8) && [ \"\$(awk '{printf \"%s \", \$1}' <<< \"\$out\")\" = '#2 #3 #4 ' ]"
wset "$d" 's["issues"]["4"]["status"] = "Done"; s["issues"]["4"]["state"] = "CLOSED"'
expect "W20i project start: ... nor counted: two issues and a maintainer-only one In progress leave a slot" 0 "^set Status In progress$" wrun "$d" start 8
d=$(wbusy unseen '[]'); wset "$d" 's["issues"]["3"]["status"] = "Backlog"; s["pull_request"] = "In progress"'
expect "W20f project start: a pull request with Status In progress isn't an issue, so it holds no slot" 0 "^would set Status In progress: " wrun "$d" start 8 --dry-run
wset "$d" 's["unseen"] = "In review"'
expect "W20g project start: ... but an item that the token can't see and the board shows In review may be one, so it counts" 0 "^REFUSED: 3 issues In progress or In review" bash -c "$(declare -f wrun); work='$work' pj='$pj'; wrun '$d' start 8 2>&1 | tee '$d/out'; grep -qxF \"  (gh can't see this item)\" '$d/out'"
# In review: GitHub sets it when a linked PR is ready for review, whatever its checks say.
d=$(wbusy review '[{"number": 101, "checks": ["pass", "fail"]}]'); wset "$d" 's["issues"]["3"]["status"] = "In review"'
expect "W20k project start: an issue In review whose PR has a failed check holds its slot" 0 "^  #3 \(In review\) Triaged: PR #101 isn't green: 1 passed, 1 failed$" wfull "$d" start 8
expect "W20l project status: In review needs a slot as In progress does" 0 "^  #3 \(In review\) Triaged: " wfull "$d" status 8 "in review"
expect "W20m project status: ... but a move between the two doesn't, either way" 0 "" bash -c "$(declare -f wrun); work='$work' pj='$pj'; wrun '$d' status 2 'In review' | grep -qx 'set Status In review' && wrun '$d' status 2 'In progress' | grep -qx 'set Status In progress'"
expect "W20n project start: an issue In review isn't Todo: refused" 1 "REFUSED: #3 has Status In review, not Todo" wrun "$d" start 3
wset "$d" 's["issues"]["3"]["prs"][0]["checks"] = ["pass", "pass"]'
expect "W20o project start: ... and an In review issue whose PR is ready for the maintainer frees its slot" 0 "^set Status In progress$" wrun "$d" start 8
# GitHub starts an issue itself when a PR is linked, without the limit: four of them hold a slot here.
d=$(wbusy fourth '[]'); wset "$d" 's["issues"]["9"]["status"] = "In progress"'
expect "W20p project start: a fourth issue that GitHub made In progress is listed with the others, and nothing is moved back" 1 "^REFUSED: 4 issues In progress or In review hold a slot, and the limit is 3:$" wrun "$d" start 8
expect "W20q project start: ... nothing written" 0 "" bash -c "[ \"\$($(declare -f wwrites); wwrites '$d')\" = 0 ] && $(declare -f wis); wis '$d' 9 'i[\"status\"] == \"In progress\"'"
# The board alone says that #8 was started: that gives it no slot of its own.
d=$(wbusy boardonly '[]'); wset "$d" 's["issues"]["8"]["board"] = "In progress"'
expect "W20r project status: with every slot taken, an issue that only the board shows In progress is refused" 0 "^  #3 \(In progress\) Triaged: " wfull "$d" status 8 "In progress"
expect "W20s project triage: ... and so it is by triage" 0 "^  #3 \(In progress\) Triaged: " wfull "$d" triage 8 --status "In progress"
d=$(wbusy otherrepo '[]'); wset "$d" 's["issues"]["3"]["status"] = "Backlog"; s["issues"]["11"]["status"] = "In progress"'
expect "W20t project start: an In progress issue of another repository in the project holds a slot, its PRs read there" 0 "^  #11 \(In progress\) Other repository: no open PR closes it$" wfull "$d" start 8
expect "W20u project start: ... asked for in that repository" 0 "" grep -q '^ClosingPrs .*"name": "other", "number": 11, "owner": "o"' "$d/calls"
# 250 items in the project; the three In progress are on its third page.
d=$(wcase manybusy); wset "$d" 's["issues"].update({str(n): {"title": f"Item {n}", "item": f"PVTI{n}", "status": "In progress" if n > 336 else "Backlog"} for n in range(100, 340)})'
expect "W21 project start: issues In progress past the first 100 items count" 0 "^  #339 \(In progress\) Item 339: no open PR closes it$" wfull "$d" start 8
d=$(wbusy unread '[{"number": 101, "checks": ["pass"]}]')
for op in Items OpenIssues ClosingPrs PrView; do
  echo "$op" > "$d/fail"
  expect "W21b project start and status: a failed $op read exits 3, with nothing written" 0 "" bash -c "$(declare -f wrun wwrites); work='$work' pj='$pj'; for c in 'start 8' 'start 8 --dry-run' 'status 8 in\ progress'; do eval \"wrun '$d' \$c\"; [ \$? = 3 ] || exit 1; done; [ \"\$(wwrites '$d')\" = 0 ]"
done
echo PrChecks > "$d/fail"
expect "W21c project start: a failed read of a PR's checks (gh exits 1 without output) doesn't count as green: refused" 0 "^  #3 \(In progress\) Triaged: PR #101 isn't green: no checks" wfull "$d" start 8
echo PrAlerts > "$d/fail"
for c in 'start 8' 'start 8 --dry-run' 'status 8 in\ progress'; do
  expect "W21d project $c: a green PR whose code-scanning alerts can't be read isn't ready: refused, with nothing written" 0 "^  #3 \(In progress\) Triaged: PR #101's code-scanning alerts can't be read: .*HTTP 403" bash -c "$(declare -f wrun wwrites wfull); work='$work' pj='$pj'; wfull '$d' $c"
done

# ---------- X: benchmarks/compare.py (--base-params, #465; duplicate benchmarks), on generated BenchmarkDotNet JSON exports ----------
cmp="$repo/benchmarks/compare.py"
# xexport <file> <Method|Parameters|Mean ns[|Median ns]>...: an export of CheckComparisonBenchmarks with the parameters as BenchmarkDotNet
# writes them (NAME=VALUE joined with '&'; DisplayInfo shows them joined with ', ', after the job). As in the real run, the two
# sides differ by namespace: OpenUrzednik.Benchmarks.ThirdParty for a library*.json file, OpenUrzednik.Benchmarks.Comparison else.
xexport() {
  local file="$1" items="" sep="" spec method params mean median ns=OpenUrzednik.Benchmarks.Comparison; shift
  case "$(basename "$file")" in library*) ns=OpenUrzednik.Benchmarks.ThirdParty ;; esac
  for spec in "$@"; do
    IFS='|' read -r method params mean median <<< "$spec"
    items+="$sep{\"Namespace\": \"$ns\", \"Type\": \"CheckComparisonBenchmarks\", \"FullName\": \"$ns.CheckComparisonBenchmarks.$method\", \"Method\": \"$method\", \"Parameters\": \"$params\", \"DisplayInfo\": \"CheckComparisonBenchmarks.$method: .NET 10.0(Runtime=.NET 10.0, Toolchain=net10.0)${params:+ [${params//&/, }]}\", \"Statistics\": {\"Mean\": $mean, \"Median\": ${median:-$mean}, \"Percentiles\": {\"P95\": $mean}}, \"Memory\": {\"BytesAllocatedPerOperation\": 512}}"
    sep=", "
  done
  mkdir -p "$(dirname "$file")"
  printf '{"Title": "x", "Benchmarks": [%s]}\n' "$items" > "$file"
}
x="$work/x"; xjob=".NET 10.0(Runtime=.NET 10.0, Toolchain=net10.0)"
# The package's side runs every profile; the library's side has one variant, without the parameter.
xexport "$x/package.json" "CheckListed|Profile=Balanced|200" "CheckListed|Profile=Memory|500" "CheckListed|Profile=Speed|150"
xexport "$x/library.json" "CheckListed||100"
xexport "$x/library-slow.json" "CheckListed||400"
expect "X1 compare.py --base-params Profile=Balanced: the profile's row pairs with the library's row without the parameter (1 compared, nothing in one run only)" 0 "" bash -c "out=\$(python3 -I -B '$cmp' '$x/package.json' '$x/library.json' --base-params Profile=Balanced) || exit 1; echo \"\$out\"; grep -q '^1 compared, 0 regression' <<< \"\$out\" && grep -qF '| CheckComparisonBenchmarks.CheckListed $xjob | 200.00 ns → 100.00 ns |' <<< \"\$out\" && ! grep -q 'only in' <<< \"\$out\""
expect "X1b compare.py --base-params Profile=Memory: ... another value takes that profile's row" 0 "^\| CheckComparisonBenchmarks.CheckListed .* \| 500.00 ns → 100.00 ns \|" python3 -I -B "$cmp" "$x/package.json" "$x/library.json" --base-params Profile=Memory
expect "X1c compare.py --base-params: a paired row that regressed counts (exit 1), as a key mismatch's 0 compared wouldn't" 1 "^1 compared, 1 regression" python3 -I -B "$cmp" "$x/package.json" "$x/library-slow.json" --base-params Profile=Speed
expect "X1d compare.py: without --base-params nothing pairs (the mismatch X1 guards against: 0 compared, exit 0)" 0 "" bash -c "out=\$(python3 -I -B '$cmp' '$x/package.json' '$x/library.json') || exit 1; echo \"\$out\"; grep -q '^0 compared' <<< \"\$out\" && grep -q '^3 benchmark(s) only in the baseline:' <<< \"\$out\" && grep -q '^1 benchmark(s) only in the candidate:' <<< \"\$out\""
xexport "$x/package-median.json" "CheckListed|Profile=Balanced|200|100"
xexport "$x/library-median.json" "CheckListed||210|150"
expect "X1e compare.py --base-params with --metrics median (#548): the paired row's median regression counts" 1 "^1 compared, 1 regression\(s\) above 10% \(median\)" python3 -I -B "$cmp" "$x/package-median.json" "$x/library-median.json" --base-params Profile=Balanced --metrics median
expect "X1f compare.py --base-params: ... and not with the default metrics, the mean grew 5 %" 0 "^\| CheckComparisonBenchmarks.CheckListed .* \| 200.00 ns → 210.00 ns \| \+5.0% \| 100.00 ns → 150.00 ns \| \+50.0% \|" python3 -I -B "$cmp" "$x/package-median.json" "$x/library-median.json" --base-params Profile=Balanced
# A baseline benchmark without the parameter, and one whose value only starts with the one asked for, are left out.
xexport "$x/package-mixed.json" "CheckListed|Profile=Balanced|200" "CheckListed|Profile=BalancedLarge|900" "Unprofiled||90"
xexport "$x/library-mixed.json" "CheckListed||100" "Unprofiled||80"
expect "X2 compare.py --base-params: a baseline benchmark without the parameter is skipped: not compared, not 'only in the baseline', its candidate 'only in the candidate'" 0 "" bash -c "out=\$(python3 -I -B '$cmp' '$x/package-mixed.json' '$x/library-mixed.json' --base-params Profile=Balanced) || exit 1; echo \"\$out\"; grep -q '^1 compared' <<< \"\$out\" && ! grep -q 'only in the baseline' <<< \"\$out\" && grep -q '^1 benchmark(s) only in the candidate:' <<< \"\$out\" && grep -qxF -- '- CheckComparisonBenchmarks.Unprofiled $xjob' <<< \"\$out\" && ! grep -q '^| CheckComparisonBenchmarks.Unprofiled' <<< \"\$out\""
expect "X2b compare.py --base-params: ... and a value matches whole (Profile=BalancedLarge isn't Profile=Balanced)" 0 "^\| CheckComparisonBenchmarks.CheckListed .* \| 200.00 ns → 100.00 ns \|" python3 -I -B "$cmp" "$x/package-mixed.json" "$x/library-mixed.json" --base-params Profile=Balanced
# Several parameters, joined with '&': the selected one taken out of the middle, the others kept in their order and separator.
xexport "$x/package-many.json" "CheckMany|Pairs=1024&Profile=Speed&Workers=4|300" "CheckMany|Pairs=1024&Profile=Memory&Workers=4|700"
xexport "$x/library-many.json" "CheckMany|Pairs=1024&Workers=4|100"
xexport "$x/library-none.json" "CheckMany||100"
expect "X3 compare.py --base-params with parameters joined by '&': the rest stays in the name and pairs with the candidate's" 0 "" bash -c "out=\$(python3 -I -B '$cmp' '$x/package-many.json' '$x/library-many.json' --base-params Profile=Speed) || exit 1; echo \"\$out\"; grep -q '^1 compared' <<< \"\$out\" && grep -qF '| CheckComparisonBenchmarks.CheckMany [Pairs=1024&Workers=4] $xjob | 300.00 ns → 100.00 ns |' <<< \"\$out\" && ! grep -q 'only in' <<< \"\$out\""
expect "X3b compare.py --base-params NAME=VALUE, NAME=VALUE (any order, a space after the comma): all of them taken out" 0 "" bash -c "out=\$(python3 -I -B '$cmp' '$x/package-many.json' '$x/library-none.json' --base-params 'Workers=4, Profile=Memory,Pairs=1024') || exit 1; echo \"\$out\"; grep -q '^1 compared' <<< \"\$out\" && grep -qF '| CheckComparisonBenchmarks.CheckMany $xjob | 700.00 ns → 100.00 ns |' <<< \"\$out\" && ! grep -q 'only in' <<< \"\$out\""
# Only '&' separates the parameters in the JSON export: a comma inside a value (an array parameter) stays in it.
xexport "$x/package-array.json" "CheckMany|Sizes=[1, 2]&Profile=Speed|300"
xexport "$x/library-array.json" "CheckMany|Sizes=[1, 2]|100"
expect "X3c compare.py --base-params: a comma inside a parameter's value doesn't split it" 0 "" bash -c "out=\$(python3 -I -B '$cmp' '$x/package-array.json' '$x/library-array.json' --base-params Profile=Speed) || exit 1; echo \"\$out\"; grep -q '^1 compared' <<< \"\$out\" && grep -qF '| CheckComparisonBenchmarks.CheckMany [Sizes=[1, 2]] $xjob | 300.00 ns → 100.00 ns |' <<< \"\$out\""
expect "X4 compare.py --base-params without '=' is a usage error (exit 2)" 2 "--base-params takes NAME=VALUE pairs" python3 -I -B "$cmp" "$x/package.json" "$x/library.json" --base-params Profile
expect "X4b compare.py --base-params: ... also when one of several pairs lacks it" 2 "--base-params takes NAME=VALUE pairs" python3 -I -B "$cmp" "$x/package.json" "$x/library.json" --base-params "Profile=Balanced,Memory"
# A run folder with a subfolder per commit holds the same benchmarks twice: the later file would replace the earlier one's rows.
xexport "$x/run/develop/a-report-full-compressed.json" "CheckListed||100"
xexport "$x/run/465/a-report-full-compressed.json" "CheckListed||105"
expect "X5 compare.py: a benchmark found in two files of a folder is a usage error (exit 2) naming the benchmark and both files" 2 "^error: CheckComparisonBenchmarks.CheckListed .*\) is in .*/run/465/a-report-full-compressed.json and in .*/run/develop/a-report-full-compressed.json: pass one set of results" python3 -I -B "$cmp" "$x/run" "$x/library.json"
expect "X5b compare.py: ... in the candidate too" 2 "is in .*/run/465/.* and in .*/run/develop/" python3 -I -B "$cmp" "$x/library.json" "$x/run"
expect "X5c compare.py: ... and twice in one file names it once" 2 "^error: CheckComparisonBenchmarks.CheckListed .* is twice in .*/twice.json:" bash -c "$(declare -f xexport); xexport '$x/twice.json' 'CheckListed||100' 'CheckListed||110'; python3 -I -B '$cmp' '$x/twice.json' '$x/library.json'"
expect "X5d compare.py: each subfolder alone loads (one set of results)" 0 "^1 compared" python3 -I -B "$cmp" "$x/run/develop" "$x/run/465"
# --base-params that pairs nothing is a usage error, not a "0 compared" that exits 0 (a typo in a value, the wrong export).
expect "X6 compare.py --base-params with a value no baseline benchmark has: exit 2, listing the baseline's parameter sets" 2 "^error: no baseline benchmark has Profile=Fast; the baseline's parameter sets: \(no parameters\), Profile=Balanced, Profile=BalancedLarge$" python3 -I -B "$cmp" "$x/package-mixed.json" "$x/library-mixed.json" --base-params Profile=Fast
expect "X6b compare.py --base-params: baseline benchmarks that have it but none in the candidate is a usage error too" 2 "^error: --base-params Profile=Balanced pairs no benchmark: 1 baseline benchmark\(s\) have it, none of them is in the candidate$" python3 -I -B "$cmp" "$x/package.json" "$x/library-many.json" --base-params Profile=Balanced
expect "X6c compare.py --base-params: ... but a --filter that leaves nothing of a pairing run isn't (0 compared, exit 0)" 0 "^0 compared" python3 -I -B "$cmp" "$x/package.json" "$x/library.json" --base-params Profile=Balanced --filter Nothing
# The committed run of #465: its two sides differ by namespace and project, and pair only through the class, method and job.
xrun="$repo/docs/benchmarks/2026-12-31-offline-library-comparison"
expect "X7 compare.py on the committed library comparison (package against library, --base-params Profile=Balanced): all 5 benchmarks pair, none in one run only" 0 "" bash -c "out=\$(python3 -I -B '$cmp' '$xrun/package' '$xrun/library' --base-params Profile=Balanced); code=\$?; echo \"\$out\"; [ \$code = 1 ] && grep -q '^5 compared' <<< \"\$out\" && ! grep -q 'only in' <<< \"\$out\""

# ---------- Y: benchmarks/stalls.py (#548, #620), on generated WriteStallBenchmarks logs and the committed run ----------
stl="$repo/benchmarks/stalls.py"
# ylog <file> <total ms>...: a log as StallLog.cs writes it (the # header lines, the column row, one row per timed write, sequence
# from 1; NaN, a missing counter, as an empty field). The header facts come from $yvolume, $ydisk and $ydefender; the flush is the
# total less 60 ms, the CPU clock is missing, the other columns but the sequence and the time are constant.
yvolume='C:\ NTFS, 136.2 GB free of 498.8 GB'; ydisk='CT500P3PSSD8, NVMe, 500.1 GB'; ydefender='real-time protection on; folder excluded: no'
ylog() {
  local file="$1" seq=0 total name; shift
  name="$(basename "$file" .csv)"
  mkdir -p "$(dirname "$file")"
  {
    printf '# run: %s\n# case: %s, .NET 10.0.16\n' "$(basename "$(dirname "$file")")" "${name%-*-*-*-*}"
    printf '# work directory: %s\n' '%LOCALAPPDATA%\OpenUrzednik\benchmarks\real\work\WriteStallBenchmarks'
    printf '# volume: %s\n# disk: %s\n# defender: %s\n' "$yvolume" "$ydisk" "$ydefender"
    printf '# counters missing: CpuPerformance\n# idle pause: 60 s; disk writes 34 MB, Defender CPU 5.89 s, dirty cache 0.3 MB at its end\n'
    printf '%s\n' 'sequence,utc,total_ms,write_ms,flush_ms,before_close_ms,close_ms,after_close_ms,check_ms,delete_ms,cooldown_ms,free_gb,defender_cpu_s,disk_write_mb,disk_write_latency_ms,disk_queue,dirty_start_mb,dirty_end_mb,cpu_busy_pct,cpu_perf_pct,gap_defender_cpu_s,gap_disk_write_mb'
    for total in "$@"; do
      seq=$((seq+1))
      printf '%d,2026-12-31T06:%02d:00.000Z,%s,40,%s,15.5,0.15,0.01,0.004,16.37,0,136.248,0.016,237.9,0.25,0.4,0.14,0.23,4.6,,2.891,3.803\n' \
        "$seq" "$seq" "$total" "$((total-60))"
    done
  } > "$file"
}
y="$work/y"
# One launch, in an order the script must sort. The first row (BenchmarkDotNet's jitting iteration) is left out; of the other 8,
# the 25th percentile is 110 ms, so with --factor 2 a stall takes more than 220 ms: 220 itself isn't one, 230 is. More than half
# of them stall, so a median-based test (225 ms, over 450 ms) would find 3, as would the percentile one place up (120, over 240).
ylog "$y/runs/run1/BinaryRestore-Package-net10-20261231-053457-38064.csv" 9999 600 100 230 700 110 220 500 120
expect "Y1 stalls.py on a run's folder: the stall test takes more than twice the 25th percentile (8 iterations, 4 stalls, typical 110, median 225, worst 700, 79 % of the time)" 0 "" bash -c "out=\$(python3 -I -B '$stl' '$y/runs/run1') || exit 1; echo \"\$out\"; grep -qxF '| run1 / BinaryRestore-Package-net10 | 8 | 4 | 110 | 225 | 700 | 79 % |' <<< \"\$out\""
expect "Y1b stalls.py: per case the medians of each column over the normal and the stalled iterations (an empty field ignored, '-' for none)" 0 "" bash -c "out=\$(python3 -I -B '$stl' '$y/runs/run1') || exit 1; echo \"\$out\"; grep -qxF '### run1 / BinaryRestore-Package-net10' <<< \"\$out\" && grep -qxF 'Medians over 4 normal and 4 stalled iterations.' <<< \"\$out\" && grep -qxF '| total (ms) | 115 | 550 |' <<< \"\$out\" && grep -qxF '| flush to disk (ms) | 55.00 | 490 |' <<< \"\$out\" && grep -qxF '| free space (GB) | 136 | 136 |' <<< \"\$out\" && grep -qxF '| disk write latency (ms) | 0.25 | 0.25 |' <<< \"\$out\" && grep -qxF '| CPU clock (% of nominal) | - | - |' <<< \"\$out\" && [ \"\$(grep -c '^| ' <<< \"\$out\")\" = 21 ]"
expect "Y1c stalls.py --factor 3: a stall takes more than 330 ms (3 stalls, 70 % of the time)" 0 "^\| run1 / BinaryRestore-Package-net10 \| 8 \| 3 \| 110 \| 225 \| 700 \| 70 % \|$" python3 -I -B "$stl" "$y/runs/run1" --factor 3
expect "Y1d stalls.py on one CSV: the same case, its run the file's folder" 0 "^\| run1 / BinaryRestore-Package-net10 \| 8 \| 4 \| 110 \| 225 \| 700 \| 79 % \|$" python3 -I -B "$stl" "$y/runs/run1/BinaryRestore-Package-net10-20261231-053457-38064.csv"
# Two launches of one case in one run (the files differ only in time and process id): read together, each file's first row left
# out. The second launch's header names another volume free space (left out: once per run) and another Defender state (kept).
ylog "$y/runs/two-launches/JsonDecode-KeepFiles-StallDir-net10-20261231-064616-31668.csv" 9999 100 300
yvolume='C:\ NTFS, 135.9 GB free of 498.8 GB'; ydefender='real-time protection on; folder excluded: yes (C:\oun-stalls)'
ylog "$y/runs/two-launches/JsonDecode-KeepFiles-StallDir-net10-20261231-064749-28776.csv" 8888 120 140
yvolume='C:\ NTFS, 136.2 GB free of 498.8 GB'; ydefender='real-time protection on; folder excluded: no'
expect "Y2 stalls.py: the launches of one case in a run are one case, each file's first row left out (4 iterations, worst 300, not 9,999)" 0 "" bash -c "out=\$(python3 -I -B '$stl' '$y/runs/two-launches') || exit 1; echo \"\$out\"; grep -qxF '| two-launches / JsonDecode-KeepFiles-StallDir-net10 | 4 | 1 | 100 | 130 | 300 | 45 % |' <<< \"\$out\" && [ \"\$(grep -c '^| two-launches' <<< \"\$out\")\" = 1 ]"
expect "Y3 stalls.py: the run's machine from the headers: the volume once (the first file's), the disk and Defender lines whenever they differ" 0 "" bash -c "out=\$(python3 -I -B '$stl' '$y/runs/two-launches') || exit 1; echo \"\$out\"; grep -qxF -- '- **two-launches**: volume: C:\\ NTFS, 136.2 GB free of 498.8 GB; disk: CT500P3PSSD8, NVMe, 500.1 GB; defender: real-time protection on; folder excluded: no; defender: real-time protection on; folder excluded: yes (C:\\oun-stalls)' <<< \"\$out\""
# A folder of runs: a second run of run1's case stays a case of its own.
ylog "$y/runs/run2/BinaryRestore-Package-net10-20261231-073229-46232.csv" 9999 100 100 100 100
expect "Y4 stalls.py on a folder of runs: every run's machine and cases, in order, the same case in two runs never merged" 0 "" bash -c "out=\$(python3 -I -B '$stl' '$y/runs') || exit 1; echo \"\$out\"; [ \"\$(grep '^- \*\*' <<< \"\$out\" | cut -d'*' -f3 | tr '\n' ' ')\" = 'run1 run2 two-launches ' ] && [ \"\$(grep -E '^\| (run|two)' <<< \"\$out\" | cut -d'|' -f2 | tr '\n' ',')\" = ' run1 / BinaryRestore-Package-net10 , run2 / BinaryRestore-Package-net10 , two-launches / JsonDecode-KeepFiles-StallDir-net10 ,' ] && grep -qxF '| run1 / BinaryRestore-Package-net10 | 8 | 4 | 110 | 225 | 700 | 79 % |' <<< \"\$out\" && grep -qxF '| run2 / BinaryRestore-Package-net10 | 4 | 0 | 100 | 100 | 100 | 0 % |' <<< \"\$out\""
expect "Y4c stalls.py with several paths out of order: the runs and cases still in order (machine lines, overview, details)" 0 "" bash -c "out=\$(python3 -I -B '$stl' '$y/runs/run2' '$y/runs/run1') || exit 1; echo \"\$out\"; [ \"\$(grep -oE '^- \*\*run[12]|^\| run[12] |^### run[12]' <<< \"\$out\" | tr '\n' ',')\" = '- **run1,- **run2,| run1 ,| run2 ,### run1,### run2,' ]"
# A run folder with a space and Polish letters (the run's name is the folder's).
ylog "$y/unusual/noc łódź 1/JsonDecode-Package-net10-20261231-043250-16728.csv" 9999 100 100 100 400
expect "Y4d stalls.py: a run folder with a space and Polish letters keeps its name in the machine line and the cases" 0 "" bash -c "out=\$(python3 -I -B '$stl' '$y/unusual') || exit 1; echo \"\$out\"; grep -q '^- \*\*noc łódź 1\*\*: volume: ' <<< \"\$out\" && grep -qxF '| noc łódź 1 / JsonDecode-Package-net10 | 4 | 1 | 100 | 100 | 400 | 57 % |' <<< \"\$out\" && grep -qxF '### noc łódź 1 / JsonDecode-Package-net10' <<< \"\$out\""
expect "Y4b stalls.py: a case with no stall: the stalled column is '-'" 0 "" bash -c "out=\$(python3 -I -B '$stl' '$y/runs/run2') || exit 1; echo \"\$out\"; grep -qxF 'Medians over 4 normal and 0 stalled iterations.' <<< \"\$out\" && grep -qxF '| total (ms) | 100 | - |' <<< \"\$out\""
# Logs a launch left when it died: in the idle pause (the header only), after the jitting iteration, before its header (an empty
# file), and in the middle of a row (cut before the total, no line end).
mkdir -p "$y/crashed/crashed"
ylog "$work/y-full.csv"
sed '/^# idle pause/,$d' "$work/y-full.csv" > "$y/crashed/crashed/JsonDecode-Package-net10-20261231-043250-16728.csv"
ylog "$y/crashed/crashed/JsonDecode-Package-net10-20261231-043430-33408.csv" 9999
: > "$y/crashed/crashed/JsonDecode-KeepFiles-net10-20261231-043558-44620.csv"
ylog "$y/cut/cut/BinaryRestore-KeepFiles-net10-20261231-054523-42520.csv" 9999 100 110
printf '4,2026-12-31T06:0' >> "$y/cut/cut/BinaryRestore-KeepFiles-net10-20261231-054523-42520.csv"
expect "Y5 stalls.py on launches that died before a timed row: the run's machine, no case, exit 0" 0 "" bash -c "out=\$(python3 -I -B '$stl' '$y/crashed') || exit 1; echo \"\$out\"; grep -qxF -- '- **crashed**: volume: C:\\ NTFS, 136.2 GB free of 498.8 GB; disk: CT500P3PSSD8, NVMe, 500.1 GB; defender: real-time protection on; folder excluded: no' <<< \"\$out\" && grep -qxF '| Case | Iterations | Stalls | Typical (ms) | Median (ms) | Worst (ms) | Time in stalls |' <<< \"\$out\" && ! grep -qE '^(\| crashed|### )' <<< \"\$out\""
expect "Y5b stalls.py: a row cut before its total is left out (2 iterations)" 0 "^\| cut / BinaryRestore-KeepFiles-net10 \| 2 \| 0 \| 100 \| 105 \| 110 \| 0 % \|$" python3 -I -B "$stl" "$y/cut"
# A value that isn't a number: in the total of the second row (line 11), in a counter the summary reads (disk_queue, line 13),
# and in a column it doesn't read (check_ms).
ysrc="$y/runs/run1/BinaryRestore-Package-net10-20261231-053457-38064.csv"
sed 's/^2,\([^,]*\),600,/2,\1,abc,/' "$ysrc" > "$work/y-total.csv"
sed 's/^\(3\(,[^,]*\)\{7\}\),0.004,/\1,x,/' "$ysrc" > "$work/y-check.csv"
sed 's/^\(4\(,[^,]*\)\{14\}\),0.4,/\1,n\/a,/' "$work/y-check.csv" > "$work/y-queue.csv"
expect "Y5c stalls.py: a total that isn't a number is a data error (exit 2) naming the file, the line and the value" 2 "^error: .*/y-total.csv:11: total_ms is 'abc', not a number$" python3 -I -B "$stl" "$work/y-total.csv"
expect "Y5g stalls.py: ... in any column it reads too (exit 2)" 2 "^error: .*/y-queue.csv:13: disk_queue is 'n/a', not a number$" python3 -I -B "$stl" "$work/y-queue.csv"
expect "Y5h stalls.py: ... but not in a column it doesn't read (check_ms): the summary is unchanged" 0 "/ y-check \| 8 \| 4 \| 110 \| 225 \| 700 \| 79 % \|$" bash -c "grep -q '^3,[^,]*,100,40,40,15.5,0.15,0.01,x,' '$work/y-check.csv' && grep -q '^4,.*,237.9,0.25,n/a,' '$work/y-queue.csv' && grep -q '^2,[^,]*,abc,' '$work/y-total.csv' && python3 -I -B '$stl' '$work/y-check.csv'"
mkdir -p "$y/empty/run"
expect "Y5d stalls.py: a folder without a CSV is a usage error (exit 2)" 2 "^error: no CSV under .*/y/empty$" python3 -I -B "$stl" "$y/empty"
expect "Y5e stalls.py: a path that doesn't exist is a usage error (exit 2)" 2 "^error: .*/y/missing doesn't exist$" python3 -I -B "$stl" "$y/missing"
expect "Y5f stalls.py --factor 1 is a usage error (exit 2): every iteration above the typical one would stall" 2 "--factor is more than 1" python3 -I -B "$stl" "$y/runs" --factor 1
# The committed run of #548: the script's output on it is its summary.md, byte for byte.
yrun="$repo/docs/benchmarks/2026-12-31-write-stalls"
expect "Y6 stalls.py on the committed write-stall run: the output is its summary.md" 0 "" bash -c "python3 -I -B '$stl' '$yrun' > '$work/y-summary.md' && diff '$work/y-summary.md' '$yrun/summary.md'"

# ---------- Z: issue-status.yml (a stub gh answers the read with $STATUS_NOW and the write with $STATUS_SET, or fails for $GH_FAIL_ON) ----------
draft_step="$(step issue-status.yml draft "Make a new Backlog issue a Draft")"
zbin="$work/z-bin"; mkdir -p "$zbin"
cat > "$zbin/gh" <<'STUB'
#!/bin/sh
echo "gh $*" >> "$ZLOG"
case "$*" in
  *"--method PATCH"*) [ "$GH_FAIL_ON" = write ] && { echo "gh: Validation Failed (HTTP 422)" >&2; exit 1; }; printf '%s\n' "$STATUS_SET" ;;
  *) [ "$GH_FAIL_ON" = read ] && { echo '{"message":"Not Found"}'; echo "gh: Not Found (HTTP 404)" >&2; exit 1; }; printf '%s\n' "$STATUS_NOW" ;;
esac
STUB
chmod +x "$zbin/gh"
# zrun <status id in the event> <status id now> <status name the write answers> [<call that fails>]
zrun() { rm -f "$work/z.log"; : > "$work/z.log"; ZLOG="$work/z.log" STATUS_NOW="$2" STATUS_SET="$3" GH_FAIL_ON="${4:-}" PATH="$zbin:$PATH" run-step --event issues --env ISSUE_NUMBER=646 --env OPENED_AS="$1" "$draft_step"; }
# zwrote: the writes the step sent
zwrote() { grep -- '--method PATCH' "$work/z.log"; }
expect "Z1 issue status: a new issue in Backlog becomes a Draft" 0 "^Issue #646 is a Draft\.$" zrun 2 2 Draft
expect "Z1b issue status: ... with one write, of the status alone, on that issue" 0 "^gh api --method PATCH repos/milten89/OpenUrzednik.NET/issues/646 -f status=Draft --jq .status.name$" zwrote
expect "Z2 issue status: an issue opened with another status (Draft has the id 0) keeps it, and nothing is read" 0 "opened with another status than Backlog" zrun 0 2 Draft
expect "Z2b issue status: ... with no call at all" 0 "" bash -c "[ ! -s '$work/z.log' ]"
expect "Z3 issue status: an issue that left Backlog since the event (a linked PR) keeps its status" 0 "isn't in Backlog any more" zrun 2 4 Draft
expect "Z3b issue status: ... with no write" 1 "" zwrote
expect "Z4 issue status: an event without a status (the preview changed) fails, and says so" 1 "::error::The event has no status for issue #646" zrun "" 2 Draft
expect "Z5 issue status: a failed read fails the step" 1 "::error::Could not read the status of issue #646" zrun 2 2 Draft read
expect "Z5b issue status: ... with no write" 1 "" zwrote
expect "Z6 issue status: a failed write fails the step" 1 "::error::Could not set issue #646 to Draft" zrun 2 2 Draft write
expect "Z7 issue status: a write GitHub answers with 200 but ignores fails the step" 1 "::error::Could not set issue #646 to Draft" zrun 2 2 Backlog

printf '%s\n' "${results[@]}"
echo "== $pass passed, $fail failed, $known known failures, $skipped skipped"
[ "$fail" -eq 0 ]
