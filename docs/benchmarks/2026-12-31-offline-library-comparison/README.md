# 2026-12-31: the package against PolishOpenData.BialaLista.Offline (#465)

The measurement behind [#465](https://github.com/milten89/OpenUrzednik.NET/issues/465). It compares `OpenUrzednik.MF.WhiteList.FlatFile` in each profile (Memory, Balanced, Speed; [ADR-0027](../../adr/0027-white-list-flat-file-storage-and-lookup.md)) with [PolishOpenData.BialaLista.Offline](https://www.nuget.org/packages/PolishOpenData.BialaLista.Offline/1.12.0) 1.12.0, the only other offline White List library on nuget.org (29.12.2026). The library's public API works on whole checks, so the run measures whole checks and the preparation of a day, from download to a ready store, not lookups behind `IHashStore`. [`benchmarks/README.md`](../../../benchmarks/README.md#library-comparison) describes the two benchmark projects and why the library's side builds apart from ours.

Licence: the library and the package it depends on, PolishOpenData.Core 1.12.0, are MIT-licensed (the licence expression in both nuspecs), with no clause against benchmarking or publishing results. This run measured version 1.12.0. A Dependabot update of the library changes what this comparison measures (its code, and the SharpCompress version it brings): after it merges, open an issue to rerun the comparison (the `benchmarker` agent).

## Environment

- Machine: a laptop with an AMD Ryzen AI 9 HX 370 (BenchmarkDotNet's header: "AMD Ryzen AI 9 HX 370 w/ Radeon 890M 2.00GHz, 1 CPU, 24 logical and 12 physical cores"), the High performance power plan (BenchmarkDotNet set it for each run). The run recorded no clock speeds or temperatures.
- Windows 11 (10.0.26300.10253), .NET SDK 11.0.101, BenchmarkDotNet 0.15.8. Runtime: .NET 10.0.16 on both sides. The library's side builds for net10.0 only, so this run has no .NET Framework or Linux numbers.
- Data: the real day 2026-12-14 (`20261214.7z`, 249.7 MB as the [run of 14.12.2026](../2026-12-14-flat-file-storage/README.md) measured it; 3,349,272 active and 349,067 exempt hashes, 1,510 masks), kept in the cache folder from an earlier `prepare` (the log's prepare step says so); the binary day file is 237.7 MB (the `memory` table below). Both sides downloaded the same `.7z` from the same loopback server and checked the same 12 pairs from `pairs` (`comparison.txt`, kept with the data set and not committed): 4 found directly on the active list (the listed pair among them), 2 found through a virtual-account mask, and 6 not found (the made-up account at the bank with the most masks among them, which has 23 masks, as in the [run of 22.12.2026](../2026-12-22-flat-file-alternatives/README.md)); none on the exempt list. The `pairs` step's output in [`run-log-excerpt.txt`](run-log-excerpt.txt) lists each case with its answer, NIPs and accounts left out. `CheckMany`'s batch repeats these 12, so its time per check depends on this mix.
- Code: `9978df2`, a local merge of `develop` at `51662e1` into the PR branch at `dab7f7b` (`chore/465-compare-offline-library`), made one minute before the run. The package's side uses SharpCompress 0.50.12; the library brings SharpCompress 1.0.0 into its own project.
- One script ran every step one after another, from 04:22 to 05:32 on 31.12.2026. The coordinating session started it once no other local work ran. The log doesn't record the machine's load. The next job in the same script (#548's write stalls) started at 05:32:16, after this run's last step.

The step times below, BenchmarkDotNet's per-launch allocation and exception lines, and its warnings come from the run's log; [`run-log-excerpt.txt`](run-log-excerpt.txt) holds those lines, without paths.

| Step | Time |
|---|---|
| `prepare` (kept day) and `pairs` | 04:22:42 to 04:22:52 |
| `run`, the package's side | 04:22:52 to 05:04:54 (checks 8 min 1 s, prepare 33 min 34 s) |
| `run`, the library's side | 05:04:54 to 05:30:56 (checks 3 min 46 s, prepare 22 min 6 s) |
| `memory`, the package, then the library | 05:30:56 to 05:32:15 |
| `compare.py`, 3 profiles × 2 classes | 05:32:15 to 05:32:16 |

Every case ran on both sides, and none failed. `verify` wasn't part of the script. In its place, each check class checked all 12 pairs' answers against `comparison.txt` in its global setup, each prepare iteration checked the prepared day's counts (active, exempt, masks) against the data set's, and each `memory` check child checked every pair again. A wrong answer or count would have stopped the run.

## Files

- `package/`: BenchmarkDotNet's `*-report-github.md` and `*-report-full-compressed.json` for `CheckComparisonBenchmarks` and `PrepareComparisonBenchmarks` (`OpenUrzednik.Benchmarks`, parameter `Profile`).
- `library/`: the same two classes from `OpenUrzednik.Benchmarks.ThirdParty`, which have no `Profile`.
- `memory-package-windows-net10.0.md`, `memory-library-windows-net10.0.md`: the `memory` command's tables.
- `run-log-excerpt.txt`: the #465 steps' start and end times from the run's log, and BenchmarkDotNet's GC, threading and exception lines per launch and its warnings.

To pair one profile with the library's results:

```bash
uv run benchmarks/compare.py docs/benchmarks/2026-12-31-offline-library-comparison/package \
  docs/benchmarks/2026-12-31-offline-library-comparison/library --base-params Profile=Memory --threshold 0
```

`compare.py` treats the second set as a change of the first, so it calls every row where the library takes longer a regression and exits with 1. Its exit code means nothing for this comparison.

## Commands

From `benchmarks/`, with the .NET 11 SDK (`benchmarks/global.json`), as in [`benchmarks/README.md`](../../../benchmarks/README.md#overnight-run). `--job medium` is 2 launches of 15 iterations after 10 warm-ups.

```bash
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- prepare --real --date 2026-12-14     # kept the prepared day
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- pairs --data real
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- run --data real --filter '*Comparison*' --job medium --runtimes net10.0 --exporters json markdown
dotnet run -c Release --project OpenUrzednik.Benchmarks.ThirdParty -- run --data real --filter '*' --job medium --runtimes net10.0 --exporters json markdown
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- memory --data real --out ../artifacts/benchmarks/package-memory.md
dotnet run -c Release --project OpenUrzednik.Benchmarks.ThirdParty -- memory --data real --out ../artifacts/benchmarks/library-memory.md
for profile in Memory Balanced Speed; do
  for class in CheckComparisonBenchmarks PrepareComparisonBenchmarks; do
    uv run compare.py ../artifacts/benchmarks/results/OpenUrzednik.Benchmarks.Comparison.$class-report-full-compressed.json \
      ../artifacts/benchmarks/results/OpenUrzednik.Benchmarks.ThirdParty.$class-report-full-compressed.json --base-params Profile=$profile --threshold 0
  done
done
```

## Results

Mean ± error (half of the 99.9 % confidence interval) of up to 30 iterations, after BenchmarkDotNet removed its outliers. The library has one way to run, so its one result stands against each profile. "Library ÷ package" is the library's mean divided by the profile's, rounded to one decimal (to whole numbers from 10), since the two sides ran one after the other ([Caveats](#caveats)).

### Whole checks (`CheckComparisonBenchmarks`)

One check of a NIP and an account, input validation included. `CheckMany` is the time per check of a 1,024-pair batch spread over the cores: the library's `CheckManyAsync` against `Parallel.For` over the package's verifier.

| Case | Package, Memory | Package, Balanced | Package, Speed | Library | Library ÷ package (M / B / S) |
|---|---:|---:|---:|---:|---:|
| `CheckListed` (listed pair) | 1.773 ±0.005 ms | 1.784 ±0.006 ms | 1.766 ±0.004 ms | 3.888 ±0.125 ms | 2.2 / 2.2 / 2.2 |
| `CheckMissAtMaskedBank` (made-up account, 23 masks) | 12.094 ±0.042 ms | 11.592 ±0.026 ms | 6.272 ±0.065 ms | 92.858 ±1.286 ms | 7.7 / 8.0 / 15 |
| `CheckVirtualHit` (found through a mask) | 4.262 ±0.008 ms | 4.261 ±0.007 ms | 4.284 ±0.017 ms | 7.814 ±0.249 ms | 1.8 / 1.8 / 1.8 |
| `CheckMany` (per check, 1,024 pairs) | 416.4 ±3.2 µs | 414.8 ±3.3 µs | 444.4 ±6.7 µs | 2,267.7 ±88.0 µs | 5.4 / 5.5 / 5.1 |

Allocated per check, in bytes:

| Case | Package, Memory | Package, Balanced | Package, Speed | Library |
|---|---:|---:|---:|---:|
| `CheckListed` | 1,128 | 1,128 | 1,128 | 1,112 |
| `CheckMissAtMaskedBank` | 3,824 | 3,824 | 6,602 | 15,464 |
| `CheckVirtualHit` | 1,664 | 1,664 | 1,664 | 1,736 |
| `CheckMany` | 1,756 | 1,624 | 1,790 | 2,621 |

- The package is faster in every case and profile, by 1.8 to about 15 times. The intervals stay far apart in every row.
- The miss at the busiest bank shows the widest gap: 24 hash chains (the exact one, then one per mask). The library's 92.86 ms is about 24 times its listed check (3.89 ms), so it seems to compute the chains one after another; this reading comes from the arithmetic, not from the library's code. The package's Memory and Balanced profiles take about half a millisecond per chain (multi-buffer SHA-512, #478), and Speed spreads the chains over every core (#479).
- The table gives BenchmarkDotNet's figure, the second launch's. The two launches agree within 5 B in every row but the Memory profile's `CheckMany`: 1,619 B per check in the first launch, 1,756 B in the second (the `// GC:` lines in [`run-log-excerpt.txt`](run-log-excerpt.txt)), as the preparation's launches differ below.
- A single listed or virtual-account check allocates the same within about 80 bytes on both sides. The library allocates more at the busiest bank (15,464 B against the package's 3,824 B, 6,602 B in Speed) and per check of the batch (2,621 B against 1,624 to 1,790 B).

### Preparing a day (`PrepareComparisonBenchmarks`)

Download over loopback, decode and check, and write the store, into an empty folder. The package runs `WhiteListFlatFileRefresher.RefreshAsync` into a disk store, with no archive store; its time includes #498's flushes of the written files to the disk. The library runs `PrepareAsync`, which writes its index; whether it flushes to the disk isn't known. One preparation per iteration. The first-launch column comes from the run's log ([`run-log-excerpt.txt`](run-log-excerpt.txt), the `// GC:` lines); the exports hold only the second launch's figure.

| Side | Mean | Median | Allocated (second launch) | Allocated (first launch) | Library ÷ package |
|---|---:|---:|---:|---:|---:|
| Package, Memory | 12.61 ±0.16 s | 12.59 s | 16.3 MB | 28.5 MB | 1.9 |
| Package, Balanced | 12.45 ±0.15 s | 12.47 s | 42.0 MB | 46.0 MB | 2.0 |
| Package, Speed | 12.07 ±0.11 s | 12.07 s | 83.9 MB | 83.8 MB | 2.0 |
| Library | 24.38 ±0.15 s | 24.33 s | 214.8 MB | 181.1 MB | |

- The library takes about twice as long as each profile.
- Among the profiles, Speed is faster than Memory and Balanced (the intervals don't overlap). Memory and Balanced show no difference.
- Allocated: MB here are 10⁶ bytes. BenchmarkDotNet's own tables print the same bytes in units of 1,024² and call them MB (15.53 MB for the Memory profile), while `compare.py` prints 10⁶ (16.28 MB). With one invocation per iteration, BenchmarkDotNet's allocation figure comes from one invocation per launch (the log's GC line counts 1 operation), and its table shows the second launch's. In the log, the two launches disagree by up to 75 % (Memory: 28.5 then 16.3 MB; library: 181.1 then 214.8 MB). A likely cause, not checked: buffers that a pool keeps between preparations once it has them. Whichever launch you take, the library allocates 2.2 to 13 times what a profile allocates (181.1 against 83.9 MB, 214.8 against 16.3 MB).

### Memory and disk (`memory`)

One child process per step and side: the first prepares the day into an empty folder, the second opens that store and checks every pair once, then the 1,024-pair batch once. Each step ran once, so these numbers have no error estimate. MB are 10⁶ bytes.

| Side | Step | Seconds | Peak working set MB | Private MB | Allocated MB | Store MB |
|---|---|---:|---:|---:|---:|---:|
| Package, Memory | prepare | 13.3 | 122.6 | 90.4 | 76.3 | 237.7 |
| | check | 1.2 | 46.1 | 19.0 | 4.5 | 237.7 |
| Package, Balanced | prepare | 12.8 | 123.1 | 90.6 | 76.6 | 237.7 |
| | check | 0.8 | 42.5 | 16.0 | 2.8 | 237.7 |
| Package, Speed | prepare | 12.5 | 131.5 | 98.6 | 85.2 | 237.7 |
| | check | 0.8 | 44.4 | 17.8 | 3.0 | 237.7 |
| Library | prepare | 25.8 | 258.6 | 201.9 | 215.7 | 59.7 |
| | check | 2.9 | 46.7 | 20.4 | 4.3 | 59.7 |

- Preparing a day, the library's peak working set (258.6 MB) is about twice the package's in every profile (122.6 to 131.5 MB). Checking, both sides peak at 42 to 47 MB.
- The library's store takes a quarter of the disk space: 59.7 MB against the package's 237.7 MB day file. Over the day's 3,698,339 hashes (3,349,272 active and 349,067 exempt), the `memory` table's sizes come to about 16.1 against 64.3 bytes per hash. [#595](https://github.com/milten89/OpenUrzednik.NET/issues/595) read the library's source: it keeps 16-byte prefixes of the hashes in 65,536 buckets, where the package keeps all 64 bytes of each SHA-512 hash (ADR-0027).
- `Allocated` here counts the whole child process, start-up and the data set's opening included, from a fresh start. It is larger than BenchmarkDotNet's figure for the same step for the package's profiles (76.3 against 16.3 MB for Memory), because BenchmarkDotNet measures after warm-up. A user's first refresh in a new process resembles this table more than the previous one.
- In this table the Memory profile's prepare peaks at about the same working set as Balanced's (122.6 against 123.1 MB, 0.5 MB lower). With one run each, this table can't separate them.

## Caveats

- **Run order:** the sides ran one after the other, the package from 04:22 to 05:04, then the library after 42 minutes of load, on a laptop's processor, with no record of clock speeds or temperatures. A drift between the two halves would shift every library ÷ package ratio the same way. The gaps here are far larger than such a drift is likely to be, but the ratios are rounded so as not to claim more precision than that.
- **What compares:** both sides ran in the same session on the same machine, with the same job, runtime, data set, loopback server and pairs. The sides are two programs, though: different benchmark projects, and SharpCompress 0.50.12 on the package's side against 1.0.0 on the library's. The preparation times include each side's 7z decoder.
- **Not the same store:** the library's index keeps 16 bytes of each hash (above), and the package's day file also carries #506's block table. The disk sizes compare the stores as each side ships them, not the same data.
- **`CheckMany`** measures each side's batch as a user would run it, so the two sides batch differently: the library's `CheckManyAsync` against the benchmark's `Parallel.For` over the package's verifier, which has no batch method. The library's `CheckMany` is bimodal (BenchmarkDotNet's `MultimodalDistribution` warning in the log; the export's launch medians are 2.39 and 2.12 ms). The gap to the package (5.1 to 5.5 times) dwarfs that spread.
- **Inside the package:** the Speed profile's `CheckMany` (444.4 ±6.7 µs) is slower than Balanced (414.8 ±3.3 µs). Speed spreads each check's chains over every core, on top of the batch's own `Parallel.For`. At the busiest bank, Memory's file reads cost 0.5 ms more than Balanced's mapped file (12.09 against 11.59 ms). Both lie outside #465's question.
- **Exceptions:** the log ([`run-log-excerpt.txt`](run-log-excerpt.txt)) shows an exception count only for the library's prepare: 1 in each launch. The preparation finished and its counts matched, so the library caught it itself. The log doesn't say which exception it was.
- **`compare.py`'s p99** for the library's prepare (25.57 s) is the iteration BenchmarkDotNet removed as an outlier: `compare.py` takes its percentile from every actual iteration.
- **Drive:** the run didn't record the drive. The package's prepares, each writing a 237.7 MB day file, ended about 4 minutes before the library's prepares began (the library's checks ran in between), and [#548](https://github.com/milten89/OpenUrzednik.NET/issues/548)'s write-stall run suspects a drive whose fast write cache fills up as a cause of stalls. The library's prepare has an error of only ±0.15 s and takes about twice as long as each profile's, which suggests the drive doesn't change the conclusions; this run can't rule it out.
- **Not measured:** .NET Framework and Linux (the library's side builds for net10.0 only), the memory caps (`memory` has no `--cap`), cold-cache checks, and a machine without AVX-512.
