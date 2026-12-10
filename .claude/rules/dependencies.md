---
paths:
  - "**/*.csproj"
  - "**/*.props"
  - "**/*.targets"
  - ".github/dependabot.yml"
  - "nuget.config"
  - "src/*.DependencyInjection/**"
---

# Dependencies ([ADR-0024](../../docs/adr/0024-dependency-policy-with-a-7z-reader.md))

- Core and provider packages take no package dependencies on .NET targets. The one exception is SharpCompress, the 7z reader of the planned White List flat-file package (`OpenUrzednik.MF.WhiteList.FlatFile`), and only there.
- If a change raises an abstraction above its minimum, or raises SharpCompress so that its netstandard2.0 dependencies rise above 8.0.0 (typically a Dependabot PR), stop and ask the maintainer explicitly what to do, naming the package, both versions and the rule. Don't merge, approve, rebase onto or build on that change until they answer explicitly.
- Do not add a `PackageReference` to a `src/` project without an ADR or explicit approval. The build fails on a package the project's list doesn't name (`CheckPackageReferenceAllowList` in `src/Directory.Build.targets`; the integration packages and Diagnostics set `OpenUrzednikAllowedPackageReferences` in their csproj). A build-only reference (`PrivateAssets="all"`) passes only when `OpenUrzednikBuildOnlyPackageReferences` names it (build tools and analyzers), and a `FrameworkReference` fails the build. Never extend a list to make a build pass (Claude Code asks before it edits `src/Directory.Build.targets`).
- On netstandard2.0, only official Microsoft BCL packages are allowed (`System.Text.Json`, `System.Net.Http.Json`, `Microsoft.Bcl.TimeProvider`, `Microsoft.Bcl.HashCode`), referenced in a `Condition="'$(TargetFramework)' == 'netstandard2.0'"` item group.
- SharpCompress is allowed only in `OpenUrzednik.MF.WhiteList.FlatFile`, the White List flat file's 7z reader. It is an implementation pinned to a minor (today 0.50.x): it is still 0.x and its minors break its API, so a minor raise is a deliberate change checked against its release notes, and a raise that lifts its netstandard2.0 dependencies above 8.0.0 waits for the maintainer like an abstraction. The package uses only its archive read API (open, entries, `OpenEntryStream()`), never its writers or `WriteToDirectory`, on a seekable temporary file.
- `Microsoft.Extensions.*` is allowed only in integration packages (`*.DependencyInjection`, `OpenUrzednik.Extensions.Logging`). The tracing adapter `OpenUrzednik.Diagnostics` may depend only on `System.Diagnostics.DiagnosticSource`, and only on netstandard2.0.
- DI packages don't add a resilience handler: they return the `IHttpClientBuilder`, the app chains `AddStandardResilienceHandler()`, and the DI package turns the handler's rejections into errors. A client the app registers itself gets the same translation from the public `AddOpenUrzednik<Provider>RejectionHandler()` (named after the provider, so two DI packages don't clash).
- Versions live in `Directory.Packages.props` (central package management). Never put `Version=` on a `PackageReference`.
- Every package comes from nuget.org: the root `nuget.config` clears other sources and maps `*` to nuget.org (#292). Another source needs the maintainer's approval and a `packageSource` mapping of its own, and anyone who restored from it must clear their global packages folder before building here, because the mapping skips packages already there.
- The dependency policy and the `CheckPackageReferenceAllowList` check cover `src/` projects only: test projects may take packages (ADR-0024's table allows anything appropriate in `tests/*`). Put a test helper that several test projects need in `tests/OpenUrzednik.TestCommon`, also when that needs a package there, instead of copying it; condition the reference per target when only one target needs it (#333).
- Version choice applies to the **dependencies of the published libraries** only; tests, build tooling and anything used only inside the repository take the latest version.
  - For those dependencies: **abstractions** (API contracts under semantic versioning, e.g. `Microsoft.Extensions.Logging.Abstractions`) use the **lowest** version: the first release (`x.0.0`) of the major that matches our oldest .NET target (currently 8.0.0), because it is a minimum for every app.
  - Move to a later patch only if that version has a known vulnerability; the minimum rises when the oldest .NET target is removed (ADR-0005).
  - **Implementations** (code that runs, e.g. `System.Text.Json`, `Microsoft.Extensions.Http`) use the **latest patch** of their chosen minor, to get bug and security fixes; a minor or major raise is a deliberate change.
  - `Directory.Packages.props` follows the split, and Dependabot ignores version updates of `*.Abstractions`, so watch Dependabot alerts for them.
  - The DI package's `Microsoft.Extensions.Http` and `Microsoft.Extensions.Options` take the latest patch of the major matching the target: a normal row with 10.0.x (`net10.0`, `netstandard2.0`) and a `net8.0`-only `PackageVersion Update` override with 8.0.x, so a .NET 8 app stays on `Microsoft.Extensions.*` 8.x.
  - Don't put two conditional `Include` rows for one package: Dependabot skips such packages.
  - Dependabot proposes only patch updates for the published libraries' dependencies, in one group (listed in `.github/dependabot.yml`); the `net8.0` overrides are patched by hand.
