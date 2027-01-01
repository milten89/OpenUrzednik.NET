---
name: release-notes
description: Draft the release notes of an OpenUrzednik.NET release or hotfix as docs/release-notes/vX.Y.Z.md, from GitHub's generated notes grouped by the release labels, with migration notes for breaking changes. Use on a release/X.Y or hotfix/… branch before its PR into main (or into a support branch release/N.x), whenever the user asks for release notes, a changelog or "what's in this release", and whenever a release PR fails the "Check the release notes" step.
argument-hint: "<version, e.g. 1.1.0> [branch or commit on origin, default: the current branch]"
---

# Draft release notes

The notes are the body of the GitHub Release and the page every package's `releaseNotes` links to (`…/releases/tag/v<version>`). `nuget-release.yml` publishes nothing without `docs/release-notes/v<version>.md` or while it is a draft (section 4), and the `build (net10.0)` job checks the same on every PR into `main` or a support branch `release/N.x` (`docs/RELEASE-PROCESS.md`). Write them for people who use the packages: what changed for them and what they must do.

## 1. Range

- **Version:** the argument, or `version` in the branch's `version.json`. It must be stable (no `-preview`); a release branch has already removed the suffix.
- **Branch:** the argument, or the current branch (`release/X.Y` or `hotfix/…`), pushed to `origin`: the API reads GitHub, not the local checkout. The argument can also be a commit id already on `origin`, such as the `develop` commit a release branch was made from (`/prepare-release` drafts the notes before pushing).
- **Previous release:** the latest `v*` tag that is a release, ignoring `v0.1.0-preview` (from the old version scheme):

  ```bash
  git fetch --tags origin
  git tag -l "v*" --sort=-v:refname | grep -v -- '-' | head -1   # skips prerelease tags, v0.1.0-preview included
  ```

  For a hotfix, it is the tag the branch was made from. For a backport to a support branch `release/N.x` (`docs/RELEASE-PROCESS.md`), it is the latest `vN.*` release tag, not the latest tag overall (that belongs to the newer major): `git tag -l "vN.*" --sort=-v:refname | grep -v -- '-' | head -1`.

## 2. Draft from GitHub

```bash
gh api -X POST repos/milten89/OpenUrzednik.NET/releases/generate-notes \
  -f tag_name=v<version> -f target_commitish=<branch> -f previous_tag_name=<previous tag> \
  --jq .body
```

Leave out `previous_tag_name` when there is no previous release. The API lists only merged PRs: a **hotfix**'s fix is still in its own open PR, so add that PR's line by hand under its category (`* <title> by @<author> in <PR url>`, as the generated lines); a release branch contains only merged PRs. The call creates nothing; it uses `.github/release.yml`, so the draft is already grouped by release label (💥 Breaking changes, 🚀 Features, 🐞 Bug fixes, 📚 Documentation, 📦 Dependencies, 🛠️ CI and tooling) and leaves out `skip-changelog` PRs.

## 3. Check the labels

PRs under **Other changes** have no release label. The `release-label` check should have stopped them, so each one is a gap (an old PR, or the check was skipped): list them to the user with a proposed label, and after they agree, add it (`gh pr edit <n> --add-label <label>`) and draft again. Don't file a PR under a category yourself without the label: the next generated notes would disagree with the file.

## 4. Write `docs/release-notes/v<version>.md`

If the file already exists as a draft (the line starting with `> **Draft:**` under its heading), continue it: keep its **Upgrading** notes, check each against the code, add what the template below still needs, and remove the draft line.

```markdown
# OpenUrzednik.NET <version>

<one or two sentences: what this release is about>

## Upgrading

<only if needed: steps a user must take, most important first>

<the generated categories, edited>

**Full changelog:** https://github.com/milten89/OpenUrzednik.NET/compare/<previous tag>...v<version>
```

- Keep the generated lines (`* <title> by @<author> in <PR url>`); shorten or clarify a title only when it says nothing to a user. Keep the "New Contributors" section, but remove bots (`dependabot[bot]`) from it, and the whole section if nobody else is left.
- **Breaking changes:** for each PR in that category, read its body (`gh pr view <n> --json body`), especially "Breaking changes / notes for reviewers", and add what the user has to change under **Upgrading**: the old and new API, the new error code, the renamed tag. A breaking change outside a major version is a policy violation ([ADR-0029](../../../docs/adr/0029-compatibility-policy-with-marked-caller-only-interfaces.md)): stop and tell the user.
- **The next major's draft:** a PR with a breaking change adds its note under **Upgrading** in `docs/release-notes/v<next major>.0.0.md`. If the file doesn't exist, the PR creates it with the heading, the draft line (word for word: the release checks look for it) and the **Upgrading** section:

  ```markdown
  > **Draft:** the release PR completes these notes and removes this line.
  ```
- Mention changes to the dependency minimums and the targets (a dropped .NET target, a raised `Microsoft.Extensions.*` floor) under **Upgrading** too: they decide whether an app can update.
- A new metrics instrument kind (a new `IOpenUrzednik…Measurement` interface, such as a gauge or counter, ADR-0025) goes under **Upgrading**: name the interface and the measurements that use it, and say that a custom `IOpenUrzednikMetrics` sink records nothing of that kind until it supports the interface (`MeterMetrics` does).
- Members marked `[Obsolete]` in this release go under **Upgrading** too, with their replacement and the major that removes them (ADR-0029), so users see the replacement before they upgrade. `PublicAPI.*.txt` doesn't record `[Obsolete]`, so search the source diff (`git diff <previous tag>..HEAD -- 'src/**/*.cs' | grep '^+.*\[Obsolete('`) and the PR bodies.
- No internal detail users can't act on (refactorings, test-only PRs); those PRs carry `skip-changelog` or `ci`.

## 5. Finish

- Show the user the file. Run `/stop-slop` on it (keep PR titles, links and version numbers as they are), then commit it to the release branch with an explicit path: `git add docs/release-notes/v<version>.md`.
- Don't create the tag or the GitHub Release: `nuget-release.yml` does both after the merge, with this file as the body (`--notes-file`).
