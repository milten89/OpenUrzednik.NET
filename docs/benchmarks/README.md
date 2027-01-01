# Benchmark runs

Published runs of the flat-file benchmarks ([`benchmarks/`](../../benchmarks/README.md)), kept so later changes can be compared against them (`uv run benchmarks/compare.py <run folder> <new results>`; for a run with several sets of results in subfolders, one per branch, commit or side, pass one subfolder: `compare.py` stops on a benchmark it finds twice).

Each run has a folder `<yyyy-MM-dd>-<topic>/` with:

- BenchmarkDotNet's exports, Markdown and JSON (`*-report-github.md`, `*-report-full-compressed.json`);
- the scenarios' output (`scenario*.md`, one file per OS and runtime);
- for a run that logs every iteration (`WriteStallBenchmarks`), the per-iteration CSVs in a folder per run and `stalls.py`'s `summary.md`;
- a `README.md`: the environment (CPU, OS, runtimes, the data set, as a synthetic seed and scale or the real day's date, and the commit), the commands and the key tables.

A decision that relies on a run links its folder (ADR-0027 links the runs of 14.12 for #362, 22.12 for #464, #445 and #480, 27.12 overnight for #445, the three runs of 28.12 for #506, #485 and #487, and 30.12 for #541).

| Run | Data set | Runtimes | Used by |
|---|---|---|---|
| [`2026-12-14-flat-file-storage`](2026-12-14-flat-file-storage/README.md) | Real day 2026-12-14 | .NET 10, .NET 11, .NET Framework 4.7.2/4.8/4.8.1 (Windows 11); .NET 10, .NET 8 (Ubuntu 26.04, WSL 2) | [ADR-0027](../adr/0027-white-list-flat-file-storage-and-lookup.md) (#362) |
| [`2026-12-22-flat-file-alternatives`](2026-12-22-flat-file-alternatives/README.md) | Real day 2026-12-14 | .NET 10, .NET 8, .NET 11, .NET Framework 4.8 for net472 (Windows 11); .NET 10 and .NET 8 scenarios on Ubuntu 26.04 (WSL 2) | [ADR-0027](../adr/0027-white-list-flat-file-storage-and-lookup.md) (#464; #445: managed memory, file reads' working set, cold tail and memory caps; #480: the `RandomAccess` prototype) |
| [`2026-12-27-corruption-detection`](2026-12-27-corruption-detection/README.md) | Real day 2026-12-14 | .NET 10, .NET Framework 4.8 for net472 (Windows 11); scenarios on .NET 10 | #505's recommendation for #506 |
| [`2026-12-27-overnight`](2026-12-27-overnight/README.md) | Real day 2026-12-14 | .NET 10, .NET Framework 4.8 for net472 (Windows 11) | [#546](https://github.com/milten89/OpenUrzednik.NET/issues/546): the results of #536, #538 (#477), #542 (#481), #543 (#482), #545 (#478) and #446; [ADR-0027](../adr/0027-white-list-flat-file-storage-and-lookup.md) (#445: the restores, the mask candidates and the library stores' lookups) |
| [`2026-12-28-block-hashes`](2026-12-28-block-hashes/README.md) | Real day 2026-12-14 | .NET 10 (Windows 11) | [ADR-0027](../adr/0027-white-list-flat-file-storage-and-lookup.md) (#506's block hash, #486's validation time) |
| [`2026-12-28-pipelined-refresh`](2026-12-28-pipelined-refresh/README.md) | Real day 2026-12-14 | .NET 10, .NET Framework 4.8 for net472 (Windows 11) | [#487](https://github.com/milten89/OpenUrzednik.NET/issues/487), [#578](https://github.com/milten89/OpenUrzednik.NET/issues/578) (an addition of 2027-01-01: where the allocations come from), [ADR-0027](../adr/0027-white-list-flat-file-storage-and-lookup.md) |
| [`2026-12-28-validator-second-thread`](2026-12-28-validator-second-thread/README.md) | Real day 2026-12-14 | .NET 10, .NET Framework 4.8 for net472 (Windows 11) | [#485](https://github.com/milten89/OpenUrzednik.NET/issues/485) ([PR #570](https://github.com/milten89/OpenUrzednik.NET/pull/570)), [ADR-0027](../adr/0027-white-list-flat-file-storage-and-lookup.md) |
| [`2026-12-30-memory-store-prefix-index`](2026-12-30-memory-store-prefix-index/README.md) | Real day 2026-12-14 (prepared again after #506) | .NET 10, .NET Framework 4.8 for net472 (Windows 11) | [#541](https://github.com/milten89/OpenUrzednik.NET/issues/541), [ADR-0027](../adr/0027-white-list-flat-file-storage-and-lookup.md) |
| [`2026-12-31-offline-library-comparison`](2026-12-31-offline-library-comparison/README.md) | Real day 2026-12-14 | .NET 10 (Windows 11) | [#465](https://github.com/milten89/OpenUrzednik.NET/issues/465): the package's profiles against PolishOpenData.BialaLista.Offline 1.12.0 |
| [`2026-12-31-write-stalls`](2026-12-31-write-stalls/README.md) | Real day 2026-12-14 | .NET 10 (Windows 11) | [#548](https://github.com/milten89/OpenUrzednik.NET/issues/548): the day-file write stalls, with a Defender-excluded folder as the control |
