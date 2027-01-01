---
paths:
  - "src/**"
  - "version.json"
  - "**/CompatibilitySuppressions.xml"
---

# Compatibility ([ADR-0029](../../docs/adr/0029-compatibility-policy-with-marked-caller-only-interfaces.md))

- Public classes not designed for inheritance are `sealed` (unsealing is a minor change, sealing a major one). The abstract extension points (`OpenUrzednikError`, `OpenUrzednikException`, `ValueValidator<T>`) never get a new abstract member, and no interface except a caller-only one gets a new member (telemetry interfaces, the flat-file store and the error-code interfaces are frozen).
- Since 1.0.0:
  - Covered within a major: the public API on every target, documented behaviour, the error contract (ADR-0031) and the telemetry contract (ADR-0025). Not covered: log and exception message text, log properties, undocumented behaviour, internal types (except Core internals called through `InternalsVisibleTo`, which are only added to), previews.
  - A caller-only interface (apps call or mock it, never implement it: every client interface and the flat file's `IWhiteListFlatFileVerifier`) carries `[CallerOnlyInterface]` (internal, shared source `src/Compatibility`; a package with such an interface imports `Compatibility.props`) and may gain a member in a minor version; package validation reports it (CP0006) once the package has been released, and the PR suppresses exactly that diagnostic, citing ADR-0029. A new client interface gets the mark (`CallerOnlyInterfaceTest` fails without it); an interface apps implement never does.
  - Before a major removes a member, mark it `[Obsolete]` (with the replacement) for at least one minor. A patch (`hotfix/*`) adds no public API.
  - A PR with a breaking change carries `breaking-change` and raises `version.json` on `develop` to the next major ([ADR-0008](../../docs/adr/0008-branching-versioning-and-release.md)), and adds its "Upgrading" note to that major's draft in `docs/release-notes/` (`/release-notes`).
- Support ([ADR-0013](../../docs/adr/0013-version-support-policy.md)): fixes go to the latest minor of the latest major; after a new major, the previous one gets security fixes for 6 months from `release/N.x` (ADR-0008).
- Package validation also compares each package with the latest release (`PackageValidationBaselineVersion` in `src/Directory.Build.props`, raised by the back-merge after each release).
- Never add a suppression (`CompatibilitySuppressions.xml`, `NoWarn` of a `CPxxxx`); ADR-0029 allows only CP0006 for a new method of an interface marked `[CallerOnlyInterface]` in its source, and baseline suppressions (`IsBaselineSuppression`) for breaking changes while `version.json` carries a new major not released yet. `.github/scripts/package_guard.py` checks these rules in CI (`build (net10.0)`).
- Every package lists its public API in `PublicAPI.Shipped.txt` (what releases shipped) and `PublicAPI.Unshipped.txt` (added since), next to its project; members only the .NET builds have go in `PublicAPI/net/`. The build fails on a public member the files don't list, or a listed one that's gone (`Microsoft.CodeAnalysis.PublicApiAnalyzers`, RS0016/RS0017): a public API change adds its lines to `PublicAPI.Unshipped.txt`, and `/prepare-release` moves them to Shipped.
