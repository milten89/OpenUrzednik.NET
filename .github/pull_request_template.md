Closes #<issue>
<!-- A small fix without an issue (a few lines, no public API change): delete the line above and describe the problem below. -->

## What and why

<!-- What does this PR change, and why? -->

## Outside the issue

<!-- Small fixes found on the way that aren't part of the issue, or delete this section. Not in hotfix and backport PRs. -->

## Checklist

- [ ] Targets `develop` (or is a `release/X.Y` → `main` release PR, a `hotfix/*` → `main` PR, a `hotfix/N.x-*` → `release/N.x` security backport, or a `merge/vX.Y.Z` → `develop` back-merge)
- [ ] `uv run .github/scripts/check.py` passes locally (`--full` for targets, packaging, scripts or workflows); skipped steps are named below
- [ ] Tests cover new or changed behaviour, including error paths (unit + WireMock with real API payloads)
- [ ] A bug fix adds a test or check that prevents the whole bug class, or says why not in a line `No regression test: <why>` (the `release-label` check looks for it)
- [ ] Public API has XML docs; breaking changes are called out below
- [ ] Complies with the [ADRs](../docs/adr/README.md), or adds or corrects an ADR for a new or changed decision (only unreleased `accepted` ADRs are corrected in place, with a dated line; released ones are superseded)
- [ ] If an informational part of a README changed (description, installation, quick start, package table, section names), `README.pl.md` too (ADR-0009)
- [ ] At least one release label set (`.github/release.yml`; the `release-label` check requires it, and the maintainer sets it if you can't)
- [ ] A release or hotfix PR into `main`, or a backport into `release/N.x`, adds `docs/release-notes/v<version>.md`, or completes its draft (`/release-notes`)
- [ ] CI job names unchanged, or the ruleset update is described below

## Breaking changes / notes for reviewers

<!-- None, or describe. -->
