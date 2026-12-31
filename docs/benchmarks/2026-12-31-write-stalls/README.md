# 2026-12-31: the day-file write stalls (#548)

The night run behind [#548](https://github.com/milten89/OpenUrzednik.NET/issues/548). In the overnight run of 27.12.2026 ([#546](../2026-12-27-overnight/README.md)), the cases that write the 237.7 MB day file had iterations of several seconds. `WriteStallBenchmarks` repeats the two writes that stalled most, the JSON decode (`JsonDecode`) and the binary day file's restore (`BinaryRestore`), each with one change around the write (`Mode`), and logs every iteration's phases and the system's counters. [`benchmarks/README.md`](../../../benchmarks/README.md#write-stalls) describes the modes, the logs and the night's three steps.

## Finding

Defender's real-time scanning of the written file doesn't cause the stalls. In the folder Defender excludes (step 2) the writes still stalled, up to 5.4 s, with the same signature as in the scanned folder: 95 % of the stall in the flush to the disk (the median over the stalled iterations), a disk write latency of about 11 ms against 0.3 ms, and Defender's engine at its background rate. Whether Defender adds to how often they happen isn't settled. Step 2 had fewer iterations above 1 s than steps 1 and 3 in 5 of its 6 cases (12 in total, against 39 and 66), but that is one night, a weak sign test, with steps 1 and 3 already 1.7× apart and an order nobody controlled ([Defender: step 2 against steps 1 and 3](#defender-step-2-against-steps-1-and-3)).

The stalls happen while the drive answers the flush, and no other cause the run tested explains them. The maintainer's hypothesis is that the drive's fast write cache fills and the flush waits for the slow memory; the data only partly supports it ([Hypothesis: the drive's write cache](#hypothesis-the-drives-write-cache)). What the run does show:

- the stalls are in the flush (`FlushFileBuffers`), with the disk's write latency and queue up; only 3 of the 121 iterations above 1 s had writes over 1 s before the flush;
- the modes that don't end in a flush of 238 MB of cached writes had no stall in their 60 measured iterations: `WriteThrough` (the same bytes reach the disk during the writes, and the flush finds nothing left), `LazyWrite` and `NoDiskFlush`;
- `KeepFiles` keeps the stalls, so it isn't the delete of the previous file;
- the processor's clock drops during a stall, but the writes before the flush don't stretch, so it follows the wait and doesn't cause it.

Besides the stalls, the flush has a second, slower state: about 670 ms per write instead of about 300 ms, with the flush taking about 500 ms at a disk latency of about 1.2 ms. Whole cases ran in it (`BinaryRestore` with `KeepFiles` in step 2: all 60 iterations).

## Hypothesis: the drive's write cache

The maintainer's hypothesis (31.12.2026), not proven: the drive causes the stalls. The data only partly supports it.

- The logs' headers name the disk `CT500P3PSSD8`; by its name a Crucial P3 Plus 500 GB. [StorageReview's review of the 4 TB P3 Plus](https://www.storagereview.com/review/crucial-p3-plus-ssd-review) says the P3 Plus line uses QLC NAND (StorageReview notes that Crucial doesn't say so) and a Phison E21T controller, and mentions "dynamic write acceleration". It says nothing about the size of a write cache or the speed after it, and no source read for this write-up does: the 500 GB model's cache size and post-cache speed are unknown.
- The volume was about 73 % full: 136 GB free of 498.8 GB in the logs' headers during the run, and 127 GB free of 465 GB in binary units when read on 31.12.2026 after the run. If the cache is sized from the free space, a fuller drive has less of it; that is part of the assumption below.
- The hypothesis assumes, and no source read confirms for this model, a fast write cache that fills and is followed by writes at QLC speed: once it is full, the 238 MB a write leaves in the file cache goes to the slow memory, and `FlushFileBuffers` waits until it is there.

What in this run fits it:

- The stalls are in the flush, at a disk write latency of about 11 ms against 0.3 ms, with Defender at its background rate, in the excluded folder too.
- Step 2 had far fewer stalls (12 iterations above 1 s, against 39 and 66), and it started right after step 1's `BinaryRestore` `Cooldown30s` case, whose 30 s pauses left the drive mostly idle for 42 minutes: time to empty its cache. Within step 2 the stalls came back towards its end (measured iterations above 1 s, in its order: 0, 2, 0, 3, 0 with all 60 in the slow state and two warm-up stalls, then 7).

What doesn't fit:

- The cooldowns didn't remove the stalls, and the branch's own decision rules ([Write stalls](../../../benchmarks/README.md#write-stalls)) say a backlog in the device's write cache would drain in them. `JsonDecode` `Cooldown30s` stalled in 4 measured iterations (5.5, 5.7, 1.7 and 2.3 s), each after a 30 s pause with 2.7 to 24.9 MB of other writes to the disk in it; step 2's `BinaryRestore` `Cooldown5s` stalled in 7. Only `BinaryRestore` `Cooldown30s` had none.
- Step 1's `BinaryRestore` `Package` came right after `JsonDecode` `Cooldown30s`, 42 minutes of mostly idle drive as well, and still stalled at its 13th write (1,576 ms). That weakens the argument that step 2 had fewer stalls because the drive had idled before it.
- `LazyWrite` sent a median of 233 MB per iteration to the drive (16.9 GB over the case's two launches) at a median write latency of 0.31 ms with no iteration above 506 ms, and `WriteThrough`, right after it, wrote the same 238 MB per write and never stalled (one run each, in step 1 only). A drive whose cache was full would slow those writes too.
- `NoDiskFlush`'s warm-up stall (Caveats) was in the writes at a disk write latency of 0.3 ms, while the dirty cache grew by only 68 MB and 72 MB went to the disk: the file cache held the writes back, not the drive.

What would test it: the same cases on another disk. The benchmark VM on geralt has a Samsung Pro SSD as its storage (the maintainer), and [#618](https://github.com/milten89/OpenUrzednik.NET/issues/618) plans that measurement.

## Environment

- Machine: AMD Ryzen AI 9 HX 370 (Zen 5), 12 cores, 24 logical processors. The High performance power plan was active when this was written up; the night's logs don't record it.
- Disk and volume: `C:`, NTFS, 136 GB free of 498.8 GB, the volume of both the cache folder and the excluded folder. The logs' headers name the disk as `CT500P3PSSD8`, NVMe, 500.1 GB.
- Windows 11 (10.0.26300.10253), .NET SDK 11.0.101, BenchmarkDotNet 0.15.8, .NET 10.0.16 only (the cause is the operating system's or the disk's, which both runtimes share).
- Data: the real day 2026-12-14 (3,349,272 active and 349,067 exempt hashes).
- Code: `7cbbf6d` on `chore/548-benchmark-write-stalls` (`develop` merged in before the night).
- Defender: real-time protection on in every run. The maintainer recorded Defender's exclusions (`(Get-MpPreference).ExclusionPath`) on 30.12.2026 at 18:17, with `C:\oun-stalls` among them (the list isn't published); the runs aren't elevated and log "folder excluded: unknown". The cache folder's work directory (`%LOCALAPPDATA%\OpenUrzednik\benchmarks\real\work\WriteStallBenchmarks`) isn't under any excluded path.
- Times are Warsaw time; the logs' `utc` column and file names are UTC.

| Step | Folder | Cases | Time |
|---|---|---|---|
| 1 `night-1-all` | the cache folder | all 11 | 05:32 to 07:43 (2 h 10 min 39 s) |
| 2 `night-2-excluded` | `C:\oun-stalls` (excluded) | `Package`, `KeepFiles`, `Cooldown5s` of both sources | 07:43 to 08:15 |
| 3 `night-3-again` | the cache folder | the same 6 as step 2 | 08:15 to 08:49 |

The #465 comparison ran on the machine before step 1 and ended at 05:32. Nothing of the benchmark runs in the 60 s pause before each launch, but three pauses had more than the usual 5.9 to 7.5 s of Defender CPU and up to 90 MB of disk writes: step 1's `JsonDecode` `Cooldown5s` second launch (991 MB written, 56 s of Defender CPU) and `Cooldown30s` first launch (159 MB, 17 s), and step 3's `JsonDecode` `KeepFiles` second launch (38 MB, 16 s). Something else used the disk then; the logs don't say what.

## Files

- `night-1-all/`, `night-2-excluded/`, `night-3-again/`: BenchmarkDotNet's `*-report-github.md` and `*-report-full-compressed.json`, and the per-iteration logs (`<Source>-<Mode>-net10-<time>-<pid>.csv`, one per case and launch).
- Each log's `# work directory:` line was rewritten from the user's profile path to `%LOCALAPPDATA%\…` before publishing, as the code writes it since `bba5332`; nothing else in the logs changed.
- `summary.md`: `stalls.py`'s summary of the three runs, the same as the night's own. To make it again:

```bash
uv run benchmarks/stalls.py docs/benchmarks/2026-12-31-write-stalls
```

## Commands

From `benchmarks/`, in PowerShell, as in [Overnight diagnosis](../../../benchmarks/README.md#overnight-diagnosis), with `$env:OUN_BENCH_STALLS = '1'` and `OUN_BENCH_STALL_RUN` set to each step's name. `--job medium --iterationCount 30` is 2 launches of 30 iterations after 10 warm-ups.

```powershell
$job = '--data', 'real', '--job', 'medium', '--iterationCount', '30', '--exporters', 'json', 'markdown'
$adjacent = '*WriteStallBenchmarks.Write(Source: *, Mode: Package)*', '*WriteStallBenchmarks.Write(Source: *, Mode: KeepFiles)*',
    '*WriteStallBenchmarks.Write(Source: *, Mode: Cooldown5s)*'
# 1
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- run @job --filter '*WriteStallBenchmarks*'
# 2, with $env:OUN_BENCH_STALL_DIR = 'C:\oun-stalls'
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- run @job --filter $adjacent
# 3, without OUN_BENCH_STALL_DIR
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- run @job --filter $adjacent
uv run stalls.py ..\artifacts\benchmarks\stalls | Out-File -Encoding utf8 ..\artifacts\benchmarks\stalls\summary.md
```

`stalls.py` writes to its standard output, which the night's script sent to `summary.md` with `Out-File` where [Overnight diagnosis](../../../benchmarks/README.md#overnight-diagnosis) uses `>`: the script also copied every step's output to its log with `Tee-Object`, and the summary went to the file only, so the night's log shows nothing for that step. The output is the same.

## Results

### Every case in the three steps

BenchmarkDotNet's mean and P95 leave out the iterations its default outlier rule removes (`RemoveUpper`), and that drops some or all of a case's stalls: step 1's `BinaryRestore` `Package` shows 464.8 ±82.33 ms there against a mean of 703 ms over all its iterations. Of the iterations above 1 s, BenchmarkDotNet keeps some in 6 cases: step 1's `JsonDecode` `KeepFiles` (10 of 15) and `Cooldown5s` (1 of 6), step 3's `JsonDecode` `Package` (13 of 19) and `Cooldown5s` (4 of 5), and its `BinaryRestore` `Package` (5 of 13) and `KeepFiles` (10 of 15); it removes all of them in every other case. The table therefore comes from the logs: the 60 iterations BenchmarkDotNet measured (`sequence` 12 to 41 in each launch's log, its lines 21 to 50), none removed. The P95 interpolates between ranks. "Flush > 300 ms" counts the iterations in the slow state or in a stall. BenchmarkDotNet's mean ± error (half of the 99.9 % confidence interval) is in the last column.

| Source | Mode | Step | Mean (ms) | Median (ms) | P95 (ms) | Max (ms) | > 1 s | > 2 s | Flush > 300 ms | BenchmarkDotNet mean (ms) |
|---|---|---|---:|---:|---:|---:|---:|---:|---:|---:|
| `JsonDecode` | `Package` | 1 | 781 | 704 | 802 | 5,457 | 2 | 2 | 52 | 650.6 ±61.99 |
| | | 2 (excluded) | 346 | 337 | 388 | 441 | 0 | 0 | 0 | 341.9 ±7.78 |
| | | 3 | 1,029 | 776 | 4,221 | 6,491 | 19 | 5 | 36 | 668.4 ±150.38 |
| `JsonDecode` | `KeepFiles` | 1 | 1,432 | 383 | 5,708 | 7,277 | 15 | 14 | 29 | 1,120.9 ±737.83 |
| | | 2 (excluded) | 582 | 353 | 745 | 4,073 | 2 | 2 | 22 | 466.7 ±80.01 |
| | | 3 | 1,224 | 699 | 4,622 | 6,090 | 13 | 10 | 47 | 594.6 ±86.47 |
| `JsonDecode` | `Cooldown5s` | 1 | 793 | 372 | 3,951 | 5,174 | 6 | 5 | 17 | 456.9 ±88.36 |
| | | 2 (excluded) | 340 | 333 | 373 | 447 | 0 | 0 | 0 | 333.5 ±4.50 |
| | | 3 | 479 | 339 | 1,025 | 2,875 | 5 | 1 | 10 | 424.3 ±100.21 |
| `JsonDecode` | `Cooldown30s` | 1 | 572 | 332 | 1,764 | 5,713 | 4 | 3 | 4 | 336.0 ±8.43 |
| `BinaryRestore` | `Package` | 1 | 703 | 388 | 1,747 | 5,359 | 6 | 3 | 25 | 464.8 ±82.33 |
| | | 2 (excluded) | 718 | 669 | 995 | 4,303 | 3 | 2 | 45 | 585.8 ±78.02 |
| | | 3 | 1,369 | 675 | 5,137 | 7,880 | 13 | 12 | 45 | 805.6 ±403.06 |
| `BinaryRestore` | `KeepFiles` | 1 | 1,055 | 649 | 4,383 | 6,517 | 9 | 9 | 35 | 497.0 ±89.51 |
| | | 2 (excluded) | 667 | 673 | 730 | 763 | 0 | 0 | 60 | 662.7 ±22.61 |
| | | 3 | 1,289 | 362 | 4,855 | 6,081 | 15 | 14 | 29 | 1,033.7 ±672.22 |
| `BinaryRestore` | `Cooldown5s` | 1 | 395 | 295 | 586 | 4,325 | 1 | 1 | 4 | 297.2 ±9.33 |
| | | 2 (excluded) | 789 | 322 | 3,903 | 5,432 | 7 | 7 | 16 | 353.0 ±54.89 |
| | | 3 | 420 | 296 | 665 | 5,484 | 1 | 1 | 5 | 302.5 ±11.61 |
| `BinaryRestore` | `Cooldown30s` | 1 | 302 | 293 | 355 | 375 | 0 | 0 | 0 | 295.6 ±9.43 |
| `BinaryRestore` | `NoDiskFlush` | 1 | 166 | 158 | 216 | 232 | 0 | 0 | 0 | 158.1 ±3.20 |
| `BinaryRestore` | `LazyWrite` | 1 | 235 | 244 | 316 | 506 | 0 | 0 | 0 | 230.2 ±28.78 |
| `BinaryRestore` | `WriteThrough` | 1 | 293 | 280 | 353 | 459 | 0 | 0 | 0 | 288.6 ±12.17 |

Every case allocated 3.9 to 4.1 MB per write. The JSON cases' 4.03 MB include the benchmark's `TimedWriteStream` around the decoder's file, so they don't compare with `JsonDecoderBenchmarks`' allocations. `summary.md` counts stalls its own way (more than twice the case's 25th percentile, over all 82 logged iterations but the jitting one), so its counts differ from these: in a case that ran mostly in the slow state, the 25th percentile is the slow state, and only the multi-second stalls count.

### Where a stall spends its time

Over the iterations above 1 s in each step (medians):

| Step | Iterations > 1 s | Share in the flush | Writes > 1 s | Disk write latency (ms) | Defender CPU (s) | Defender CPU per second of the stall (s) | CPU clock (% of nominal) |
|---|---:|---:|---:|---:|---:|---:|---:|
| 1 | 43 | 95 % | 1 | 11.88 | 0.59 | 0.11 | 160 |
| 2 (excluded) | 12 | 95 % | 0 | 11.40 | 0.54 | 0.12 | 167 |
| 3 | 66 | 94 % | 2 | 9.38 | 0.19 | 0.06 | 162 |

These are the 60 measured iterations of each case, as in the table above; the iterations under 1 s had a disk write latency of 0.25 to 0.28 ms and a CPU clock of 205 to 215 %. Defender's engine used 5.9 to 7.5 s of CPU in every 60 s idle pause but the three disturbed ones, about 0.11 s per second: during a stall it ran at that background rate in every step, in the excluded folder too.

### Defender: step 2 against steps 1 and 3

Iterations above 1 s, of 60:

| Source | Mode | Step 1 | Step 2 (excluded) | Step 3 |
|---|---|---:|---:|---:|
| `JsonDecode` | `Package` | 2 | 0 | 19 |
| `JsonDecode` | `KeepFiles` | 15 | 2 | 13 |
| `JsonDecode` | `Cooldown5s` | 6 | 0 | 5 |
| `BinaryRestore` | `Package` | 6 | 3 | 13 |
| `BinaryRestore` | `KeepFiles` | 9 | 0 (all 60 in the slow state; two warm-up stalls of 4.5 and 4.1 s in the second launch) | 15 |
| `BinaryRestore` | `Cooldown5s` | 1 | 7 | 1 |

| Iterations | Step 1 | Step 2 (excluded) | Step 3 |
|---|---:|---:|---:|
| above 1 s, the 6 cases together (of 360) | 39 | 12 | 66 |
| above 2 s, the 6 cases together | 34 | 11 | 43 |
| above 1 s, the restore's 3 cases | 16 | 10 | 29 |

Step 2 had fewer iterations above 1 s than both other steps in 5 of the 6 cases; `BinaryRestore` `Cooldown5s` had more (7 against 1 and 1). The JSON decode's BenchmarkDotNet means in step 2 (341.9 ±7.78, 466.7 ±80.01, 333.5 ±4.50 ms) are below step 3's (668.4 ±150.38, 594.6 ±86.47, 424.3 ±100.21 ms), but only `Package`'s intervals don't overlap.

That leans towards Defender adding stalls, and doesn't settle it:

- It is one night, and 5 of 6 cases in one direction is a weak sign test.
- Steps 1 and 3 ran the same cases in the same folder and still differ by 1.7× (39 against 66 above 1 s), in both directions case by case (below).
- `BinaryRestore` `KeepFiles` in step 2 didn't stall because it ran all 60 iterations in the slow state (median 673 ms, against 649 and 362 ms in steps 1 and 3), not because it ran fast.
- The order wasn't controlled: step 2 started right after step 1's last case, `BinaryRestore` `Cooldown30s`, whose 30 s pauses left the disk mostly idle for 42 minutes. Step 3 followed step 2's writes. Within each step the JSON cases ran first and the restore second.

### Repeatability: step 1 against step 3

Steps 1 and 3 ran the same 6 cases in the same folder, about 2½ hours apart. The stall counts differ by up to a factor of ten (`JsonDecode` `Package`: 2 against 19) and the means by up to 95 % (`BinaryRestore` `Package`: 703 against 1,369 ms), while the BenchmarkDotNet intervals overlap in all 6 cases. The medians agree within 11 % in 3 cases and differ by up to 1.8× in the other 3 (`JsonDecode` `KeepFiles`: 383 against 699 ms), depending on how long a case sat in the slow state. Step 1 had more stalls than step 3 in 2 cases, fewer in 3 and the same in 1.

## What it means for the benchmarks

- An excluded work folder doesn't remove the stalls, so it isn't the fix #548 asked about; the maintainer can remove the exclusion.
- A write case's mean varies with how many stalls a run catches and whether BenchmarkDotNet removes them as outliers: compare the median (the tables and `compare.py` do since #548's first commit), and read the stall counts in the logs rather than the mean.
- Even the median moves with the slow state (about 300 against about 670 ms per write), so a change to a write path smaller than that can't be told from a single run on this machine. A 30 s cooldown removed the restore's stalls (0 of 60) but not the JSON decode's (4 of 60, up to 5.7 s), so it isn't a reliable fix either, and it costs 42 minutes per case (84 writes × 30 s).

## Caveats

- One machine, one disk, one night. If the drive's write cache is the cause (the hypothesis above), a disk that keeps its write speed beyond its cache may not stall at all; #618 is to find out.
- `WriteThrough`, `LazyWrite`, `NoDiskFlush` and `Cooldown30s` ran in step 1 only, once each. That `WriteThrough` didn't stall while writing the same bytes is one run's result, not a measured fix.
- The exclusion was recorded the evening before; no elevated check ran during the night. The background Defender CPU was the same in all three steps, which says nothing either way.
- The launches after the three disturbed idle pauses (Environment) stalled, and so did undisturbed ones: they hold 5 of the 6 iterations above 1 s of step 1's `JsonDecode` `Cooldown5s`, 2 of 4 of its `Cooldown30s` and 6 of 13 of step 3's `JsonDecode` `KeepFiles`. Step 2 had no disturbed pause.
- Outside the measured iterations: `NoDiskFlush`'s first launch had one warm-up of 1,214 ms, 1,004 ms of it in the writes, with no flush (0.2 ms), the dirty cache growing from 238 to 306 MB and 72 MB written to the disk at 0.3 ms latency: a stall in the writes, not in a flush. `summary.md` lists 4 `LazyWrite` stalls up to 506 ms: three warm-ups at the first launch's start (367 to 416 ms, 187 to 240 ms of them in the check before the close) and one measured iteration (506 ms, 431 ms in the writes, with 1.5 GB of dirty cache). None of them is above 1 s.
- PowerShell printed "Nie można przetworzyć kodu XML ze strumienia „Error”…" once per launch: it came from the benchmark's PowerShell probe (the Defender check), whose error stream the night's PowerShell couldn't parse as CLIXML. `bba5332`, after the night, turns the probe's progress off and keeps its error stream off the console unless it fails. Every step exited with 0, and every case has its 60 measurements and its logs.
