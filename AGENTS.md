# AGENTS.md

The instructions for every coding agent (Claude Code, GitHub Copilot, Codex, Cursor, ...) are in [`CLAUDE.md`](CLAUDE.md). Read it before you change anything. This file doesn't repeat its rules.

The rest of each area's rules are in [`.claude/rules/`](.claude/rules/). Claude Code loads a rule file by itself when it works with a file the rule's `paths:` match. Other agents: before you change a file, read every rule file whose paths match it.

| Rule file | Paths |
|---|---|
| [`adr.md`](.claude/rules/adr.md) | `docs/adr/**` |
| [`client-api.md`](.claude/rules/client-api.md) | `src/**/*.cs`, `tests/**/*.cs`, `samples/**/*.cs` |
| [`code-conventions.md`](.claude/rules/code-conventions.md) | `src/**/*.cs`, `samples/**/*.cs`, `benchmarks/**/*.cs` |
| [`compatibility.md`](.claude/rules/compatibility.md) | `src/**`, `version.json`, `**/CompatibilitySuppressions.xml` |
| [`dependencies.md`](.claude/rules/dependencies.md) | `**/*.csproj`, `**/*.props`, `**/*.targets`, `.github/dependabot.yml`, `nuget.config`, `src/*.DependencyInjection/**` |
| [`docs.md`](.claude/rules/docs.md) | `**/*.md`, `.github/ISSUE_TEMPLATE/**` |
| [`errors.md`](.claude/rules/errors.md) | `src/**/*.cs`, `tests/**/*.cs` |
| [`http.md`](.claude/rules/http.md) | `src/**/*.cs`, `tests/**/*.cs` |
| [`packaging-and-ci.md`](.claude/rules/packaging-and-ci.md) | `.github/**`, `.claude/hooks/**`, `tests/Scripts/**`, `tests/Mutation/**`, `.claude/skills/prepare-release/scripts/**`, `version.json`, `OpenUrzednik.Packages.slnf`, `OpenUrzednik.slnx`, `src/**/*.csproj`, `assets/branding/**` |
| [`performance.md`](.claude/rules/performance.md) | `src/**/*.cs`, `benchmarks/**/*.cs` |
| [`target-frameworks.md`](.claude/rules/target-frameworks.md) | `src/**`, `tests/**`, `benchmarks/**`, `samples/**`, `**/*.props`, `**/*.targets`, `version.json`, `global.json` |
| [`telemetry.md`](.claude/rules/telemetry.md) | `src/**/*.cs`, `tests/**/*.cs` |
| [`testing.md`](.claude/rules/testing.md) | `tests/**`, `src/**/*.cs` |

- Procedures (starting an issue, delegating one to the implementer, adding or changing a client method, checking the live API, writing an ADR, prose style): `.claude/skills/*/SKILL.md`.
- The agent pipeline (`/delegate`): design notes [`.claude/agents/designer.md`](.claude/agents/designer.md), delegated implementation [`.claude/agents/implementer.md`](.claude/agents/implementer.md), code review [`.claude/agents/reviewer.md`](.claude/agents/reviewer.md), mutants before CI [`.claude/agents/mutation-tester.md`](.claude/agents/mutation-tester.md), benchmark runs [`.claude/agents/benchmarker.md`](.claude/agents/benchmarker.md). Each file's frontmatter sets its model and effort.
- Binding architecture decisions: [`docs/adr/`](docs/adr/README.md).
