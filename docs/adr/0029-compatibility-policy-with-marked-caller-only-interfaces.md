---
status: accepted
date: 2026-12-23
confidence: high
decision-makers: milten89
---

# 0029. Compatibility policy, with caller-only interfaces marked in code

## Context and Problem Statement

This record supersedes [ADR-0011](0011-compatibility-policy.md). It keeps its policy (what a minor version may add, what only a major may change, client interfaces that may grow, sealed classes) and changes one rule: an interface that may gain members in a minor version is no longer recognised by its name (`I…Client`) but by an attribute on it, `[CallerOnlyInterface]`. It also states two things ADR-0011 left narrower than practice: a caller-only interface may gain any member (a method, property or event; package validation reports each as CP0006, and the guard has accepted all three), not only methods; and any options class may gain optional options, not only `NbpOptions` (`WhiteListOptions` and the flat file's options say so in their docs).

`package_guard.py` let a CP0006 suppression through only for a member of an `I…Client` interface, and [ADR-0027](0027-white-list-flat-file-storage-and-lookup.md)'s `IWhiteListFlatFileVerifier`, which isn't named like a client, had to be hard-coded in the script ([#492](https://github.com/milten89/OpenUrzednik.NET/issues/492)). How does the guard tell an interface that may grow from one that is frozen, without a script change for each new interface?

## Decision Drivers

* Users can upgrade within a major version without code changes, except where a rule below says so.
* The library can still add features in minor versions: client methods, model properties, options.
* The rules are checkable in review and, where possible, by tooling (package validation, `package_guard.py`, the architecture tests).
* Adding an interface that may grow changes nothing but that interface: no script, no list.
* The common .NET conventions (Framework Design Guidelines, the .NET breaking-change rules) apply where they fit.

## Considered Options

* An explicit scope, with caller-only interfaces marked by an internal attribute (shared source) and sealed classes
* The same scope, with caller-only interfaces listed in a data file the guard reads
* The same scope, with caller-only interfaces recognised by name (ADR-0011's rule)
* Frozen interfaces, with new methods as default interface members or as new interfaces
* No written policy: SemVer as commonly understood

## Decision Outcome

Chosen option: "An explicit scope, with caller-only interfaces marked by an internal attribute (shared source) and sealed classes". The rules apply from the first stable release; previews may break anything.

**SemVer scope.**

* Covered within a major version: the public API on every target ([ADR-0005](0005-target-frameworks.md)), documented behaviour, the error contract (error types, codes and documented metadata keys, [ADR-0031](0031-result-pattern-and-error-details-without-the-obsolete-http-members.md)), and the telemetry contract (source and span names, documented tags, `error.type` values, logger categories and event ids, [ADR-0025](0025-telemetry-abstractions-with-metrics.md)). Those ADRs hold the full lists.
* Not covered: log and exception message text, log properties, the `error` and `exception` span events and span status descriptions ([ADR-0025](0025-telemetry-abstractions-with-metrics.md)), undocumented behaviour, internal types (including the shared source, [ADR-0019](0019-shared-http-layer-tested-through-test-host.md), [ADR-0031](0031-result-pattern-and-error-details-without-the-obsolete-http-members.md)), and previews. One exception: Core's internal members that other packages call through `InternalsVisibleTo` are only added to within a major, because an app may pair a newer Core with older packages ([ADR-0025](0025-telemetry-abstractions-with-metrics.md)).
* A minor version may: add public types and non-abstract members (never an abstract member on an extension point below, never a member on an interface that isn't caller-only); add members to caller-only interfaces; add non-`required` `init` properties to models, and options to an options class that are optional and keep the existing behaviour when unset; raise dependency minimums ([ADR-0024](0024-dependency-policy-with-a-7z-reader.md)); drop a .NET target that isn't the lowest one, once Microsoft has ended its support ([ADR-0005](0005-target-frameworks.md)); turn an `UnknownError` case into a more specific error ([ADR-0031](0031-result-pattern-and-error-details-without-the-obsolete-http-members.md)); remove `sealed`.
* Only a major version may: remove or change a public member; change documented behaviour, an error type or code, or a telemetry name; drop the lowest .NET target or netstandard2.0; seal a class; change the assembly version, which follows the major version ([ADR-0005](0005-target-frameworks.md)). The strong-name key never changes.
* A patch version adds no public API: it fixes bugs and security issues, and may raise a dependency to a patch version that fixes a vulnerability.

**Interfaces.**

* A caller-only interface is one that apps call or mock but are not meant to implement: every client interface (`INbpGoldPriceClient`, `IWhiteListClient`, and those of future providers) and the flat file's `IWhiteListFlatFileVerifier` and `IWhiteListFlatFileRefresher` ([ADR-0027](0027-white-list-flat-file-storage-and-lookup.md)). It carries `[CallerOnlyInterface]` and may gain members in minor versions; its XML docs say so. Only the user calls these members, so a user's own implementation stays correct with a `throw new NotImplementedException();` stub for a member it doesn't use. It has to be rebuilt against the new version, though:

  | The user's code | After a minor version adds a member |
  |---|---|
  | calls the interface | nothing changes; the new member is available |
  | mocks it (`Substitute.For<INbpGoldPriceClient>()`) | nothing changes |
  | implements it (`class MyGoldClient : INbpGoldPriceClient`) | build error CS0535 until the member is added (a stub is enough) |
  | uses an implementation compiled against the old version (e.g. a decorator from another package) | `TypeLoadException` when that type loads, until it is rebuilt with the member |

* Every other public interface is frozen: one the library calls and apps implement, such as the telemetry interfaces ([ADR-0025](0025-telemetry-abstractions-with-metrics.md)) and the flat-file store `IWhiteListFlatFileStore` ([ADR-0027](0027-white-list-flat-file-storage-and-lookup.md)), and one the library's own types implement for apps to test with `is`, such as the error-code interfaces. A new capability comes as a separate interface checked with `is`.
* `CallerOnlyInterfaceAttribute` is internal and shared source (`src/Compatibility`, imported through `Compatibility.props` by each package that has a caller-only interface, [ADR-0031](0031-result-pattern-and-error-details-without-the-obsolete-http-members.md)), so it is public API of no package. Each package compiles its own copy; as with the other shared source, a project that sees a package's internals doesn't import the file too (CS0436). It holds no logic, so no test host compiles it and no shard mutates it.

**Classes and models.**

* Public classes not designed for inheritance are `sealed`: the clients, the options classes, the adapters, the concrete errors and exceptions. The abstract bases (`OpenUrzednikError`, `OpenUrzednikException`, `ValueValidator<T>`) and the condition types listed in [ADR-0031](0031-result-pattern-and-error-details-without-the-obsolete-http-members.md) are the extension points. Removing `sealed` later is allowed in a minor version; adding it is breaking.
* Public models are `sealed record`s. New data comes as non-`required` `init` properties, never as a new positional parameter, which would change the constructor and `Deconstruct`; a `required` property would break every caller that creates the model (CS9035). A record that overrides `Equals`/`GetHashCode` (because it holds a list) includes the new property in both.

**Changing and removing API.**

* A member is marked `[Obsolete]` with the replacement in its message for at least one minor version before a major version removes it.
* The PR that makes a breaking change also raises `version.json` on `develop` to the next major ([ADR-0008](0008-branching-versioning-and-release.md)), and carries the `breaking-change` label.

### Consequences

* Good, because users know what a minor upgrade can change, including the parts SemVer leaves open (behaviour, errors, telemetry, targets).
* Good, because caller-only interfaces can grow without a major version, and mocks keep working.
* Good, because a new caller-only interface needs only the attribute: the guard reads the mark from the source, and the name of the interface no longer matters.
* Good, because sealed classes leave room to add members and change internals without breaking derived classes.
* Bad, because a user's own implementation of a caller-only interface may need a stub after a minor upgrade, and one compiled against the old version (e.g. in another package) fails to load until it is rebuilt.
* Bad, because each package with a caller-only interface carries its own copy of the attribute, and a project that sees two packages' internals would have to leave one copy out (CS0436).
* Bad, because users can't derive from the clients; they decorate or mock the interfaces instead.
* Bad, because positional model constructors stay frozen, so newer properties are set differently from older ones.

### Confirmation

* Package validation runs on every pack. From the first stable release on, it also compares the public API with a baseline, the latest release, and fails on breaking changes. Against that baseline it also reports a member added to an interface (CP0006); a minor version that adds one to a caller-only interface suppresses exactly that diagnostic, naming this ADR in the PR. `package_guard.py` accepts a CP0006 baseline suppression only when the member's interface carries `[CallerOnlyInterface]` in its source under `src/`, and none in a patch version that its release tag doesn't have. Any other suppression outside a major version is a policy violation.
* `CallerOnlyInterfaceTest` in `tests/OpenUrzednik.Architecture.Tests` fails when a public `I…Client` interface lacks the mark, and when an interface apps are meant to implement (its list names them, e.g. `IWhiteListFlatFileStore` and the telemetry interfaces) carries it.
* The `reviewer` agent flags: an in-scope break in a PR that isn't for a major version; `[CallerOnlyInterface]` on an interface apps implement; a new public class that isn't `sealed` and isn't designed for inheritance; new public API in a `hotfix/*` PR; a positional or `required` property added to a model; an abstract member added to an extension point; a removal without a prior `[Obsolete]`.

## Pros and Cons of the Options

### An explicit scope, with caller-only interfaces marked by an internal attribute (shared source) and sealed classes

* Good, because the mark sits on the interface it describes, and a new caller-only interface changes nothing else.
* Good, because the architecture test sees the mark by reflection and the guard sees it in the source.
* Bad, because each package compiles its own copy of the attribute, with the CS0436 rule of the other shared source.

### The same scope, with caller-only interfaces listed in a data file the guard reads

* Good, because no type is compiled into the packages, so there is no CS0436 risk at all.
* Bad, because each new interface adds a line to a file far from the code, which an architecture test then has to keep in step.

### The same scope, with caller-only interfaces recognised by name (ADR-0011's rule)

* Good, because nothing has to be marked.
* Bad, because a caller-only interface not named `I…Client` (the flat file's verifier) needs a change to the script, and a frozen interface named like a client would be let through.

### Frozen interfaces, with new methods as default interface members or as new interfaces

* Good, because a user's implementation never breaks.
* Bad, because default interface members don't exist on netstandard2.0 and .NET Framework ([ADR-0005](0005-target-frameworks.md)).
* Bad, because a new interface per addition (`INbpGoldPriceClient2`) fragments the API that most users only call or mock.

### No written policy: SemVer as commonly understood

* Good, because there is nothing to maintain.
* Bad, because behaviour, error codes, telemetry names and targets would be judged case by case, and users couldn't rely on them.

## More Information

* Supersedes [ADR-0011](0011-compatibility-policy.md); the mechanism was settled in [#492](https://github.com/milten89/OpenUrzednik.NET/issues/492).
* An internal attribute in Core was ruled out: Core shares its internals with the providers on the .NET targets only, so the netstandard2.0 builds couldn't use it.
* The support policy (which versions get fixes) is [ADR-0013](0013-version-support-policy.md); SECURITY.md and the README's "Versioning and support" section publish it.
* The .NET breaking-change rules: [Breaking changes in .NET libraries](https://learn.microsoft.com/dotnet/standard/library-guidance/breaking-changes).

### Corrections before release

* 2026-12-26 · #285 · Citations of ADR-0002 and ADR-0021 point to [ADR-0031](0031-result-pattern-and-error-details-without-the-obsolete-http-members.md), which supersedes both and restates their rules; no rule changes.
* 2026-12-27 · #556 · The flat file's `IWhiteListFlatFileRefresher` joins the list of caller-only interfaces (ADR-0027).
