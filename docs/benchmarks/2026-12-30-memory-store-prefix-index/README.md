# 2026-12-30: the memory store's prefix index (#541)

The measurement behind [#541](https://github.com/milten89/OpenUrzednik.NET/issues/541). Before #541, `WhiteListFlatFileMemoryStore` searched each whole list with #481's interpolation search. With #541, loading a day builds a 16-bit prefix index per list, and a lookup interpolates inside its prefix's bucket, as the disk store does. This run measures the lookups (`LookupBenchmarks`) and the load of a day (`ImportBenchmarks`, `LibraryMemory`) on `develop` and on the #541 branch, in one session, with the same job, data set and runtimes. [`benchmarks/README.md`](../../../benchmarks/README.md) describes the benchmark project.

## Environment

- Machine: AMD Ryzen AI 9 HX 370 (Zen 5), 12 cores, 24 logical processors, the High performance power plan.
- Windows 11 (10.0.26300.10253), .NET SDK 11.0.101, BenchmarkDotNet 0.15.8. Runtimes: .NET 10.0.16 and .NET Framework 4.8 (4.8.10011.0), which runs the `net472` job and so the `netstandard2.0` build.
- Data: the real day 2026-12-14 (`20261214.7z`, 249.7 MB; 3,349,272 active and 349,067 exempt hashes). The data set was prepared again from the kept archive for this run, because the earlier one predated #506's block table: the binary day file is now 237.7 MB. Both jobs read the same prepared files. The data set stays in the local cache and isn't committed.
- Nothing else ran on the machine. CPU samples between and during the jobs showed only the benchmark's own process.

| Job | Code | Time |
|---|---|---:|
| develop | `develop` at `b627c38`, plus `e6fd66b` cherry-picked (the `LibraryMemory` import case, public API only) | 09:42 to 11:06 (1 h 23 min 49 s) |
| 541 | `4cecc48` on `feature/541-memory-store-prefix-index` | 11:07 to 12:31 (1 h 23 min 40 s) |

Every case ran in both jobs, and none failed. `verify --data real` passed on .NET 10 in both worktrees before the jobs. Each benchmark checks its store against the known answers in its global setup, and the import case checks each iteration's store after the iteration, on both runtimes.

## Files

`develop/` and `541/` each hold BenchmarkDotNet's `*-report-github.md` and `*-report-full-compressed.json` for `ImportBenchmarks` and `LookupBenchmarks`. To compare the two jobs:

```bash
uv run benchmarks/compare.py docs/benchmarks/2026-12-30-memory-store-prefix-index/develop docs/benchmarks/2026-12-30-memory-store-prefix-index/541
```

## Commands

From `benchmarks/` in each job's worktree, with the .NET 11 SDK (`benchmarks/global.json`). `--job medium` is 2 launches of 15 iterations after 10 warm-ups.

```bash
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- prepare --real --date 2026-12-14   # once, from the kept archive
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- verify --data real
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- run --data real --filter '*ImportBenchmarks*' '*LookupBenchmarks*' \
  --job medium --runtimes net10.0 net472 --exporters json markdown
```

## Results

Mean ± error (half of the 99.9 % confidence interval) of 30 iterations; the median where the mean and the median disagree.

### Lookups in the memory store (`LookupBenchmarks`, `LibraryMemory`)

| Runtime | Query | `develop` (#481, whole list) | #541 (prefix bucket) | Change | Allocated |
|---|---|---:|---:|---:|---:|
| .NET 10 | Active hit | 440.0 ±81.4 ns | 260.8 ±52.1 ns | −41 % | 80 B |
| | Exempt hit | 585.0 ±17.1 ns | 265.4 ±24.9 ns | −55 % | 80 B |
| | Miss | 510.0 ±14.0 ns | 247.3 ±30.7 ns | −52 % | 80 B |
| | 24 candidates, one by one | 13,363.8 ±307.7 ns | 5,017.6 ±232.1 ns | −62 % | 1,920 B |
| | 24 candidates, one batch | 9,934.9 ±174.5 ns | 3,723.7 ±131.6 ns | −63 % | 1,640 B |
| .NET Framework | Active hit | 558.3 ±13.2 ns | 318.5 ±8.8 ns | −43 % | 88 B |
| | Exempt hit | 671.9 ±13.8 ns | 529.5 ±139.6 ns (median 422.6) | −21 % (median −36 %) | 88 B |
| | Miss | 670.7 ±14.7 ns | 373.7 ±11.6 ns | −44 % | 88 B |
| | 24 candidates, one by one | 15,794.6 ±206.1 ns | 8,758.0 ±674.4 ns | −45 % | 2,118 B |
| | 24 candidates, one batch | 13,838.4 ±210.6 ns | 7,310.9 ±182.5 ns | −47 % | 1,653 B |

The allocations didn't change: they are the `Task` that `FindAsync` returns and, for the candidates, the benchmark's copy of them.

### The memory store against the disk store, within each job

The disk store (`LibraryDisk`, the mapped file) runs the same code in both jobs: #541 only moved one of its constants. Each job's ratio of the two stores compares cases that ran minutes apart under the same conditions, so it holds up better than a comparison across jobs (see [Caveats](#caveats)).

| Runtime | Query | `develop`: disk | `develop`: memory / disk | #541: disk | #541: memory / disk |
|---|---|---:|---:|---:|---:|
| .NET 10 | Active hit | 306.0 ±11.6 ns | 1.44 | 297.6 ±18.2 ns | 0.88 |
| | Exempt hit | 328.4 ±8.9 ns | 1.78 | 344.8 ±14.6 ns | 0.77 |
| | Miss | 316.4 ±7.9 ns | 1.61 | 534.1 ±53.2 ns | 0.46 |
| | 24 candidates, one by one | 8,788.9 ±414.2 ns | 1.52 | 11,374.7 ±485.3 ns | 0.44 |
| | 24 candidates, one batch | 7,718.9 ±336.9 ns | 1.29 | 9,858.0 ±1,385.6 ns | 0.38 |
| .NET Framework | Active hit | 384.7 ±8.5 ns | 1.45 | 407.8 ±14.0 ns | 0.78 |
| | Exempt hit | 572.6 ±9.9 ns | 1.17 | 584.6 ±11.1 ns | 0.91 |
| | Miss | 577.9 ±14.0 ns | 1.16 | 608.7 ±28.1 ns | 0.61 |
| | 24 candidates, one by one | 13,621.4 ±320.1 ns | 1.16 | 13,984.1 ±257.0 ns | 0.63 |
| | 24 candidates, one batch | 12,428.6 ±252.8 ns | 1.11 | 13,338.1 ±975.0 ns | 0.55 |

Before #541, the memory store was slower than the disk store in every case on both runtimes. With #541 it is faster in every case but two, where the intervals overlap and so there is no difference: the active hit on .NET 10 (260.8 ±52.1 against 297.6 ±18.2 ns) and the exempt hit on .NET Framework (529.5 ±139.6 against 584.6 ±11.1 ns).

### Loading a day (`ImportBenchmarks`, `LibraryMemory`)

`WhiteListFlatFileMemoryStore.ImportAsync` of a day that `OpenBinaryAsync` opened before the iteration: both lists into managed arrays, and with #541 also each list's prefix index. `ManagedArray` is the benchmark's own loader, the same code in both jobs, shown as a control.

| Runtime | Case | `develop` | #541 | Allocated `develop` → #541 |
|---|---|---:|---:|---:|
| .NET 10 | `LibraryMemory` | 73.68 ±3.06 ms (median 72.23) | 81.66 ±5.30 ms (median 79.81) | 237,353,216 → 237,877,464 B (+524,248) |
| .NET 10 | `ManagedArray` (control) | 61.31 ±2.46 ms | 59.03 ±1.11 ms | 238,700,136 B both |
| .NET Framework | `LibraryMemory` | 167.17 ±6.03 ms (median 169.49) | 170.49 ±5.57 ms (median 167.16) | 237,882,232 → 238,398,392 B (+516,160) |
| .NET Framework | `ManagedArray` (control) | 166.34 ±7.62 ms | 159.64 ±3.92 ms | 239,312,576 → 239,328,960 B |

- **Memory:** the two indexes add 0.52 MB per day (2 × 65,537 `int`), 0.2 % of the 237 MB the day already allocates. The .NET 10 figure is within 48 bytes of the arrays' 524,296. On .NET Framework the allocation count is less exact.
- **Time:** on .NET Framework there is no difference. On .NET 10 the load took 8.0 ms longer (+11 %), but the two intervals touch (70.6 to 76.7 ms against 76.4 to 87.0 ms) and the #541 job's two launches disagree (medians 78.1 and 88.5 ms), so this run doesn't settle it. Either way, the index costs at most about 8 ms on a load that `OpenBinaryAsync` precedes with 0.44 s ([run of 27.12.2026](../2026-12-27-overnight/README.md)).

### Against the figures in #541

- #481's indicative `--job short` numbers in the issue had the memory store's active hit at 626 → 491 ns. The same `develop` code measured 440.0 ±81.4 ns here (336.0 ±15.1 ns in the [run of 27.12.2026](../2026-12-27-overnight/README.md)), and #541 brings it to 260.8 ±52.1 ns on .NET 10.
- The issue put the disk store's bucket search at 413 ns before #481. After #481 it took 297.6 to 306.0 ns for an active hit in this run's two jobs. The memory store now matches it for an active hit on .NET 10 and beats it in the other .NET 10 cases (previous table).
- #464's report measured the prototype's whole-list interpolation at 278 ns against 144 ns inside a bucket on the mapped file, a ratio of 0.52. The memory store's ratio for an active hit here is 0.59 on .NET 10 (260.8 against 440.0 ns) and 0.57 on .NET Framework, close to the prototype's.

## Caveats

- **Swings between the jobs:** cases whose code didn't change moved by up to −39 % and +69 % between the two jobs (the file-reads prototype's exempt hit on .NET Framework: 11.37 then 7.00 µs). For example, the disk store's miss on .NET 10 took 316.4 ±7.9 ns, then 534.1 ±53.2 ns, in both launches. The mapped prototype's active hit took 358.2 ±21.6 ns, then 244.3 ±5.8 ns. Inside some cases the two launches disagree too: the memory store's active hit on .NET 10 had launch medians of 317.9 and 556.6 ns on `develop`, and 324.6 and 185.2 ns on #541. One possible cause, inferred and not checked: the HX 370 mixes Zen 5 and Zen 5c cores, so a launch's speed depends on which cores Windows gives its process. So a single case's percentage across the jobs can be off by tens of percent. The result rests on two things. First, all ten memory-store cases moved in the same direction on both runtimes, and every launch of #541 was faster than every launch of `develop` except in the .NET 10 active hit (324.6 against 317.9 ns in the first launches). Second, each job's ratio to the disk store moved from above 1 to below 1.
- **Inconclusive, worth a rerun on an idle machine:** the .NET 10 load time (`ImportBenchmarks`, `LibraryMemory`), the .NET Framework exempt hit (529.5 ±139.6 ns, with a large spread), and the memory store against the disk store in those two cases. Two ways to cut the swings: more launches (`--launchCount 6`), or an `--affinity` mask that keeps every case on the same core type. Use the same settings in both jobs.
- **Not measured:** the peak working set of a process holding a day in the memory store (no scenario covers the package's memory store; the allocated bytes above are the load's own), Linux, and a machine without Zen 5's AVX-512.
- `verify` ran only on .NET 10. On .NET Framework the benchmarks' own checks (above) stood in for it.
