# /// script
# requires-python = ">=3.12"
# ///
"""Install (or remove) an opt-in git pre-push hook that runs `check.py --fast --skip-if-passed` before every push.

Usage (from anywhere in the repository):
    uv run .github/scripts/install-hooks.py              # write .git/hooks/pre-push (the common hooks folder in a worktree)
    uv run .github/scripts/install-hooks.py --uninstall  # remove it again
    uv run .github/scripts/install-hooks.py --force      # replace a pre-push hook that this script didn't write

The hook catches what CI would fail on before the push, for a person or any agent, and costs nothing when the same working
tree already passed (check.py records each pass). A hooks manager that sets core.hooksPath bypasses .git/hooks: chain the
hook from there. Skip it once with `git push --no-verify`. Exit codes: 0 done, 1 a foreign hook is in the way, 2 not a git
repository.
"""

from __future__ import annotations

import argparse
import stat
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
MARKER = "# OpenUrzednik.NET pre-push hook (written by .github/scripts/install-hooks.py)"
HOOK = f"""#!/bin/sh
{MARKER}
# Runs the fast tier of the local checks before a push; skipped when this working tree already passed.
root="$(git rev-parse --show-toplevel)" || exit 1
if command -v uv >/dev/null 2>&1; then
  exec uv run --quiet "$root/.github/scripts/check.py" --fast --skip-if-passed
fi
exec python3 -I "$root/.github/scripts/check.py" --fast --skip-if-passed
"""


def main(argv: list[str]) -> int:
    parser = argparse.ArgumentParser(description="Install the opt-in pre-push hook of OpenUrzednik.NET.")
    action = parser.add_mutually_exclusive_group()
    action.add_argument("--uninstall", action="store_true", help="remove the hook this script wrote")
    action.add_argument("--force", action="store_true", help="replace a pre-push hook this script didn't write")
    args = parser.parse_args(argv)

    # The repository's own hooks folder (shared by its worktrees). Never `--git-path hooks/…`: that follows core.hooksPath,
    # which can point at a hooks manager's folder used by every repository.
    result = subprocess.run(["git", "rev-parse", "--git-common-dir"], capture_output=True, text=True, cwd=ROOT)
    if result.returncode != 0:
        print("install-hooks: not a git repository", file=sys.stderr)
        return 2
    hook = (ROOT / result.stdout.strip() / "hooks" / "pre-push").resolve()
    hooks_path = subprocess.run(["git", "config", "core.hooksPath"], capture_output=True, text=True, cwd=ROOT).stdout.strip()
    ours = hook.is_file() and MARKER in hook.read_text(encoding="utf-8", errors="replace")

    if args.uninstall:
        if ours:
            hook.unlink()
            print(f"removed {hook}")
        else:
            print(f"nothing to remove: {hook} {'is not ours' if hook.exists() else 'does not exist'}")
        return 0
    if hook.exists() and not ours and not args.force:
        print(f"install-hooks: {hook} exists and wasn't written by this script; rerun with --force to replace it", file=sys.stderr)
        return 1
    hook.parent.mkdir(parents=True, exist_ok=True)
    hook.write_bytes(HOOK.encode("utf-8"))
    hook.chmod(hook.stat().st_mode | stat.S_IXUSR | stat.S_IXGRP | stat.S_IXOTH)
    print(f"{'updated' if ours else 'installed'} {hook}")
    if hooks_path:
        print(f"note: core.hooksPath is {hooks_path}, so git doesn't run {hook} by itself: chain it from that folder's pre-push")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
