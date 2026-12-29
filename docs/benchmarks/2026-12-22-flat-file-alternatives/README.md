# 2026-12-22: flat-file alternatives (Memory, Speed and Balanced profiles)

The run behind [#464](https://github.com/milten89/OpenUrzednik.NET/issues/464): for each step of the flat-file workflow, other implementations against the current one (or the straightforward one, where #322 hasn't written the code yet), on both axes, and a proposed composition of the three profiles. The benchmark project and its commands are described in [`benchmarks/README.md`](../../../benchmarks/README.md); the prototypes are in [`benchmarks/OpenUrzednik.Benchmarks/Alternatives/`](../../../benchmarks/OpenUrzednik.Benchmarks/Alternatives/).

The spike measures only. The maintainer accepted the profiles and every winner on 23.12.2026: ADR-0027's **Performance profiles** records the decision, and each winner has its own issue ([Ranked winners](#ranked-winners)).

## Environment

- Machine: AMD Ryzen AI 9 HX 370 (Zen 5: AVX2 and AVX-512), 12 cores, 24 logical processors.
- Windows 11 (10.0.26300.10253), .NET SDK 11.0.101. Runtimes: .NET 10.0.16, .NET 8.0.34, .NET 11.0.1, .NET Framework 4.8 (4.8.10011.0) for the `net472` job.
- Linux: Ubuntu 26.04.1 LTS under WSL 2 on the same machine (24 logical processors, 15 GB RAM, cgroup v2), .NET 10.0.16 and .NET 8.0.34, for the scenarios only.
- Data: the real day 2026-12-14, as in the [#362 run](../2026-12-14-flat-file-storage/README.md): `20261214.7z` (249.7 MB), 3,349,272 active and 349,067 exempt hashes, 1,510 masks, 5,000 rounds; the JSON 503.0 MB, the binary day file 237.3 MB. The data set stays in the local cache and isn't committed.
- Code: branch `feature/464-flat-file-alternatives` on `develop` at `6736d15`, with #464's prototypes. Before the runs, `verify --alternatives` passed with nothing skipped on .NET 10 (real and synthetic day), .NET 8 and .NET Framework (synthetic day): every prototype gives the package's bytes, hits and misses, and the hash chains match the ministry's 17 test pairs.
- Later code: since #507 the archive prototypes (`Alternatives/Archive/ArchiveRefresh.cs` and `ChunkPipeline.cs`) and the local file server of the download benchmark read and write through the `Memory<byte>` overloads of `Stream.ReadAsync` and `WriteAsync` (CA1835, CA1844) instead of the `byte[]` ones. A new run of the archive benchmarks isn't directly comparable with the numbers of 22.12.2026. The JSON scanner prototype (`ScannerDayDecoder`) still copies a captured value with the synchronous `MemoryStream.Write`, as in these runs.

## Files

- BenchmarkDotNet's exports for the 11 classes: `OpenUrzednik.Benchmarks.Alternatives.<Step>.<Class>-report-github.md` and `-report-full-compressed.json`.
- `scenario-profiles-windows-<runtime>.md`: peak memory of each profile's store and refresh, each in its own process.
- `scenario-profiles-capped-windows-<runtime>.md`, `scenario-profiles-linux-<runtime>.md`: the same under memory caps of 64, 128 and 256 MiB (the Linux .NET 8 file has the uncapped table only, see [Memory cap](#memory-cap)).
- `scenario-checks-<os>-<runtime>.md`: checks per second per profile, one at a time and with every core busy, uncapped and under the caps. `scenario-checks-windows-net10.0.md` is a clean uncapped rerun; `scenario-checks-capped-windows-net10.0.md` is the capped run, whose uncapped block was disturbed (its ratios are against that block).
- `scenario-cold-<os>-<runtime>.md`: lookups with a cold page cache (Linux drops it; Windows has no drop, so its rows are "as found" after other work), and on Linux restore and validation cold.

## Commands

From `benchmarks/`, with the .NET 11 SDK (`benchmarks/global.json`). The data set was prepared for the #362 run.

```bash
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- verify --alternatives --data real

# Run 1 (20.12.2026 22:25 to 21.12.2026 02:16, 335 cases)
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- run --data real --job medium \
  --runtimes net10.0 net11.0 net8.0 net472 --exporters json markdown \
  --filter '*HashChainAlternatives*' '*MaskCandidateAlternatives*' '*LookupAlternatives*' '*HashCompareAlternatives*' '*ProfileLookupAlternatives*'

# Run 2 (21.12.2026 02:16 to 22.12.2026 00:03, 184 cases; ArchiveChecksumAlternatives matches the second filter)
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- run --data real --job medium \
  --runtimes net10.0 net11.0 net8.0 net472 --exporters json markdown \
  --filter '*JsonDecodeAlternatives*' '*ChecksumAlternatives*' '*WriterAlternatives*' '*SevenZipAlternatives*' '*ProfileRefreshAlternatives*'

# Peak memory per profile (22.12.2026)
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- scenario profiles --data real > scenario-profiles-windows-net10.0.md
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net8.0 -- scenario profiles --data real > scenario-profiles-windows-net8.0.md
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net472 -- scenario profiles --data real > scenario-profiles-windows-net472.md

# Checks, caps and cold cache (22.12.2026), each with -f net10.0, net8.0 and net472 on Windows
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- scenario checks --data real --cap 64,128,256 > scenario-checks-capped-windows-net10.0.md
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- scenario checks --data real > scenario-checks-windows-net10.0.md
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- scenario profiles --data real --cap 64,128,256 > scenario-profiles-capped-windows-net10.0.md
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- scenario cold --data real > scenario-cold-windows-net10.0.md

# Linux (.NET 10 and .NET 8)
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- scenario checks --data real --cap 64,128,256 > scenario-checks-linux-net10.0.md
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- scenario profiles --data real --drop-caches --cap 64,128,256 > scenario-profiles-linux-net10.0.md
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- scenario cold --data real --drop-caches > scenario-cold-linux-net10.0.md
```

`--job medium` is 2 launches of 15 iterations after 10 warm-ups. Every case ran; none failed. Cases a runtime or CPU can't run are filtered out, not failed (`[RunsOn]`): `TryHashData`, the SIMD hex, multi-buffer SHA-512, the vector comparers and `PreallocationSize` are .NET only, and the .NET Framework providers run on .NET Framework only.

Times are means. BenchmarkDotNet reports the 95th percentile, so the tables give p95 where the issue asked for p99. "Alloc" is BenchmarkDotNet's allocated bytes per operation; peak working set and commit come from the scenario.

## Not covered by this run

- **Peak memory per step.** The scenario measures each profile's store and whole refresh; the steps inside a refresh have BenchmarkDotNet's allocated bytes only.
- **BenchmarkDotNet on Linux.** WSL 2 ran the scenarios only (checks, caps, cold); the per-step tables are Windows.
- **Linux .NET 8 under the caps.** Stopped by hand after the uncapped table: the kernel's page cache decides the capped rows whatever the runtime, and .NET 10 has them.
- **A cold cache on Windows.** Windows has no page-cache drop; its cold rows are "as found" after other work, and only Linux measures restore and validation cold.
- **The prefetching store cold.** The cold scenario has no row for `SpeedMappedPrefetch`.
- **.NET Framework baseline with every core busy.** With 24 workers, no baseline check finished inside the scenario's 10 s window (one alone takes 267 ms), so the row has no number.

## Summary

- **A check is the hash chains.** One account in the busiest bank costs 24 chains of 5,000 SHA-512 rounds: 61 ms today (.NET 10), 3.6 to 10 ms with the winners. Its 24 lookups take 4 to 9 µs in a mapped day and 131 µs with `RandomAccess` reads: at most 4 % of the check. That's why the lookup's format changes aren't worth their memory, and why the Memory profile can drop the mapping.
- **A refresh is LZMA.** SharpCompress 0.50.12 spends 10.9 of 12.2 s decoding (7-Zip's own decoder: 2.8 s). Everything else in the refresh together saves 6 to 9 % on .NET 10, 13 to 17 % on .NET 8 and 20 to 30 % on .NET Framework, and only by running the steps on their own threads. The real gain is upstream (SharpCompress's fast decoder, see [Refresh](#7z-to-day-file-refresh)).
- **Most winners win on both axes,** so most steps need no switch: the hash chain, the JSON decoder, the writer, the lookup search, the comparers. The profiles differ in three places only: the lookup store (Memory), threads for the mask candidates and the refresh (Speed), and the validator's second thread.
- **Spreading a check over the cores lowers its latency and costs throughput.** Measured end to end (.NET 10, Windows), the Speed profile answers one check in 3.8 ms against 10.2 ms, but with every core busy it does 667 checks/s against 853 to 860 for Memory and Balanced. Today's code does 58.
- **The checks fit in 64 MiB; a refresh doesn't.** Every profile's checks run under a 64 MiB cap on Windows and Linux at 0.76 to 1.07 times their uncapped rate (Windows .NET 10 against the clean rerun). Every refresh peaks at 106 to 150 MB and fails at 64 MiB; at 128 MiB all of them pass. On Linux the mapped day file's page cache counts against the cap, so a cap below the file's 237 MB makes every store read from disk ([Memory cap](#memory-cap)).

## Per step

"Dominated" marks an option another one beats on both time and memory, on that runtime. Ratios are against the step's baseline on .NET 10.

### Hash chain

One chain, `HashChainAlternatives`.

| Option | .NET 10 | .NET 8 | .NET 11 | .NET Framework | Alloc (.NET 10 / Framework) | |
|---|---:|---:|---:|---:|---:|---|
| Baseline: `SHA512.HashData` + `Convert.ToHexString` + lowercase | 2.575 ms | 2.652 ms | 2.429 ms | 11.454 ms | 4.0 MB / 10.2 MB | dominated |
| `TryHashData` + BCL UTF-8 hex | 2.082 ms | – | 2.117 ms | – | 0 | dominated |
| `TryHashData` + SIMD hex | 2.122 ms | 2.060 ms | 2.054 ms | – | 0 | dominated |
| Reused `SHA512` (`Create`) | 2.030 ms | 2.012 ms | 1.993 ms | 4.941 ms | 0.9 MB / 2.5 MB | dominated |
| .NET Framework CNG, reused | – | – | – | 4.613 ms | – / 2.0 MB | dominated |
| .NET Framework `SHA512Managed`, reused | – | – | – | 4.993 ms | – / 2.5 MB | dominated |
| **Reused `IncrementalHash`** | **1.794 ms** | **1.768 ms** | **1.792 ms** | 5.447 ms | 136 B / 1.2 MB | best on .NET |
| **Fused managed SHA-512** (never leaves the 128-byte block) | 1.815 ms | 1.859 ms | 1.819 ms | **2.165 ms** | 0 / 0 | best on .NET Framework |

p95 stays within 10 % of the mean for every row. One implementation per target wins on both axes: **no switch**. On .NET, `IncrementalHash` and the fused SHA-512 are a tie; `IncrementalHash` is far less code. On .NET Framework the fused managed SHA-512 is 5.3 times the baseline and 2.1 times CNG, the best provider.

### Mask candidates

The 24 chains of an account in the busiest bank (23 masks), `MaskCandidateAlternatives`.

| Option | Threads | .NET 10 | .NET 8 | .NET 11 | .NET Framework | Alloc (.NET 10) | |
|---|---|---:|---:|---:|---:|---:|---|
| Baseline, one by one | 1 | 60.95 ms | 63.85 ms | 60.90 ms | 267.30 ms | 96.0 MB | dominated |
| `TryHashData`, one by one | 1 | 49.75 ms | 49.74 ms | 49.90 ms | – | 0 | dominated |
| Fused SHA-512, one by one | 1 | 43.18 ms | 43.95 ms | 43.44 ms | **52.45 ms** | 0 | best one-thread option on .NET Framework |
| Multi-buffer AVX2 (4 lanes) | 1 | 15.19 ms | 16.57 ms | 15.23 ms | – | 0 | best one-thread option without AVX-512 |
| **Multi-buffer AVX-512 (8 lanes)** | 1 | **10.26 ms** | **10.94 ms** | **10.24 ms** | – | 0 | best one-thread option |
| Exact hash, then the candidates (AVX-512) | 1 | 12.12 ms | 12.77 ms | 12.07 ms | – | 0 | dominated |
| `TryHashData`, `Parallel.For` | all | 11.91 ms | 11.87 ms | 12.51 ms | – | 7 KB | dominated |
| Fused SHA-512, `Parallel.For` | all | 5.62 ms | 5.72 ms | 5.58 ms | **7.65 ms** | 7 KB | best on .NET Framework |
| **Multi-buffer AVX2, in parallel** | all | **3.60 ms** | **3.93 ms** | **3.46 ms** | – | 3 KB | lowest latency |
| Multi-buffer AVX-512, in parallel | all | 4.92 ms | 5.44 ms | 4.78 ms | – | 2 KB | dominated |

The axis here is threads, not memory: nothing but the baseline allocates. On one thread, AVX-512 multi-buffer does six times the baseline's work per core (AVX2: four times), which is what millions of checks a day need; spreading one check over every core gives the lowest latency but fewer checks per second on a busy server ([Checks per profile](#checks-per-profile)). Multi-buffer SHA-512 runs on .NET 8 and later only (`Vector256`/`Vector512`); the fused scalar code is the fallback on CPUs without AVX2 and on .NET Framework.

### Lookup in the day file

One warm lookup in the mapped `day.bin`, `LookupAlternatives`, in ns. The candidates' row is 24 misses.

| Option | Extra memory | Active hit | Exempt hit | Miss | 24 candidates | .NET Framework, 24 candidates | |
|---|---:|---:|---:|---:|---:|---:|---|
| Baseline: 64K index, binary search with `SequenceCompareTo` | 0 | 229 | 336 | 357 | 9,036 | 14,015 | dominated |
| First 8 bytes compared first | 0 | 178 | 341 | 227 | 5,548 | 12,265 | dominated |
| Branchless, on the first 8 bytes | 0 | 191 | 233 | 230 | 5,603 | 12,961 | dominated |
| **Interpolation inside the bucket** | **0** | **144** | **188** | **178** | **4,317** | **9,593** | best without a format change |
| Interpolation over the whole list, no index | −512 KiB | 278 | 461 | 425 | 10,479 | 21,373 | slower than the baseline |
| 64K index copied into memory | +512 KiB | 177 | 231 | 228 | 5,645 | 11,719 | dominated |
| 20-bit index (format change) | +8 MiB | 95 | 128 | 112 | 2,685 | 5,660 | |
| 24-bit index (format change) | +128 MiB | 51 | 77 | 36 | 882 | 2,836 | fastest |
| Eytzinger layout (format change) | +237 MB file | 344 | 608 | 612 | 14,914 | 20,643 | slower than the baseline |

.NET 10 unless the column says otherwise; .NET 8 and .NET 11 rank the same, and so does .NET Framework, about 1.5 times slower. Nothing allocates.

Interpolation inside the bucket cuts the baseline's time by 37 to 52 % at no cost: **no switch**. The format changes buy 1.6 µs (20-bit) to 3.4 µs (24-bit) per check, against a check of 3.6 to 61 ms (mask candidates, above): 0.05 % at best, for 8 or 128 MiB. Not worth a format change. Eytzinger and the whole-list interpolation lose outright.

### Hash compare and sort check

`HashCompareAlternatives`, .NET 10 (ns per call; the sort check over the whole active list in ms).

| Operation | Baseline (the struct) | `SequenceCompareTo`/`SequenceEqual` | 8 × `ulong` | `Vector256` |
|---|---:|---:|---:|---:|
| Order of neighbours | **0.66** | 1.97 | 1.09 | 1.09 |
| Order of equal hashes | 1.05 | 1.66 | 4.51 | **0.74** |
| Equality | 1.05 | **0.94** | – | 1.00 |
| Sort check, 3.3 M hashes | 8.99 ms | 8.59 ms | **5.31 ms** | 5.50 ms |

The struct's `CompareTo` stays the best order for neighbours, the case a search and a sort mostly meet. The sort check on `ulong`s saves 3.7 ms (.NET Framework: 20 ms) per validation. Neither changes memory. Small, and **no switch**.

### JSON to binary day file

`JsonDecodeAlternatives`: the 503 MB JSON to `day.bin`.

| Option | .NET 10 | .NET 8 | .NET 11 | .NET Framework | Alloc (.NET 10 / Framework) | |
|---|---:|---:|---:|---:|---:|---|
| Baseline: `JsonDayDecoder`, 64 KiB | 472 ms | 1,771 ms | 523 ms | 3,095 ms | 4.4 MB / 13.6 MB | dominated |
| `JsonDayDecoder`, 256 KiB | 335 ms | 1,597 ms | 378 ms | 2,622 ms | 2.3 MB / 4.6 MB | dominated |
| Scanner + the package's hex | 315 ms | 1,621 ms | 344 ms | 2,435 ms | 2.1 MB / 4.1 MB | dominated |
| Scanner + table hex | 423 ms | 460 ms | 434 ms | **915 ms** | 2.1 MB / 4.1 MB | best on .NET Framework |
| **Scanner + SIMD hex** | **307 ms** | **338 ms** | **326 ms** | – | 2.1 MB | best on .NET |

One hash's 128 hex digits: the package decodes them in 8.2 ns on .NET 10 (the BCL), but in 324 ns on .NET 8 and 482 ns on .NET Framework (the package's polyfill). The SIMD decoder takes 5.3 ns (.NET 8: 8.7 ns), the table 37 ns (.NET Framework: 97 ns). So on .NET 8 and .NET Framework most of the gain should come from the hex decoder alone, a faster polyfill (inferred: `JsonDayDecoder` with the faster hex wasn't measured as such). The scanner wins on both axes: **no switch**.

### Binary day writer

`WriterAlternatives`: the day file from memory in the decoder's batches.

| Option | .NET 10 | .NET 8 | .NET 11 | .NET Framework | Alloc (.NET 10) | |
|---|---:|---:|---:|---:|---:|---|
| Baseline: `BinaryDayWriter` | 227 ms | 253 ms | 232 ms | 443 ms | 1.2 MB | |
| **1 MiB blocks at aligned offsets** | **176 ms** | **183 ms** | 177 ms | 242 ms | 1.9 MB | best |
| 4 MiB blocks | 190 ms | 191 ms | 176 ms | **235 ms** | 4.8 MB | |
| 1 MiB, `PreallocationSize` + `RandomAccess` | 178 ms | 185 ms | **173 ms** | – | 1.9 MB | |
| Write-through, 1 MiB / 4 MiB | 1,161 / 1,391 ms | 525 / 304 ms | 481 / 290 ms | 424 / 1,418 ms | 1.9 / 4.8 MB | dominated |

The 1 MiB blocks save 22 % (.NET Framework: 45 %) for 0.7 MB, which is lost in the refresh's 115 MB peak: **no switch**. Write-through is slower everywhere, and so noisy (p95 up to 5.6 s, error wider than the mean) that only its rank is reliable.

### Day file checksum and validator

`ChecksumAlternatives`: the binary day file's full check (`Validate`) and each half alone (`Part`).

| Option | .NET 10 | .NET 8 | .NET 11 | .NET Framework | Alloc (.NET 10) | |
|---|---:|---:|---:|---:|---:|---|
| Baseline: `BinaryDayValidator` (SHA-256) | 142 ms | 141 ms | 140 ms | 171 ms | 1.1 MB | |
| SHA-256, one pass | 135 ms | 133 ms | 133 ms | 161 ms | 2.8 MB | |
| **SHA-256, checks on a second thread** | **99 ms** | **99 ms** | **99 ms** | **103 ms** | 2.9 MB | best without a dependency |
| SHA-512, one pass / two threads | 311 / 286 ms | 313 / 283 ms | 312 / 294 ms | 345 / 286 ms | 2.8 MB | dominated |
| XXH128, one pass (`System.IO.Hashing`) | 46 ms | 44 ms | 41 ms | 94 ms | 2.8 MB | needs a package |
| XXH128, two threads | 32 ms | 31 ms | 31 ms | 69 ms | 2.9 MB | fastest, needs a package |
| Parts: SHA-256 / SHA-512 / XXH128 / checks only | 123 / 302 / 33 / 42 ms | | | 127 / 308 / 60 / 72 ms | | |

SHA-512 loses everywhere. The second thread saves 43 ms per validation (.NET Framework: 68 ms) for 1.7 MB and a thread: a Balanced and Speed option. XXH128 saves another 67 ms (.NET Framework: 34 ms) but needs `System.IO.Hashing`; the maintainer approved it for the measured gain (ADR-0027, #486).

### Archive checksum

`ArchiveChecksumAlternatives`: the `.7z` to a day file, by where the JSON's SHA-512 runs.

| Option | .NET 10 | .NET 8 | .NET Framework | Alloc (.NET 10) |
|---|---:|---:|---:|---:|
| Baseline: the package (inline) | 12.13 s | 13.93 s | 18.99 s | 50.6 MB |
| Inline, prototype | 12.27 s | 13.92 s | 19.18 s | 60.4 MB |
| Separate pass over the extracted JSON | 12.47 s | 14.34 s | 18.58 s | 6.6 MB, and a 503 MB file |
| Pipelined, SHA-512 inline | 11.39 s | 12.82 s | 15.65 s | 77.0 MB |
| Pipelined, SHA-512 on its own thread | 11.33 s | 14.33 s | 15.52 s | 77.1 MB |
| Pipelined, no checksum (the floor) | 11.12 s | 11.68 s | 14.90 s | 77.0 MB |

The checksum costs at most 0.3 s of a 12 s refresh wherever it runs. The separate pass trades 44 MB of allocations for a 503 MB file on disk. The inline hash stays; only the pipeline moves the time.

### 7z to day file (refresh)

`SevenZipAlternatives`: the LZMA2 decode alone, then the whole `.7z` to a day file.

| Option | .NET 10 | .NET 8 | .NET 11 | .NET Framework | Alloc (.NET 10) |
|---|---:|---:|---:|---:|---:|
| LZMA2: SharpCompress archive API, sync | 10.94 s | 11.24 s | 10.92 s | 14.51 s | 1.3 MB |
| LZMA2: SharpCompress `LzmaStream` over the packed stream | 10.99 s | 11.71 s | 10.98 s | 14.40 s | 1.2 MB |
| LZMA2: archive API, async | 37.24 s | 47.49 s | 36.99 s | 212.54 s | 52.1 MB |
| LZMA2: 7-Zip (`7z e -so`, reference only) | 2.84 s | 2.84 s | 2.87 s | 2.85 s | 1.2 MB |
| Refresh: baseline (the package) | 12.19 s | 14.04 s | 12.13 s | 18.99 s | 64.6 MB |
| Refresh: pipelined, archive API | **11.20 s** | **11.79 s** | 11.44 s | 15.34 s | 45.0 MB |
| Refresh: pipelined, raw LZMA2, scanner, write-behind | 11.42 s | 11.90 s | **11.35 s** | **15.05 s** | 58.0 MB |
| Refresh: 7-Zip (reference only) | 3.82 s | 4.66 s | 3.86 s | 6.79 s | 7.6 MB |

SharpCompress 0.50.12's decoder reads a byte at a time through virtual calls, and its async path a byte at a time through `ReadAsync`: 3.4 times slower on .NET 10 and 15 times on .NET Framework. The package uses the sync decoder. No managed decoder in the benchmark beats it; the fast one is in SharpCompress's 0.51 betas ([adaptive LZMA decoder, PR #1399](https://github.com/adamhathcock/sharpcompress/pull/1399)), which so far target .NET 10 and .NET Framework 4.8 only. The maintainer's decision of 21.12.2026: that work goes upstream, no decoder of our own.

### Store per profile

Warm lookups, `ProfileLookupAlternatives` (ns, .NET 10), and the scenario's one-process numbers (`scenario profiles`, .NET 10; the process also holds 38.6 MB of known hashes to look up, the same in every row).

| Store | Active hit | Miss | 24 candidates | Open ms | Lookups/s, one thread | Peak working set MB | Private MB |
|---|---:|---:|---:|---:|---:|---:|---:|
| Baseline: mapped, binary search | 232 | 378 | 8,728 | 6.6 | 1,288,929 | 304.7 | 49.4 |
| Memory: `RandomAccess` reads, 512 KiB index in memory | 2,937 | 5,426 | 130,873 | 7.2 | 192,738 | **72.9** | 50.5 |
| **Balanced: mapped, interpolation** | **147** | **185** | **4,354** | **3.8** | 2,268,401 | 302.5 | 49.3 |
| Balanced with #461's hint | 144 | 185 | 4,463 | 3.9 | 2,239,775 | 302.5 | 49.3 |
| Speed: mapped, prefetched, index in memory | 174 | 235 | 5,509 | 61.2 | 2,388,446 | 308.0 | 49.9 |
| Speed: managed arrays | 198 | 247 | 5,754 | 342.8 | 1,936,115 | 312.0 | 291.4 |

.NET 8 gives the same picture (`scenario-profiles-windows-net8.0.md`). On .NET Framework the managed arrays look up 19 % more per second than the mapping (2.58 M against 2.17 M), for 220 MB more private memory; every other rank holds. The mapped stores' working set is the day file's pages: shared between processes and given back under memory pressure, so their private memory is the same as `RandomAccess`'s. The managed arrays add 240 MB of private memory, and their speed against the mapping depends on the measurement: slower in BenchmarkDotNet (the table above), 15 % fewer lookups per second in this scenario run, but 25 % more in the uncapped block of the capped Windows run and 31 % more on Linux ([Memory cap](#memory-cap)). So they aren't dominated on both axes, but no gain in time holds from run to run, while the memory cost does, and they run out of memory under every cap: **rejected** (revised in #445 on 29.12.2026; this report first called them dominated). The prefetch costs 57 ms at open and wins nothing warm; it can only pay off cold (not measured). The hint changes nothing warm on Windows; cold, and on Linux, see [Cold cache](#cold-cache). `RandomAccess` costs 130 µs per 24 candidates, 1 to 4 % of a check, for a working set four times smaller.

### Refresh per profile

`ProfileRefreshAlternatives` and `scenario profiles` (each refresh alone in a fresh process).

| Profile | .NET 10 | .NET 8 | .NET 11 | .NET Framework | Peak working set MB (.NET 10 / .NET 8 / Framework) | Peak commit MB (.NET 10) |
|---|---:|---:|---:|---:|---:|---:|
| Balanced (the package) | 12.04 s | 14.04 s | 12.20 s | 20.64 s | 114.7 / 114.3 / 106.2 | 88.4 |
| Memory (16 KiB buffers) | 12.71 s | 14.61 s | 12.49 s | 20.72 s | 117.7 / 118.1 / 107.4 | 91.6 |
| **Speed (pipelined)** | **11.28 s** | **12.17 s** | **11.35 s** | **14.46 s** | 126.9 / 125.4 / 118.7 | 104.4 |

The scenario's single refresh per profile agrees on the order (.NET Framework, cold start: Balanced 32.8 s, Memory 39.7 s, Speed 19.8 s). The small buffers save no memory: the peak is SharpCompress's LZMA dictionary and the runtime, not the buffers. The Memory refresh is **dominated** by Balanced. Speed saves 6 % on .NET 10, 13 % on .NET 8 and 30 % on .NET Framework for about 12 MB of peak and three more threads. BenchmarkDotNet's allocated bytes for these second-long operations swing from run to run (Balanced: 4.9 to 73 MB for the same code), so the peak columns are the ones to read.

### Checks per profile

`scenario checks`: whole checks (24 chains and 24 lookups) of made-up accounts in the busiest bank, for 10 s after 1 s of warm-up. "One at a time" is one worker, so its mean is one check's latency; "every core busy" is 24 workers, each with its own store. Memory and Balanced run the multi-buffer chains on one thread (AVX-512), Speed spreads them over the cores (AVX2); on .NET Framework the fused SHA-512 replaces both.

| Profile | Windows .NET 10 | Windows .NET 8 | Windows .NET Framework | Linux .NET 10 | Linux .NET 8 |
|---|---:|---:|---:|---:|---:|
| Today (baselines), one at a time | 15.2/s (65.6 ms) | 16.2/s (61.4 ms) | 3.7/s (267 ms) | 14.8/s (67.4 ms) | 12.3/s (81.5 ms) |
| Memory, one at a time | 98.3/s (10.2 ms) | 92.5/s (10.8 ms) | 19.5/s (51.2 ms) | 95.7/s (10.5 ms) | 89.3/s (11.2 ms) |
| Balanced, one at a time | 96.3/s (10.4 ms) | 93.3/s (10.7 ms) | 18.6/s (53.5 ms) | 95.5/s (10.5 ms) | 89.7/s (11.2 ms) |
| **Speed, one at a time** | **262/s (3.8 ms)** | **216/s (4.6 ms)** | **118/s (8.5 ms)** | **220/s (4.6 ms)** | **203/s (4.9 ms)** |
| Today, every core busy | 58/s | 60/s | – | 39/s | 32/s |
| **Memory, every core busy** | **860/s** | 726/s | **142/s** | **810/s** | **708/s** |
| **Balanced, every core busy** | **853/s** | **736/s** | 141/s | **800/s** | **704/s** |
| Speed, every core busy | 667/s | 588/s | 142/s | 605/s | 567/s |

The Speed profile cuts one check's latency 2.3 to 2.7 times on .NET (6 times on .NET Framework), but with every core busy it does 20 to 25 % fewer checks per second than Memory or Balanced on .NET, and the same on .NET Framework. Its parallel chains use AVX2's four lanes instead of AVX-512's eight, and the work is split and joined per check. A server that runs many checks at once is better off with Balanced; Speed is for an app that waits on one check at a time. Memory and Balanced tie: the lookups are under 1 % of a check either way. Against today's code, Memory and Balanced do 5 to 7 times as many checks one at a time, and 12 to 22 times as many with every core busy. With 24 workers the whole process peaks at 67 MB of working set with Memory and 224 MB with Balanced (Windows, .NET 10), most of the difference being the day file's shared pages.

### Memory cap

`scenario checks` and `scenario profiles` with `--cap 64,128,256`: each child runs under a memory limit. On Windows that's a Job Object that limits commit (`JOB_OBJECT_LIMIT_PROCESS_MEMORY`) plus a hard working-set maximum set on the child (`SetProcessWorkingSetSizeEx`; the job's own working-set limit needs a privilege the run didn't hold). On Linux it's a cgroup v2 scope with `MemoryMax` and `MemorySwapMax=0` (`systemd-run --user --scope`). A Linux child that doesn't finish within 30 minutes is killed.

**Checks:** every profile passes at every cap, on every runtime and both systems, at 0.76 to 1.07 times its uncapped checks per second (Windows .NET 10 against the clean rerun, `scenario-checks-windows-net10.0.md`; the capped file's own Result column compares with its disturbed uncapped block). The runs are minutes apart, so a few percent either way is noise. A check needs the runtime, the store's index and a few pages of the day file.

**Stores and refreshes**, lookups per second on one thread (.NET 10):

| Store | Windows: none / 64 / 128 / 256 MiB | Linux: none / 64 / 128 / 256 MiB |
|---|---|---|
| Today: mapped, binary search | 1,623k / 546k / 789k / 1,525k | 1,359k / killed / killed / 28k |
| Memory: `RandomAccess` | 195k / 200k / 198k / 198k | 73k / 3.3k / 4.8k / 30k |
| Balanced: mapped | 2,394k / 701k / 979k / 2,169k | 2,163k / killed / killed / 34k |
| Balanced with #461's hint | 2,316k / 693k / 984k / 2,165k | 64k / 3.3k / 5.9k / 16k |
| Speed: mapped, prefetched | 2,469k / 524k / 851k / 2,289k | 2,494k / killed / killed / 30k |
| Speed: managed arrays | 2,992k / out of memory at every cap | 2,826k / out of memory at every cap |
| Refresh, every profile | passes at 128 and 256 MiB, out of memory at 64 MiB | the same |

- **Windows** keeps the mapped stores fast under a cap: at 64 MiB the Balanced store still does 3.5 times the lookups of `RandomAccess`. The working-set limit evicts the day file's pages, but a page evicted from a working set stays in RAM on the standby list, so a refault is cheap (the likely reason; the run doesn't measure it). On .NET Framework every child fails at 64 MiB, because the scenario's child holds 38.6 MB of hashes to look up on top of the runtime, so the harness fails there before any store does.
- **Linux** charges the page cache to the cgroup ([cgroup v2, Memory](https://docs.kernel.org/admin-guide/cgroup-v2.html#memory)), so a cap below the day file's 237 MB makes every store read from disk again. The mapped stores without the hint can't finish their lookups at 64 or 128 MiB within 30 minutes; `RandomAccess` and the hinted mapping, which read only the pages they need, finish at 3 to 6 thousand lookups per second. At 256 MiB every store does 16 to 34 thousand: 50 to 80 times below uncapped for the mapped stores, 2.5 times for `RandomAccess`. On Linux, a container limit that can't hold the day file (237 MB) next to the process's own 80 MB costs most of the lookup speed with any store; at 128 MiB or less only `RandomAccess` and the hinted mapping finish, and at 256 MiB every store does about 30 thousand.
- **Managed arrays** fail at every cap: .NET sets the GC heap's hard limit to 75 % of a container's or job's memory limit ([GC settings, heap hard limit percent](https://learn.microsoft.com/dotnet/core/runtime-config/garbage-collector#heap-hard-limit-percent)), and the arrays need 277 MB of managed memory.
- **A refresh** peaks at 106 to 150 MB (Linux the highest), so it needs a limit of 128 MiB or more. Capped at 128 or 256 MiB it took as long as uncapped on Windows, and up to 1.8 times as long on Linux (13 to 24 s).

### Cold cache

`scenario cold`: 1,000 lookups timed one by one right after the store opens. On Linux the page cache is dropped before each row (`--drop-caches`); Windows can't drop it, so its rows are "as found" after other work.

| Store, .NET 10 | Windows, as found: open / first / median / p99 | Linux, cold: open / first / median / p99 |
|---|---|---|
| Memory: `RandomAccess` | 1.1 ms / 12 µs / 7.3 µs / 23 µs | 25 ms / 237 µs / 405 µs / 703 µs |
| Balanced: mapped | 6.1 ms / 8.1 µs / 2.8 µs / 7.1 µs | 5.6 ms / 9.3 ms / 3.2 µs / 7.5 ms |
| Balanced with #461's hint | 0.3 ms / 2.0 µs / 2.5 µs / 4.5 µs | 25 ms / 181 µs / 341 µs / 703 µs |
| Managed arrays | 105 ms / 2.1 µs / 0.7 µs / 1.5 µs | 284 ms / 3.1 µs / 0.8 µs / 1.3 µs |

.NET 8 on Linux gives the same picture (`scenario-cold-linux-net8.0.md`).

- **On Windows** there is no access hint for a mapped view: the "hint" row only touches the indexes and masks at open (`PageHints.Random` does nothing there). It also runs straight after the plain mapped row, on a warmer cache, so its lead in the table is biased by the order and proves nothing.
- **On Linux** the hint turns the kernel's read-ahead off. The first lookup drops from 9.3 ms to 0.18 ms and the worst from 7.5 ms to 0.7 ms, but every lookup that misses the cache reads from disk: the median goes from 3 µs to 341 µs, and a store opened cold does 64 thousand lookups per second instead of 2.2 million until it's warm (`scenario-profiles-linux-net10.0.md`). On Linux the plain mapping suits a server; the hint suits an app that opens the store, runs a handful of checks and exits.
- **Restore and validation, Linux cold (warm):** the validator takes 349 ms (137 ms), a restore from the binary day file 343 ms (208 ms), and a restore from the `.7z` 13.0 s either way.

## Proposed profiles

| Step | Memory | Balanced (default) | Speed | Switch? |
|---|---|---|---|---|
| Hash chain | reused `IncrementalHash` (.NET), fused managed SHA-512 (.NET Framework, netstandard2.0) | same | same | no |
| Mask candidates | one thread: AVX-512 or AVX2 multi-buffer, fused SHA-512 without them | same | multi-buffer across cores (lower latency, fewer checks per second at full load) | threads only |
| Lookup search | interpolation inside the bucket | same | same | no |
| Lookup store | `RandomAccess` reads, no mapping | mapped day file | mapped day file, as Balanced | yes |
| Compare, sort check | struct `CompareTo`; sort check on `ulong`s | same | same | no |
| JSON decode | scanner + SIMD hex (.NET), table hex (.NET Framework) | same | same | no |
| Writer | 1 MiB aligned blocks | same | same | no |
| Validator | XXH128, one pass | XXH128, checks on a second thread | same as Balanced | threads only |
| Archive checksum | inline | inline | inside the pipeline: inline, or on its own thread as the Speed profile measured here (faster on .NET 10 and .NET Framework, slower on .NET 8 in `ArchiveChecksumAlternatives`); #487 picks per target | – |
| Refresh | the package's single stream | same | pipelined: LZMA, scanner, write-behind on their own threads | threads only |

So the Memory profile differs from Balanced only in its store and in using no extra threads; Speed differs from Balanced only in threads. Memory per profile is the store's: about 50 MB private for all three; the working set is 73 MB (Memory) or 300 MB of shared, reclaimable file pages (Balanced, Speed).

#461's hint isn't proposed for any profile: on Linux it trades the median lookup for the first one, which suits only a short-lived app, and Windows has no such hint ([Cold cache](#cold-cache)). Under a container memory limit of 128 MiB or less on Linux, only `RandomAccess` and the hinted mapping finish their lookups, and at 256 MiB every store does about 30 thousand per second ([Memory cap](#memory-cap)); a refresh needs at least 128 MiB with every profile.

### End to end (.NET 10, Windows)

| Profile | Refresh | Refresh peak working set | One check | Checks/s, every core busy | Store working set |
|---|---:|---:|---:|---:|---:|
| Today (baselines) | 12.2 s | 114.7 MB | 65.6 ms | 58 | 304.7 MB |
| Memory | 12.0 s | 114.7 MB | 10.2 ms | 860 | 72.9 MB |
| Balanced | 12.0 s | 114.7 MB | 10.4 ms | 853 | 302.5 MB |
| Speed | 11.3 s | 126.9 MB | 3.8 ms | 667 | 302.5 MB |

The check columns are `scenario checks` ([Checks per profile](#checks-per-profile)): a whole check, chains and lookups, in one process. The writer's and JSON decoder's gains don't show in the refresh column yet: it is the profile benchmark, which runs the package's own decoder for Memory and Balanced.

### How an app picks a profile

One option, `WhiteListFlatFileOptions.Profile`, an enum `Balanced` (default), `Memory` or `Speed`, that sets presets: the store's read method, the threads for the mask candidates, the validator and the refresh. Each preset stays settable on its own. ADR-0027 records it (**Performance profiles**); #479 adds it.

## Ranked winners

| # | Winner | Gain | Cost | Per-target code | Issue |
|---|---|---|---|---|---|
| 1 | Hash chain: `IncrementalHash` (.NET), fused SHA-512 (.NET Framework) | check 30 % (.NET), 5.3× (.NET Framework); allocations 96 MB → 0 per check | ~330 lines of managed SHA-512 for netstandard2.0 | yes | #477 |
| 2 | Mask candidates: multi-buffer SHA-512 | 2.8× (AVX2) to 4.2× (AVX-512) per core over the fused scalar code; 860 against 58 checks/s with every core busy | `Vector256`/`Vector512` code, ~400 lines, `unsafe` | .NET 8+ only | #478 |
| 3 | Hex decode: SIMD (.NET 8), table (.NET Framework) in the polyfill | JSON decode 5.2× on .NET 8, 3.4× on .NET Framework (with the scanner) | ~130 lines | yes | #482 |
| 4 | Lookup: interpolation inside the bucket | 2× per lookup, no memory | ~40 lines, in #322's stores | no | #481 |
| 5 | Lookup store: `RandomAccess` (Memory profile) | working set 305 → 73 MB | ~150 lines, a second read method | no | #480 |
| 6 | Writer: 1 MiB aligned blocks | 22 % (.NET), 45 % (.NET Framework) of the write | ~100 changed lines | `PreallocationSize` .NET only | #484 |
| 7 | JSON: hand-written scanner | 8 % on .NET 10 over #463's 256 KiB buffer; on .NET 8 and .NET Framework most of the gain is the hex decoder | ~470 lines replace `Utf8JsonReader` | no | #483 |
| 8 | Validator: checks on a second thread, sort check on `ulong`s | 30 % of a validation; 3.7 ms for the sort check | ~120 lines, a thread | no | #485 |
| 9 | Day file checksum: XXH128 (`System.IO.Hashing`) | validation 99 → 32 ms (.NET 10), 103 → 69 ms (.NET Framework) | a dependency (approved), a format change before release | no | #486 |
| 10 | Refresh pipeline (Speed) | 6–30 % of a refresh | ~700 lines, three threads, bounded buffers | no | #487 |
| 11 | Profile option, Speed's parallel mask candidates | one check 10.4 → 3.8 ms (Speed) | the option and its presets | no | #479 |
| 12 | SharpCompress's fast LZMA decoder (upstream) | up to 10.9 s of a 12.2 s refresh is the decoder | a minor raise once a release supports every target | – | #488 |

Line counts are the prototypes', not the package's yet.

Rejected: the 20- and 24-bit indexes and Eytzinger (format changes for under 0.05 % of a check, or slower), interpolation over the whole list, managed arrays, the prefetch and #461's hint for the store (the hint stays an option for short-lived apps on Linux), small refresh buffers, SHA-512 for the day file, write-through, a separate checksum pass, and the async LZMA path.
