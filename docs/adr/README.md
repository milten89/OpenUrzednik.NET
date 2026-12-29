# Architecture Decision Records

Decisions are recorded in [MADR](https://adr.github.io/madr/) format, see [ADR-0022](0022-record-architecture-decisions-frozen-at-release.md). An accepted record is binding and is corrected in place, with a dated line, until a release ships it; then it is `released` and frozen, and a changed decision gets a new record that supersedes the old one. Start new records from [`template.md`](template.md) (or run the `/adr` skill in Claude Code).

| # | Title | Status |
|---|---|---|
| [0001](0001-record-architecture-decisions.md) | Record architecture decisions | superseded by [ADR-0022](0022-record-architecture-decisions-frozen-at-release.md) |
| [0002](0002-result-pattern-and-error-handling.md) | Result pattern and error handling | superseded by [ADR-0031](0031-result-pattern-and-error-details-without-the-obsolete-http-members.md) |
| [0003](0003-telemetry-abstractions.md) | Telemetry abstractions and adapter packages | superseded by [ADR-0025](0025-telemetry-abstractions-with-metrics.md) |
| [0004](0004-dependency-policy.md) | Dependency policy | superseded by [ADR-0024](0024-dependency-policy-with-a-7z-reader.md) |
| [0005](0005-target-frameworks.md) | Target frameworks and one public API | released (v1.0.0) |
| [0006](0006-shared-http-layer.md) | Shared HTTP layer for REST providers | superseded by [ADR-0019](0019-shared-http-layer-tested-through-test-host.md) |
| [0007](0007-client-api-and-extensibility.md) | Client API: simple defaults, internal request shaping | superseded by [ADR-0026](0026-client-api-with-one-public-namespace-per-provider.md) |
| [0008](0008-branching-versioning-and-release.md) | Branching, versioning and release | released (v1.0.0) |
| [0009](0009-documentation-language.md) | Documentation language | released (v1.0.0) |
| [0010](0010-provider-readiness-gate.md) | Framework first: NBP as the reference provider | superseded by [ADR-0016](0016-next-providers-and-package-naming.md) |
| [0011](0011-compatibility-policy.md) | Compatibility policy | superseded by [ADR-0029](0029-compatibility-policy-with-marked-caller-only-interfaces.md) |
| [0012](0012-error-types-describe-conditions.md) | Error types describe conditions, not transports | superseded by [ADR-0021](0021-transport-subclasses-of-condition-errors.md) |
| [0013](0013-version-support-policy.md) | Version support policy | released (v1.0.0) |
| [0014](0014-trimming-and-native-aot.md) | Trimming and Native AOT compatibility | released (v1.0.0) |
| [0015](0015-log-and-trace-correlation.md) | Log entries are written inside the operation's span | released (v1.0.0) |
| [0016](0016-next-providers-and-package-naming.md) | Next providers and package naming | released (v1.1.0) |
| [0017](0017-http-client-logging-for-identifier-paths.md) | HttpClient logging in DI packages of identifier-carrying providers | released (v1.1.0) |
| [0018](0018-mutation-testing-before-release.md) | Mutation testing as a required check before every release | superseded by [ADR-0020](0020-mutation-testing-of-every-target-branch.md) |
| [0019](0019-shared-http-layer-tested-through-test-host.md) | Shared HTTP layer for REST providers, tested through a test-only host | released (v1.1.0) |
| [0020](0020-mutation-testing-of-every-target-branch.md) | Mutation testing as a required check before every release, on every target branch | superseded by [ADR-0028](0028-mutation-testing-in-shards-of-at-most-10-minutes.md) |
| [0021](0021-transport-subclasses-of-condition-errors.md) | Error details: transport packages, provider and typed subclasses, and a JSON-shaped metadata view | superseded by [ADR-0031](0031-result-pattern-and-error-details-without-the-obsolete-http-members.md) |
| [0022](0022-record-architecture-decisions-frozen-at-release.md) | Record architecture decisions, frozen at release | released (v1.1.0) |
| [0023](0023-mf-white-list-provider.md) | MF White List provider (`OpenUrzednik.MF.WhiteList`) | superseded by [ADR-0032](0032-mf-white-list-provider-with-the-2027-cost-rule.md) |
| [0024](0024-dependency-policy-with-a-7z-reader.md) | Dependency policy, with a 7z reader for the White List flat-file package | released (v1.1.0) |
| [0025](0025-telemetry-abstractions-with-metrics.md) | Telemetry abstractions and adapter packages, with per-operation metrics | released (v1.1.0) |
| [0026](0026-client-api-with-one-public-namespace-per-provider.md) | Client API: simple defaults, internal request shaping, one public namespace per provider | released (v1.1.0) |
| [0027](0027-white-list-flat-file-storage-and-lookup.md) | MF White List flat file: packages, caches, store contracts and lookup | accepted |
| [0028](0028-mutation-testing-in-shards-of-at-most-10-minutes.md) | Mutation testing as a required check before every release, on every target branch, in shards of at most 10 minutes | accepted |
| [0029](0029-compatibility-policy-with-marked-caller-only-interfaces.md) | Compatibility policy, with caller-only interfaces marked in code | accepted |
| [0030](0030-build-time-code-quality-gate.md) | Build-time code-quality gate: analyzers with one owner per rule, local CodeQL, reasoned suppressions | accepted |
| [0031](0031-result-pattern-and-error-details-without-the-obsolete-http-members.md) | Result pattern, error contract and error details, without the obsolete HTTP members | accepted |
| [0032](0032-mf-white-list-provider-with-the-2027-cost-rule.md) | MF White List provider (`OpenUrzednik.MF.WhiteList`), with the 2027 cost rule | accepted |
