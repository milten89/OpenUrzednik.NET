---
name: release-notes
description: Draft the release notes of an OpenUrzednik.NET release or hotfix as docs/release-notes/vX.Y.Z.md, from GitHub's generated notes grouped by the release labels, with migration notes for breaking changes. Use on a release/X.Y or hotfix/… branch before its PR into main (or into a support branch release/N.x), whenever the user asks for release notes, a changelog or "what's in this release", and whenever a release PR fails the "Check the release notes" step.
argument-hint: "<version, e.g. 1.1.0> [branch or commit on origin, default: the current branch]"
---

# Draft release notes

The notes are the body of the GitHub Release and the page every package's `releaseNotes` links to (`…/releases/tag/v<version>`). `nuget-release.yml` publishes nothing without `docs/release-notes/v<version>.md`, and the `build (net10.0)` job checks the file on every PR into `main` or a support branch `release/N.x` (`docs/RELEASE-PROCESS.md`). Write them for people who use the packages: what changed for them and what they must do.

## 1. Range

- **Version:** the argument, or `version` in the branch's `version.json`. It must be stable (no `-preview`); a release branch has already removed the suffix.
- **Branch:** the argument, or the current branch (`release/X.Y` or `hotfix/…`), pushed to `origin`: the API reads GitHub, not the local checkout. The argument can also be a commit id already on `origin`, such as the `develop` commit a release branch was made from (`/prepare-release` drafts the notes before pushing).
- **Previous release:** the latest `v*` tag that is a release, ignoring `v0.1.0-preview` (from the old version scheme):

  ```bash
  git fetch --tags origin
  git tag -l "v*" --sort=-v:refname | grep -v -- '-' | head -1   # skips prerelease tags, v0.1.0-preview included
  ```

  For a hotfix, it is the tag the branch was made from. For a backport to a support branch `release/N.x` (`docs/RELEASE-PROCESS.md`), it is the latest `vN.*` release tag, not the latest tag overall (that belongs to the newer major): `git tag -l "vN.*" --sort=-v:refname | grep -v -- '-' | head -1`. None before 1.0.0: the notes then cover the whole history.

## 2. Draft from GitHub

```bash
gh api -X POST repos/milten89/OpenUrzednik.NET/releases/generate-notes \
  -f tag_name=v<version> -f target_commitish=<branch> -f previous_tag_name=<previous tag> \
  --jq .body
```

Leave out `previous_tag_name` when there is no previous release. The API lists only merged PRs: a **hotfix**'s fix is still in its own open PR, so add that PR's line by hand under its category (`* <title> by @<author> in <PR url>`, as the generated lines); a release branch contains only merged PRs. The call creates nothing; it uses `.github/release.yml`, so the draft is already grouped by release label (💥 Breaking changes, 🚀 Features, 🐞 Bug fixes, 📚 Documentation, 📦 Dependencies, 🛠️ CI and tooling) and leaves out `skip-changelog` PRs.

## 3. Check the labels

PRs under **Other changes** have no release label. The `release-label` check should have stopped them, so each one is a gap (an old PR, or the check was skipped): list them to the user with a proposed label, and after they agree, add it (`gh pr edit <n> --add-label <label>`) and draft again. Don't file a PR under a category yourself without the label: the next generated notes would disagree with the file.

For 1.0.0 this step doesn't apply: the range is the whole preview history, and its early PRs (#1–#50) predate the release labels. The 1.0.0 notes replace the generated list with a summary (below), so leave those PRs as they are.

## 4. Write `docs/release-notes/v<version>.md`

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
- Mention changes to the dependency minimums and the targets (a dropped .NET target, a raised `Microsoft.Extensions.*` floor) under **Upgrading** too: they decide whether an app can update.
- A new metrics instrument kind (a new `IOpenUrzednik…Measurement` interface, such as a gauge or counter, ADR-0025) goes under **Upgrading**: name the interface and the measurements that use it, and say that a custom `IOpenUrzednikMetrics` sink records nothing of that kind until it supports the interface (`MeterMetrics` does).
- Members marked `[Obsolete]` in this release go under **Upgrading** too, with their replacement and the major that removes them (ADR-0029), so users see the replacement before they upgrade. `PublicAPI.*.txt` doesn't record `[Obsolete]`, so search the source diff (`git diff <previous tag>..HEAD -- 'src/**/*.cs' | grep '^+.*\[Obsolete('`) and the PR bodies.
- No internal detail users can't act on (refactorings, test-only PRs); those PRs carry `skip-changelog` or `ci`.

### 2.0.0 only

Under **Upgrading**, these notes, in substance (the error contract is [ADR-0031](../../../docs/adr/0031-result-pattern-and-error-details-without-the-obsolete-http-members.md)):

- **The seven obsolete `statusCode` constructors are removed** (`BadRequestError`, `NotFoundError`, `UnauthorizedError`, `UnknownError`, `RateLimitExceededError`, `RequestTimeoutError`, `ServiceUnavailableError`; #287): use the constructor without a status, or the transport's `Http…Error` subclass, which carries it.
- **`new RequestTimeoutError(message, exception: e)` no longer compiles:** write `new RequestTimeoutError(message, null, e)` (#287).
- **`HttpErrorMetadata` is removed:** read the status with `GetHttpStatus()` or `TryGetHttpStatus()` from OpenUrzednik.Transport.Http, which return an `HttpStatusCode`; the metadata key is `HttpStatusExtensions.StatusCodeMetadataKey` (#287).
- **Silent change: `GetHttpStatus()` ignores a `"statusCode"` metadata entry.** It reads only `IOpenUrzednikHttpStatusCode`; a custom error that added the status to its metadata implements that interface instead (#287).
- **Silent change: no `retryAfter` `TimeSpan` in the metadata or an exception's `Data`.** Read `RateLimitExceededError.RetryAfterDurationMetadataKey` (an ISO 8601 duration) or the `RetryAfter` property; `RetryAfterMetadataKey` is removed (#287).
- **`new ServiceUnavailableError(message, null)` compiles again** (1.1 rejected it with CS0121), now without a status (#287).
- **The NBP clients have `(HttpClient)` and one constructor with default values** ending in `OpenUrzednikTelemetry? telemetry = null`: source code that called the removed prefix overloads still compiles, but binaries built against 1.x must be rebuilt; the 1.0 constructor with `logger` and `traceSource` is gone (pass them in an `OpenUrzednikTelemetry`; #387).
- **The NBP models moved to the namespace `OpenUrzednik.Nbp`** (`CurrencyRate`, `CurrencyExchangeRates`, `CurrencyBuySellRate`, `BuySellExchangeRates`, `TableRate`, `TableBuySellRate`, `ExchangeRateTable`, `BuySellExchangeRateTable`, `TableType`, `GoldPrice`; [ADR-0026](../../../docs/adr/0026-client-api-with-one-public-namespace-per-provider.md), #351): replace `using OpenUrzednik.Nbp.Currency;`, `.Table;` and `.Gold;` with `using OpenUrzednik.Nbp;`. Full type names change too: check serialized type names, reflection and configuration that name them.
- **`NbpOptions.DefaultApiUrl` is no longer a constant** but a `static readonly` field (#351): code that uses it in an attribute argument, a `switch` label or a default parameter value needs the literal URL. Binaries built against 1.x keep the inlined value until rebuilt.
- **The `net8.0` build is removed** ([ADR-0005](../../../docs/adr/0005-target-frameworks.md), #286): a .NET 8 or .NET 9 app now gets the `netstandard2.0` build, which has no `DateOnly` overloads, records spans and metrics only when they are passed (the DI packages pass them), brings package dependencies of its own (`System.Text.Json`, `Microsoft.Bcl.TimeProvider` and others), has no trimming or Native AOT annotations and takes slower code paths. Recommend .NET 10.
- **New dependency minimums:** `Microsoft.Extensions.Logging.Abstractions` 10.0.0 (OpenUrzednik.Extensions.Logging), and `Microsoft.Extensions.Http` and `Microsoft.Extensions.Options` 10.0.x in the DI packages on every target ([ADR-0024](../../../docs/adr/0024-dependency-policy-with-a-7z-reader.md), #286).
- **The assembly version is 2.0.0.0:** update every OpenUrzednik package together; a .NET Framework app that mixes versions needs binding redirects.
- The System.IO.Hashing raise (#528) needs no note: users don't see it.

### 1.1.0 only

Under **Upgrading**, these notes, in substance:

- **The NBP clients take their telemetry as one `OpenUrzednikTelemetry`** ([ADR-0025](../../../docs/adr/0025-telemetry-abstractions-with-metrics.md), #329). The constructor with `logger` and `traceSource` parameters is obsolete and is removed in 2.0; code using it still compiles, with a warning, except a literal `null` as the fourth argument (`new NbpGoldPriceClient(http, options, timeProvider, null)` is ambiguous: drop the `null` or write `telemetry: null`). Pass the logger, trace source and the new metrics in an `OpenUrzednikTelemetry`, as the last argument after `options` and `timeProvider` (either may be `null`): `new NbpGoldPriceClient(httpClient, options: null, timeProvider: null, telemetry: new OpenUrzednikTelemetry { Logger = logger, TraceSource = traceSource })`. `AddOpenUrzednikNbp()` needs no change. 2.0 removes the obsolete constructor, leaving `(HttpClient)` and one whose other parameters are all optional ([ADR-0026](../../../docs/adr/0026-client-api-with-one-public-namespace-per-provider.md)).
- **`new ServiceUnavailableError(message, null)` no longer compiles** (CS0121; binaries keep working): write `new ServiceUnavailableError(message)`, or `new ServiceUnavailableError(message, exception: null)` ([ADR-0021](../../../docs/adr/0021-transport-subclasses-of-condition-errors.md), #366).
- **`RateLimitExceededError.RetryAfterMetadataKey` is obsolete** and is removed in 2.0 with the `retryAfter` key and its `TimeSpan`: read `RetryAfterDurationMetadataKey` (an ISO 8601 duration) or the `RetryAfter` property (#366).
- **Spans of a failed call:** a client method that threw or was cancelled now marks its span and its `<provider>.http.get` span with `error.type` `_OTHER` and the `Error` status (1.0 left them unset), as its metric does (#364).
- **NBP error messages** show the configured address, never a `DelegatingHandler`'s rewritten URI or query (#364).
- The behaviour changes in ADR-0021's Consequences: exact-type checks no longer match (`GetType() == typeof(NotFoundError)` fails for NBP's `HttpNotFoundError`, `is NotFoundError` holds); NBP's validation metadata changes form (a date `value` is an ISO string, a range error has `startName`/`start`/`endName`/`end` instead of `name`/`value`); `ValidationError`'s `object` constructor converts an app's value (a `DateTime` becomes a string).

### 1.0.0 only

The first stable release follows a long preview period: the generated list has about a hundred PRs of preview churn, many without a label. Its notes therefore have, instead of that list:

- **Changes since the previews:** the user-visible changes of the preview period, grouped like the categories above (breaking changes first), one line each with the PR links. Build it from the merged PRs (`gh pr list --state merged --base develop --limit 300 --json number,title,labels`), not from commits. Point to the package READMEs instead of repeating them.
- **Full changelog:** `https://github.com/milten89/OpenUrzednik.NET/commits/v1.0.0` (there is no previous tag to compare with).
- Under **Upgrading**, these two notes, in substance:
  - **Update all OpenUrzednik packages together, with an explicit version.** The earlier previews were numbered `1.0.N-preview`, and NuGet sorts `1.0.0` below `1.0.36-preview`, so it won't offer 1.0.0 as an update. Mixing 1.0.0 with a preview can cause NU1605 (package downgrade) errors, or silently keep a preview. Those previews are unlisted on nuget.org.
  - **Dates are `DateTime` on every target** ([ADR-0005](../../../docs/adr/0005-target-frameworks.md)). Calls with a `DateOnly` still compile on .NET 8 and later, through extension methods, but two things break: a mock setup like `client.GetAsync(Arg.Any<DateOnly>())` compiles against the extension method and no longer matches the interface method (set up `Arg.Any<DateTime>()`), and positional deconstruction of a model into `DateOnly` variables no longer compiles.

## 5. Finish

- Show the user the file. Run `/stop-slop` on it (keep PR titles, links and version numbers as they are), then commit it to the release branch with an explicit path: `git add docs/release-notes/v<version>.md`.
- Don't create the tag or the GitHub Release: `nuget-release.yml` does both after the merge, with this file as the body (`--notes-file`).
