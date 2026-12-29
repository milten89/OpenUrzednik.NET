# 2026-12-28: the pipelined refresh and the SHA-512 placement (#487)

The measurement behind [#487](https://github.com/milten89/OpenUrzednik.NET/issues/487): the package's refresh (`.7z` to a checked day file through `OpenArchiveAsync`) with the single stream (`WhiteListFlatFileDecodeMethod.SingleStream`, Balanced) against the pipelined decode (`Pipelined`, Speed), and the JSON's SHA-512 inline against on a thread of its own (`Sha512Placement`), on .NET 10 and on the `netstandard2.0` build (.NET Framework). The maintainer's rule: the thread stays only on a build where it beats inline by at least 2 %. [`benchmarks/README.md`](../../../benchmarks/README.md) describes the benchmark project.

## Environment

- Machine: AMD Ryzen AI 9 HX 370 (Zen 5), 12 cores, 24 logical processors.
- Windows 11 (10.0.26300.10253), .NET SDK 11.0.101, BenchmarkDotNet 0.15.8. Runtimes: .NET 10.0.16 and .NET Framework 4.8 (4.8.10011.0), which runs the `net472` job and so the `netstandard2.0` build.
- Data: the real day 2026-12-14 (`.7z` 249.7 MB, binary day file 237.7 MB); the cache sits outside the repository and isn't committed.
- Code: `f636195` on `feature/487-pipelined-refresh` (`develop` with #569's 1 MiB block writer merged), plus this run's benchmark code (`PipelinedRefreshBenchmarks`, `--decode` for `scenario end-to-end`). Nothing else ran on the machine.
- When: 28.12.2026 from 23:07 to 00:26 (the cases, `--job medium`: 2 launches of 15 iterations after 10 warm-ups, one refresh per iteration), then the scenarios (7 min 39 s).

`PipelinedRefreshBenchmarks` sets the client's internal `Pipeline` per case (`null`, or an `ArchivePipelineSettings` with `Sha512` = `Inline` or `Thread`; the other settings are the defaults: 1 MiB blocks, depth 8), so no build of the library had to change.

## Files

`OpenUrzednik.Benchmarks.Benchmarks.PipelinedRefreshBenchmarks-report-github.md` and `…-report-full-compressed.json` are BenchmarkDotNet's exports; `scenario-end-to-end-<decode>-<runtime>.md` is the end-to-end scenario per decode path and runtime (`single`, `inline`, `thread`).

## Commands

From `benchmarks/` in the worktree, with the .NET 11 SDK (`benchmarks/global.json`) and `OUN_BENCH_CACHE` set to the data set's folder:

```bash
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- run --data real --job medium --exporters json markdown \
  --runtimes net10.0 net472 --filter '*PipelinedRefreshBenchmarks*'
# per decode path (single, inline, thread) and target (-f net10.0, -f net472):
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- scenario end-to-end --data real --source archive --runs 5 --decode inline --out scenario-end-to-end-inline-net10.0.md
```

## Results

### Time and allocations (`PipelinedRefreshBenchmarks`, `--job medium`)

Mean ± error (half of the 99.9 % confidence interval) of BenchmarkDotNet's 30 iterations, with their median beside it, because the cases that write the day file have multi-second outliers ([#548](https://github.com/milten89/OpenUrzednik.NET/issues/548); on .NET Framework every case has one: maxima of 21.3 to 22.5 s against medians of 15.8 to 16.7 s, and on .NET 10 the pipelined cases reach 18.0 and 19.0 s). The mean is BenchmarkDotNet's, with its outlier removal.

| Runtime | Decode | Mean | Median | P95 | Allocated | Against single stream (mean) |
|---|---|---:|---:|---:|---:|---:|
| .NET 10 | `SingleStream` | 12.25 ±0.09 s | 12.25 s | 12.47 s | 35.4 MB | |
| .NET 10 | `Pipelined`, SHA-512 inline | 11.96 ±0.08 s | 11.98 s | 12.29 s | 79.7 MB | −2.4 % |
| .NET 10 | `Pipelined`, SHA-512 thread | 11.79 ±0.08 s | 11.81 s | 12.03 s | 79.7 MB | −3.8 % |
| .NET Framework | `SingleStream` | 16.66 ±0.06 s | 16.66 s | 18.21 s | 284.0 MB | |
| .NET Framework | `Pipelined`, SHA-512 inline | 15.95 ±0.07 s | 15.96 s | 17.24 s | 292.5 MB | −4.3 % |
| .NET Framework | `Pipelined`, SHA-512 thread | 15.73 ±0.07 s | 15.76 s | 17.07 s | 292.8 MB | −5.5 % |

The pipeline adds about 44 MB of allocations on .NET 10 and about 8 MB on .NET Framework, where the single stream already allocates 284 MB.

### The SHA-512 placement against the 2 % rule

| Build | Inline | Thread | Thread against inline (mean; median) | Passes 2 %? |
|---|---:|---:|---:|---|
| `net10.0` | 11.96 ±0.08 s | 11.79 ±0.08 s | −1.4 %; −1.4 % | No |
| `netstandard2.0` (.NET Framework) | 15.95 ±0.07 s | 15.73 ±0.07 s | −1.4 %; −1.3 % | No |

The thread's gain is real (the two intervals don't overlap) but under 2 % on both builds, so inline stays on both. After this run the thread placement was removed from the library (commit `26fe0d7`, #487): `Sha512Placement`, the `PipelinedThread` case and `--decode thread` no longer exist, so the thread rows here are the record of that path. The `scenario end-to-end` medians of five runs agree on .NET Framework (16.29 against 16.15 s, −0.8 %) and put the thread 1.9 % behind on .NET 10 (12.26 against 12.49 s, five runs, so within their spread).

### Peak memory (`scenario end-to-end --source archive`, 5 runs each in a fresh process)

Medians of the peak working set (`Process.PeakWorkingSet64`, runtime start-up included), the managed heap's peak and the wall clock.

| Runtime | Decode | Peak working set | Managed heap peak | Wall clock (min to max) |
|---|---|---:|---:|---:|
| .NET 10 | `SingleStream` | 118.1 MB | 76.6 MB | 12.87 s (12.62 to 15.89) |
| .NET 10 | `Pipelined`, inline | 126.5 MB | 85.3 MB | 12.26 s (12.20 to 12.52) |
| .NET 10 | `Pipelined`, thread | 126.6 MB | 85.4 MB | 12.49 s (12.21 to 12.53) |
| .NET Framework | `SingleStream` | 111.5 MB | 69.4 MB | 17.20 s (16.98 to 17.51) |
| .NET Framework | `Pipelined`, inline | 120.0 MB | 69.5 MB | 16.29 s (16.12 to 16.54) |
| .NET Framework | `Pipelined`, thread | 120.1 MB | 69.8 MB | 16.15 s (16.01 to 16.32) |

The pipeline costs about 8.4 MB of peak working set on both runtimes (the 8 MiB of block buffers); the thread placement adds nothing measurable.

## Caveats

- The refresh is bound by the LZMA decode (the LZMA decode alone took 12.40 s on .NET 10 in the [27.12 run](../2026-12-27-overnight/README.md), against 12.25 s for the whole single-stream refresh here), so what a pipeline can hide is small.
- The 2 % decision rests on 30 iterations per case with errors of 0.07 to 0.09 s; the gain is 0.16 to 0.22 s, a quarter to a third of the 2 % line (0.24 s on .NET 10, 0.32 s on .NET Framework). Another machine with fewer cores could rank them differently; the Speed profile falls back to the single stream under 3 logical processors.
- Not measured: a machine with fewer than 24 logical processors, Linux, and the write-behind thread of ADR-0027 (left out by decision).
- `verify` was not run for this issue: the cases don't use the prototypes, and each iteration checks the day against `day.bin` (`Verifier.CheckDay`). The `verify` run of #485's worktree (same data set) stops on prototypes of #464 and #505 that predate #487.
- A first run of the scenarios failed at once ("Unknown option --decode": the option wasn't in the scenario's list); the numbers above are from the second run after the fix.
