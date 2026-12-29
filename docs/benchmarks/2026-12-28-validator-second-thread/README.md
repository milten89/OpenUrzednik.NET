# 2026-12-28: the validator's second thread and the sort check (#485)

The measurement behind [#485](https://github.com/milten89/OpenUrzednik.NET/issues/485) ([PR #570](https://github.com/milten89/OpenUrzednik.NET/pull/570)): the check of a binary day file (`BinaryDayValidator`) runs its structural checks on a second thread (`WhiteListFlatFileOptions.ValidatorSecondThread`), and the sort check compares each hash as eight `ulong`s. [`benchmarks/README.md`](../../../benchmarks/README.md) describes the benchmark project.

## Environment

- Machine: AMD Ryzen AI 9 HX 370 (Zen 5), 12 cores, 24 logical processors.
- Windows 11 (10.0.26300.10253), .NET SDK 11.0.101, BenchmarkDotNet 0.15.8. Runtimes: .NET 10.0.16 and .NET Framework 4.8 (4.8.10011.0), which runs the `net472` job.
- Data: the real day 2026-12-14 (3,349,272 active and 349,067 exempt hashes, binary day file 237.7 MB), prepared again on the current format; the cache sits outside the repository and isn't committed.
- Baseline: `e99311a` (`develop` with #574, the one the branch last merged). Change: `855c1c9` on `feature/485-validator-second-thread`. Both rebuilt for this run; nothing else ran on the machine.
- When: 28.12.2026. `--job medium` is 2 launches of 15 iterations after 10 warm-ups. The cases of the two builds ran one after the other (the baseline 7 min 38 s, the change 10 min 17 s), then the scenario (8 min 24 s).

## Files

`e99311a/` and `855c1c9/` hold BenchmarkDotNet's `*-report-github.md` and `*-report-full-compressed.json` for `BinaryValidatorBenchmarks` and `HashCompareAlternatives.SortCheck*` of the baseline and of the change. `scenario-end-to-end-<profile>-<runtime>.md` is the end-to-end scenario per profile and runtime (the change's build).

## Commands

From `benchmarks/` in each worktree, with the .NET 11 SDK (`benchmarks/global.json`) and `OUN_BENCH_CACHE` set to the data set's folder:

```bash
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- run --data real --job medium --exporters json markdown \
  --runtimes net10.0 net472 --filter '*BinaryValidatorBenchmarks*' '*HashCompareAlternatives.SortCheck*'
# per profile (memory, balanced, speed) and target (-f net10.0, -f net472), in the change's worktree:
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- scenario end-to-end --data real --runs 5 --profile memory --out scenario-end-to-end-memory-net10.0.md
```

`BinaryValidatorBenchmarks` has a `SecondThread` parameter on the change's branch only; the baseline has one case per `FileBuffer`, which runs on one thread. `scenario end-to-end` got a `--profile` option in this PR's benchmark code.

## Results

### The whole check (`BinaryDayValidator`, warm cache)

The file is opened unbuffered (`FileBuffer` 1) or with the download client's 80 KiB buffer. The sort check is the only change between the baseline and `SecondThread = false`; `SecondThread = true` adds the second thread.

| Runtime | `FileBuffer` | Baseline `e99311a` | Change, one thread | Change, second thread | Allocated (baseline, one thread, second thread) |
|---|---:|---:|---:|---:|---|
| .NET 10 | 1 | 59.32 ±1.06 ms | 53.39 ±1.17 ms | 51.34 ±1.58 ms | 2.14, 2.19, 2.55 MB |
| .NET 10 | 81,920 | 60.66 ±1.81 ms | 53.88 ±1.08 ms | 51.44 ±2.26 ms | 2.22, 2.27, 2.63 MB |
| .NET Framework | 1 | 119.08 ±2.54 ms | 109.29 ±3.25 ms | 83.46 ±5.72 ms | 2.87, 2.93, 3.32 MB |
| .NET Framework | 81,920 | 121.62 ±2.81 ms | 108.06 ±1.68 ms | 81.38 ±3.82 ms | 2.96, 3.02, 3.39 MB |

- The sort check's change saves 5.9 to 6.8 ms on .NET 10 (10 to 11 %) and 9.8 to 13.6 ms on .NET Framework (8 to 11 %).
- The second thread saves 24 to 27 ms on .NET Framework (24 to 25 %): it overlaps the checks with the block checksums. On .NET 10 the saving is 2.0 to 2.4 ms (4 %), inside the errors of the two means (±1.2 to ±2.3 ms): no difference at this precision. The checksum is the long half there (the checks alone take about 12 ms), so little is left to overlap.
- The second thread allocates 0.36 to 0.38 MB (.NET 10) and 0.37 to 0.39 MB (.NET Framework) more per check: its read buffer and the task.

### The sort check alone (`HashCompareAlternatives.SortCheck*`)

Over the 3.3 million active hashes in memory. `SortCheckScanner` is the package's own `SortedHashScanner` (the code of the build measured); the other rows are prototypes and unchanged.

| Runtime | Package scanner, baseline | Package scanner, change | Prototype `Ulong` (same in both) |
|---|---:|---:|---:|
| .NET 10 | 8.81 ±0.05 ms | 5.74 ±0.13 ms (−35 %) | 5.37 ±0.15 ms |
| .NET Framework | 35.26 ±0.09 ms | 27.25 ±0.64 ms (−23 %) | 15.10 to 15.66 ms |

On .NET Framework the package's scanner still takes 12 ms longer than the prototype's `ulong` loop.

### Peak memory per profile (`scenario end-to-end`, the change's build, 5 runs each in a fresh process)

Memory checks on one thread; Balanced and Speed on the second (24 logical processors). Medians (min to max) of the peak working set (`Process.PeakWorkingSet64`, the runtime's start-up included) and of the managed heap's peak.

| Source | Runtime | Memory | Balanced | Speed |
|---|---|---:|---:|---:|
| binary (`OpenBinaryAsync`, the check alone) | .NET 10 | 39.6 MB (heap 3.8) | 40.2 MB (heap 4.2) | 39.9 MB (heap 4.2) |
| | .NET Framework | 36.4 MB (heap 4.9) | 38.1 MB (heap 4.9) | 36.5 MB (heap 4.9) |
| `.7z` (`OpenArchiveAsync`) | .NET 10 | 117.6 MB (heap 76.4) | 117.9 MB (heap 76.7) | 118.0 MB (heap 76.7) |
| | .NET Framework | 110.4 MB (heap 55.7) | 110.4 MB (heap 55.8) | 110.3 MB (heap 55.8) |

The second thread adds about 0.6 MB to the peak working set on .NET 10 (Balanced against Memory). On .NET Framework Balanced is 1.7 MB above Memory, but Speed, which also checks on the second thread, is 0.1 MB above it, so that difference is run-to-run noise of the working set as much as the thread's buffer. The check's wall clock is 0.51 to 0.52 s on .NET 10 in all three profiles; on .NET Framework it is 0.52 s (Speed), 0.56 s (Memory) and 0.94 s (Balanced, runs 0.89 to 1.54 s). I can't explain the Balanced figure: the same code runs in Speed. A full restore from the `.7z` takes 13.2 to 13.3 s on .NET 10 and 17.9 s on .NET Framework in every profile, so the check is about 4 % of it and the thread doesn't show.

## Caveats

- `verify` (.NET 10, the change's build) passed the package's checks (`BinaryDayValidator` on the day file, the known answers, and all 18 sort checks against the package's) and 58 checks in all. It reported two failures and then a crash, all in prototypes of other issues that predate this change and were not run on the baseline: #464's checksum prototype (SHA-256) rejects the current day file, #464's coalesced writer writes a file of another length, and #505's in-file block table (`IntegrityStore.Log2`) stops on the day file's block size. The benchmarks of this run use only the package's code and the sort-check prototypes, and each checks the validator's answer on every call (`Verifier.Expect`). The scenarios check the day with `Verifier.CheckDay`.
- Peak working sets are one process each, so they include the runtime and the page cache the process touched; the difference between profiles is a few megabytes at best.
- The cold-cache check isn't measured: the validator's time is warm, as in the earlier runs.
