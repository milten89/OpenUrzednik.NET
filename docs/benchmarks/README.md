# Benchmark runs

Published runs of the flat-file benchmarks ([`benchmarks/`](../../benchmarks/README.md)), kept so later changes can be compared against them (`uv run benchmarks/compare.py <run folder> <new results>`).

Each run has a folder `<yyyy-MM-dd>-<topic>/` with:

- BenchmarkDotNet's exports, Markdown and JSON (`*-report-github.md`, `*-report-full-compressed.json`);
- the scenarios' output (`scenario*.md`, one file per OS and runtime);
- a `README.md`: the environment (CPU, OS, runtimes, the data set, as a synthetic seed and scale or the real day's date, and the commit), the commands and the key tables.

A decision that relies on a run links its folder (ADR-0027 does for #362 and #464).

| Run | Data set | Runtimes | Used by |
|---|---|---|---|
| [`2026-12-14-flat-file-storage`](2026-12-14-flat-file-storage/README.md) | Real day 2026-12-14 | .NET 10, .NET 11, .NET Framework 4.7.2/4.8/4.8.1 (Windows 11); .NET 10, .NET 8 (Ubuntu 26.04, WSL 2) | [ADR-0027](../adr/0027-white-list-flat-file-storage-and-lookup.md) (#362) |
| [`2026-12-22-flat-file-alternatives`](2026-12-22-flat-file-alternatives/README.md) | Real day 2026-12-14 | .NET 10, .NET 8, .NET 11, .NET Framework 4.8 for net472 (Windows 11); .NET 10 and .NET 8 scenarios on Ubuntu 26.04 (WSL 2) | [ADR-0027](../adr/0027-white-list-flat-file-storage-and-lookup.md) (#464) |
| [`2026-12-27-corruption-detection`](2026-12-27-corruption-detection/README.md) | Real day 2026-12-14 | .NET 10, .NET Framework 4.8 for net472 (Windows 11); scenarios on .NET 10 | #505's recommendation for #506 |
| [`2026-12-27-overnight`](2026-12-27-overnight/README.md) | Real day 2026-12-14 | .NET 10, .NET Framework 4.8 for net472 (Windows 11) | [#546](https://github.com/milten89/OpenUrzednik.NET/issues/546): the results of #536, #538 (#477), #542 (#481), #543 (#482), #545 (#478) and #446 |
| [`2026-12-28-block-hashes`](2026-12-28-block-hashes/README.md) | Real day 2026-12-14 | .NET 10 (Windows 11) | [ADR-0027](../adr/0027-white-list-flat-file-storage-and-lookup.md) (#506's block hash, #486's validation time) |
| [`2026-12-28-pipelined-refresh`](2026-12-28-pipelined-refresh/README.md) | Real day 2026-12-14 | .NET 10, .NET Framework 4.8 for net472 (Windows 11) | [#487](https://github.com/milten89/OpenUrzednik.NET/issues/487), [ADR-0027](../adr/0027-white-list-flat-file-storage-and-lookup.md) |
| [`2026-12-28-validator-second-thread`](2026-12-28-validator-second-thread/README.md) | Real day 2026-12-14 | .NET 10, .NET Framework 4.8 for net472 (Windows 11) | [#485](https://github.com/milten89/OpenUrzednik.NET/issues/485) ([PR #570](https://github.com/milten89/OpenUrzednik.NET/pull/570)), [ADR-0027](../adr/0027-white-list-flat-file-storage-and-lookup.md) |
