---
paths:
  - "src/**"
  - "tests/**"
  - "benchmarks/**"
  - "samples/**"
  - "**/*.props"
  - "**/*.targets"
  - "version.json"
  - "global.json"
---

# Target frameworks ([ADR-0005](../../docs/adr/0005-target-frameworks.md))

- Libraries target `netstandard2.0` plus the .NET LTS releases in support, today `netstandard2.0;net10.0` (the .NET targets are in the root `Directory.Build.props`); .NET Framework 4.7.2 or later uses netstandard2.0; tests add `net472`, which runs the netstandard2.0 build on .NET Framework (CI job `test (net472)`; xUnit v3, package version 4, supports nothing older). A .NET target that isn't the lowest one may be removed in a minor version once Microsoft ends its support; the lowest .NET target and netstandard2.0 are removed only in a major.
- `global.json` pins the .NET 10 SDK (10.0.100 or a later 10.0 feature band, never a prerelease), the one CI installs; a new .NET target raises the pin to that target's SDK.
- Every assembly, tests included, is strong-named with `OpenUrzednik.snk` (root `Directory.Build.props`; the key pair is checked in on purpose, Microsoft's guidance for OSS).
  - Never change, replace or remove the key.
  - A new project is signed automatically; a new `InternalsVisibleTo` gets the key from the `PublicKey` property, except a third-party friend such as `DynamicProxyGenAssembly2`, which needs its own `Key`.
  - If test code references a new test dependency directly, that dependency must be strong-named (CS8002); if it isn't, stop and ask.
  - The assembly version changes only with the major (NBGV `assemblyVersion.precision: major`).
- Every build has the same public signatures for what it shares; the .NET builds may add members, never change them. Public dates are `DateTime` on every target (parameters and model properties): a method converts its arguments with `DateOnly.FromDateTime` at the start (time of day and `Kind` ignored), and mappers return `ToPublicDate()` (midnight, `DateTimeKind.Unspecified`). `DateOnly` overloads exist only as .NET-only extension methods (`NbpDateOnlyExtensions`), never as interface members.
- Internally, write `DateOnly`: on netstandard2.0 it is a global alias for `DateTime` (`src/Dates/Dates.props`, `tests/Directory.Build.props`), and `src/Dates/Polyfills/DateOnlyPolyfills.cs` adds the `DateOnly` members the code uses (`FromDateTime`, `DayNumber`). A provider with dates imports `src/Dates/Dates.props`: `ToPublicDate()`, `ToIso8601String()` and `WarsawCalendar.Today` (Polish "today", `TimeProvider`) come with it. Compare dates by `DayNumber`, which ignores a `DateTime`'s time of day.
- Missing BCL members are polyfilled for netstandard2.0 only: compiler, nullable and trimming attributes (`DynamicallyAccessedMembers`), the `ThrowIf*` guards, `Enum.IsDefined<T>`, `string.Create(IFormatProvider, …)` `string.EndsWith(char)` and `Path.Join` (C# 14 extension members) in `src/Polyfills`, linked into every library (`Path.Join` also into TestCommon and the benchmarks for .NET Framework); HTTP reads with a cancellation token and span `string.Concat` in `src/Http/Polyfills`; span `StringBuilder.Append`/`string.Concat` in `Extensions.Logging/Polyfills`.
  - Where a polyfill would clash with a library method of the same signature, a small helper holds the `#if` (`src/Http/Infrastructure/HttpContentJson.cs`).
  - Keep `#if` inside such helpers, not spread through business logic.
  - A polyfill is .NET's own code, ported from dotnet/runtime at a pinned commit (the file keeps the .NET Foundation's MIT header and names the source path and commit; `THIRD-PARTY-NOTICES.md`, packed into every package, carries the license), with .NET's own tests for the member, which run on the old target against the polyfill and on .NET against the BCL (`src/Polyfills/PathPolyfills.cs` and its tests are the example). `PolyfillSourcesTest` in `tests/OpenUrzednik.Architecture.Tests` enforces it for every C# file in a `Polyfills` folder: the two header lines, a line `// Source: dotnet/runtime@<40-hex commit> <path>.cs` per runtime file, a test file `<Class>Test…` for each top-level static class with members, in the test folder its `TestFolders` table maps the `Polyfills` folder to (a folder of a test project that references, directly or through other projects, a project the polyfill is compiled into, which the test checks from the project files), and in that test file the header and `// Source: dotnet/runtime@<commit> <runtime test file>.cs` (a path in a `tests` folder) or `// No dotnet/runtime tests: <reason>`. A `namespace System` or `System.*` declaration outside such a polyfill file (a `Polyfills` folder of a `*.Tests` project doesn't count) fails it too.
- .NET Framework differences seen so far: `HttpResponseMessage.Content` can be `null`; `HttpClient.Timeout` has no inner `TimeoutException`; time zones have Windows ids only (`Central European Standard Time`); `Activity` ids are hierarchical unless the app (or OpenTelemetry) switches to W3C.
