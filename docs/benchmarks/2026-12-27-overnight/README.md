# 2026-12-27: overnight run for six flat-file changes

The run behind [#546](https://github.com/milten89/OpenUrzednik.NET/issues/546). Six flat-file changes went in or up for review without a `--job medium` measurement of their own, at most with indicative `--job short` numbers from a busy machine: [#536](https://github.com/milten89/OpenUrzednik.NET/pull/536) (buffer sizes), [#538](https://github.com/milten89/OpenUrzednik.NET/pull/538) (#477, hash chain), [#542](https://github.com/milten89/OpenUrzednik.NET/pull/542) (#481, interpolation search), [#543](https://github.com/milten89/OpenUrzednik.NET/pull/543) (#482, hex decoding), [#545](https://github.com/milten89/OpenUrzednik.NET/pull/545) (#478, multi-buffer SHA-512) and [#446](https://github.com/milten89/OpenUrzednik.NET/issues/446) (refresher, not merged). This run measures each one with `--job medium` against `develop` from just before #542. [`benchmarks/README.md`](../../../benchmarks/README.md) describes the benchmark project and its commands.

## Environment

- Machine: AMD Ryzen AI 9 HX 370 (Zen 5: AVX2 and AVX-512), 12 cores, 24 logical processors.
- Windows 11 (10.0.26300.10253), .NET SDK 11.0.101, BenchmarkDotNet 0.15.8. Runtimes: .NET 10.0.16 and .NET Framework 4.8 (4.8.10011.0), which runs the `net472` job.
- Data: the real day 2026-12-14, as in the [#362 run](../2026-12-14-flat-file-storage/README.md): `20261214.7z` (249.7 MB), 3,349,272 active and 349,067 exempt hashes, 1,510 masks, 5,000 rounds; the binary day file 237.3 MB. The data set stays in the local cache and isn't committed.
- When: 27.12.2026 from 00:08 to 05:43, the jobs one after another.

| Job | Code | Classes | Runtimes | Time |
|---|---|---|---|---:|
| develop | `develop` at `ea3c9a3` (#540), the parent of #542's merge | `SevenZipBenchmarks`, `JsonDecoderBenchmarks`, `HexBenchmarks`, `HashChainAlternatives`, `ColdFormatBenchmarks`, `LookupBenchmarks`, `MaskCandidateAlternatives` | .NET 10, .NET Framework | 3 h 34 min |
| end to end | the same | `scenario end-to-end`, 3 runs per source | .NET 10 | 1 min |
| 482 | `247e876`, the head #543 merged (`develop` with #542 and #545) | `HexBenchmarks`, `JsonDecoderBenchmarks`, `JsonDecodeAlternatives.Hex*` | .NET 10, .NET Framework | 28 min |
| 481 | the #481 branch, merged as #542 (head `bccb47f`; the runner didn't pin its worktree, so the run doesn't record the commit) | `LookupAlternatives`, `LookupBenchmarks` (and `ProfileLookupAlternatives`, which the filter also matched; not used here) | .NET 10 | 1 h 03 min |
| 478 | `f889762`, the head #545 merged (`develop` with #542) | `MaskCandidateAlternatives` | .NET 10, .NET Framework | 11 min |
| 446 | `d11417f` on `feature/446-flat-file-refresher` (`ea3c9a3` with #446) | `ColdFormatBenchmarks` | .NET 10 | 17 min |

Every case ran; none failed.

## Files

Each job's exports sit in their own folder, because the same classes ran in several jobs: `develop/`, `482/`, `481/`, `478/` and `446/` hold BenchmarkDotNet's `*-report-github.md` and `*-report-full-compressed.json`. `scenario-end-to-end-windows-net10.0.md` is the end-to-end scenario on `develop`. To compare two jobs:

```bash
uv run benchmarks/compare.py docs/benchmarks/2026-12-27-overnight/develop docs/benchmarks/2026-12-27-overnight/482 --filter HexBenchmarks
```

## Commands

From `benchmarks/` in each job's worktree, with the .NET 11 SDK (`benchmarks/global.json`). The data set was prepared for the #362 run. `--job medium` is 2 launches of 15 iterations after 10 warm-ups.

```bash
# develop
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- run --data real --job medium --exporters json markdown \
  --runtimes net10.0 net472 --filter '*SevenZipBenchmarks*' '*JsonDecoderBenchmarks*' '*HexBenchmarks*' '*HashChainAlternatives*' \
  '*ColdFormatBenchmarks*' '*LookupBenchmarks*' '*MaskCandidateAlternatives*'
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- scenario end-to-end --runs 3 --data real > scenario-end-to-end-windows-net10.0.md

# 482
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- run --data real --job medium --exporters json markdown \
  --runtimes net10.0 net472 --filter '*HexBenchmarks*' '*JsonDecoderBenchmarks*' '*JsonDecodeAlternatives.Hex*'

# 481 (.NET 10 only)
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- run --data real --job medium --exporters json markdown \
  --filter '*LookupAlternatives*' '*LookupBenchmarks*'

# 478
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- run --data real --job medium --exporters json markdown \
  --runtimes net10.0 net472 --filter '*MaskCandidateAlternatives*'

# 446 (.NET 10 only)
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- run --data real --job medium --exporters json markdown \
  --filter '*ColdFormatBenchmarks*'
```

## Reading the comparisons

Times are means with BenchmarkDotNet's error (half of the 99.9 % confidence interval) after "±". "Alloc" is BenchmarkDotNet's allocated bytes per operation. MB/s divides the input file's size by the mean.

- **Like for like:** the same machine, night, data and job settings, with "before" in the develop job and "after" in the change's own job, one to five hours apart. Rows whose code didn't change between the two jobs act as a control: the prototype mapped lookup took 250.1 against 255.8 ns, and every mask-candidate prototype stayed within 6 % (most within 2 %).
- **Not like for like:** numbers from the [14.12 run](../2026-12-14-flat-file-storage/README.md) (`--job short`, commit `6f94348`), from the [22.12 run](../2026-12-22-flat-file-alternatives/README.md), and the PRs' indicative numbers. On code that didn't change since 22.12, this night's machine ran 9 to 12 % slower (the hash-chain baseline 2.575 against 2.809 ms, the lookup baseline 229 against 253 ns, the mask-candidate baseline 60.95 against 68.20 ms), so only ratios carry over between runs.
- **Stalls in the cases that write the day file:** the JSON decoder and the restores write 237 MB per iteration, and in most of them up to 11 of the 30 iterations took several seconds (up to 10 s) instead of 0.4 to 2 s, in every job. BenchmarkDotNet drops some of them as outliers, but not all, so the mean and the error of the same code swing from job to job; the tables add the median. The run didn't look for the cause (inferred, not checked: the OS writing the file back, or an antivirus scan of the new file); [#548](https://github.com/milten89/OpenUrzednik.NET/issues/548) follows it up.

## Not covered by this run

- **.NET Framework after #481 and #446:** those two jobs ran .NET 10 only.
- **.NET 8 and 9:** since #286 the libraries no longer target `net8.0`, so these apps run the `netstandard2.0` code that the .NET Framework job measures; no .NET 8 job ran.
- **#466's hash reader buffer** (part of #536): not rerun; the 14.12 run measured 256 KiB.
- **Linux**, and **a CPU without AVX-512** for #478's lanes (the `MultiBuffer256` prototype stands in).
- **#446's `RestoreAsync`:** `ColdFormatBenchmarks` calls `OpenArchiveAsync` and `OpenBinaryAsync`, which the two built-in archive formats call; the refresher and the archive store around them aren't timed.

## Summary

- **#536 (buffers):** a restore from the `.7z` takes 14.1 s instead of 22.4 s on .NET 10 and 19.8 s instead of 35.2 s on .NET Framework, with the same peak working set (against the 14.12 run, not like for like). The 256 KiB JSON buffer saves 28 % on .NET 10 and 36 % on .NET Framework.
- **#477 (hash chain):** one chain takes 2.07 ms on .NET 10 and 2.49 ms on .NET Framework, with nothing allocated. Against code of the same shape as the chain it replaced, that's 13 % on .NET 10, not the PR's 29 %, and 2.4 times on .NET Framework.
- **#481 (interpolation search):** a disk-store lookup is 24 to 34 % faster, a memory-store lookup 26 to 43 %. The search alone gains 34 to 46 %, close to the prototype; the store's own cost per call takes the rest.
- **#482 (hex):** on .NET Framework a hash decodes in 116 ns instead of 173 ns (1.5 times). The JSON decode at the default buffer shows no gain above the run's noise, and the issue's 5 times didn't reproduce: #507 had already replaced the slow polyfill.
- **#478 (multi-buffer SHA-512):** the 24 chains of a mask check take 13.4 ms instead of about 50 ms on .NET 10 with AVX-512 (3.7 times); .NET Framework stays at 62 ms.
- **#446 (refresher):** a day restores from the ministry's `.7z` in 14.2 s and from the binary day file in 0.44 s (.NET 10), so the binary cold format restores 32 times faster.

## #536: buffer sizes (#462, #463, #466)

### 7z decode and restore

`SevenZipBenchmarks` and `ColdFormatBenchmarks` on `develop`, against the 14.12 run. Before: the 80 KiB work-file buffer and SharpCompress's default reader buffer; after: 1 MiB and 256 KiB.

| Case | Runtime | Before (14.12, `--job short`) | After (this run) | Change (not like for like) |
|---|---|---|---|---:|
| LZMA decode alone (`DecompressOnly`; before: `SevenZipTuningBenchmarks` 80 KiB × default) | .NET 10 | 20.73 s ±2.06, 12.05 MB/s, 1.25 MB | 12.40 s ±0.10, 20.15 MB/s, 1.25 MB | −40 % |
| | .NET Framework | 26.19 s ±2.73, 9.54 MB/s, 63.26 MB | 16.40 s ±0.06, 15.23 MB/s, 63.26 MB | −37 % |
| `.7z` streamed into the decoder (`StreamIntoDecoder`) | .NET 10 | 22.35 s ±4.55, 11.17 MB/s, 20.64 MB | 13.57 s ±0.06, 18.40 MB/s, 35.16 MB | −39 % |
| | .NET Framework | 35.20 s ±7.77, 7.09 MB/s, 73.45 MB | 19.29 s ±0.08, 12.95 MB/s, 67.09 MB | −45 % |
| Restore from the `.7z` (`ColdFormatBenchmarks`, `OpenArchiveAsync`) | .NET 10 | 22,430.7 ms ±4,614.1, 11.13 MB/s, 20.65 MB | 14,078.5 ms ±59.0, 17.74 MB/s, 12.75 MB | −37 % |
| | .NET Framework | 35,217.6 ms ±6,966.8, 7.09 MB/s, 75.06 MB | 19,794.0 ms ±84.6, 12.62 MB/s, 282.39 MB | −44 % |

The 14.12 tuning table held the only like-for-like before and after (one job: 20.73 against 12.28 s on .NET 10). This run's 12.40 s for the package's buffers agrees with it within 1 %. The other rows compare different jobs and commits, so read them as the size of the change, not its exact value. BenchmarkDotNet's allocated bytes for these second-long cases swing from run to run (the .NET Framework restore: 75 against 282 MB); the scenario's peak working set below is the memory number to read.

### JSON decoder

`JsonDecoderBenchmarks` on `develop`: the default went from 64 to 256 KiB. Like for like (one job).

| Runtime | Buffer | Mean | Median | MB/s | Alloc |
|---|---|---:|---:|---:|---:|
| .NET 10 | 64 KiB (old default) | 826.0 ms ±87.7 | 765.2 ms | 609 | 4.2 MB |
| .NET 10 | **256 KiB (new default)** | **593.0 ms ±123.1** | **527.6 ms** | **848** | **2.2 MB** |
| .NET Framework | 64 KiB | 2,390.7 ms ±300.2 | 2,169.5 ms | 210 | 12.98 MB |
| .NET Framework | **256 KiB** | **1,527.9 ms ±33.7** | **1,519.3 ms** | **329** | **4.41 MB** |

256 KiB saves 28 % of the mean on .NET 10 (31 % of the median) and 36 % on .NET Framework (30 % of the median), and allocates half as much or less. The 482 job, a second sample of the same buffers, gives the same order (medians 781 against 568 ms on .NET 10, 1,892 against 1,592 ms on .NET Framework). The 14.12 run found no gain on .NET Framework; back then the polyfill's hex took 886 ns per hash and hid the buffer, until #507 ported .NET's decoder (inferred, not measured).

### End to end

`scenario end-to-end`, Windows, .NET 10: a kept file to a checked day file in a fresh process, 3 runs (range). Before: the 14.12 run (commit `6f94348`, so changes besides #536 are in the difference too).

| Source | Before: wall | After: wall | Before: peak working set | After: peak working set | Managed heap peak (before / after) |
|---|---:|---:|---:|---:|---:|
| `.7z` | 24,024–24,428 ms | **14,889–15,289 ms** | 117.4–117.6 MB | 116.1–116.3 MB | 74.4–74.9 / 73.8 MB |
| Binary day file | 604–662 ms | 546–586 ms | 38.9–39.3 MB | 39.9–40.4 MB | 1.8 / 2.8 MB |

The PR expected the peak to grow by the buffers' size (about 1.25 MiB for the archive). It didn't grow for the `.7z`; the binary source grew by 1 MB, because the binary day file now gets the 1 MiB work-file buffer too.

**What it means:** a refresh or restore from the ministry's `.7z` costs about 14 s on .NET 10 and 20 s on .NET Framework instead of 22 to 24 s and 35 s, for no extra memory. SharpCompress's LZMA decoder now takes 12.4 of those 14.1 s, so the next gain is upstream ([#488](https://github.com/milten89/OpenUrzednik.NET/issues/488)).

## #477: hash chain

`HashChainAlternatives` on `develop`, which already has #477: one chain of 5,000 rounds. The code before #477 isn't in this run; two prototype rows of the same shape stand in for it (read from the code at `1d15564`: on .NET, `SHA512.HashData` with a hex-pair table into stack buffers, like `TryHashDataTableHex`; on `netstandard2.0`, a reused `SHA512.Create()` whose `ComputeHash` returns a new digest each round, like `Sha512CreateReused`).

| Chain | .NET 10 | Alloc | .NET Framework | Alloc |
|---|---:|---:|---:|---:|
| **Package (#477)** | **2.069 ms ±0.060** | **0** | **2.486 ms ±0.009** | **0** |
| Same shape as before #477 | 2.379 ms ±0.017 | 0 | 5.890 ms ±0.057 | 2.49 MB |
| Straightforward baseline (#464's "today's approach") | 2.809 ms ±0.034 | 4.0 MB | 12.870 ms ±0.087 | 10.2 MB |
| Prototype: reused `IncrementalHash` | 2.031 ms ±0.022 | 137 B | 5.969 ms ±0.013 | 1.2 MB |
| Prototype: fused managed SHA-512 | 2.064 ms ±0.006 | 0 | 2.452 ms ±0.005 | 0 |

The package comes within 2 % of the best prototype on each runtime. PR #538 quoted 4.33 → 3.07 ms (−29 %) on .NET 10 and 11.60 ms, 2.5 MB → 4.14 ms, 0 B on .NET Framework (indicative).

**What it means:**

- **.NET 10:** a chain is 13 % faster than the code it replaced, not 29 %. The 26 % against the straightforward baseline doesn't count, since the package never shipped that baseline. The PR's "before" of 4.33 ms came from a busy machine.
- **.NET Framework:** the gain is larger than the PR claimed: 2.4 times against the old shape, 5.2 times against the baseline, and the 2.5 MB per chain is gone.
- **Per check:** before #478, 24 chains one by one cost about 50 ms on .NET 10 (`SequentialFusedScalar`: 50.1 ms) and 60 ms on .NET Framework, instead of about 57 and 141 ms with the old shape (inferred: 24 times the row above).

## #481: interpolation search (#542)

### Lookups in the package's stores

`LookupBenchmarks`, .NET 10, one warm lookup cycling through 65,536 known hashes. Before: the develop job; after: the 481 job (its commit isn't recorded, see [Environment](#environment)).

| Store | Query | Before | After | Change | Alloc |
|---|---|---:|---:|---:|---:|
| Disk store (`LibraryDisk`) | Active hit | 365.5 ns ±12.3 | 276.0 ns ±9.6 | −24 % | 80 B |
| | Exempt hit | 468.2 ns ±14.1 | 312.1 ns ±5.2 | −33 % | 80 B |
| | Miss | 471.8 ns ±14.6 | 320.6 ns ±8.7 | −32 % | 80 B |
| | 24 candidates, one by one | 11,254 ns ±414 | 7,466 ns ±109 | −34 % | 1,920 B |
| | 24 candidates, one batch | 10,321 ns ±207 | 7,261 ns ±161 | −30 % | 1,640 B |
| Memory store (`LibraryMemory`) | Active hit | 557.9 ns ±12.1 | 336.0 ns ±15.1 | −40 % | 80 B |
| | Exempt hit | 945.4 ns ±42.4 | 570.8 ns ±15.8 | −40 % | 80 B |
| | Miss | 931.6 ns ±24.9 | 533.7 ns ±17.8 | −43 % | 80 B |
| | 24 candidates, one by one | 16,584 ns ±700 | 12,316 ns ±210 | −26 % | 1,920 B |
| | 24 candidates, one batch | 15,655 ns ±587 | 10,764 ns ±327 | −31 % | 1,640 B |
| Control: prototype mapped store (unchanged) | Active hit / 24 one by one | 250.1 / 9,461 ns | 255.8 / 9,382 ns | ±2 % | 0 |

Allocations didn't change: 80 B per call before and after (inferred: the returned `Task`), and the batch's 1,560 extra bytes are the benchmark's copy of the candidates.

### The search alone

`LookupAlternatives`, .NET 10, 481 job only (commit not recorded): the binary search before #481, the #464 prototype, and the package's `InterpolationSearch` over the same mapped data (`LibraryInterpolation`, new in #542).

| Query | Baseline: binary search | Prototype `InterpolationInBucket` | Package `LibraryInterpolation` |
|---|---:|---:|---:|
| Active hit | 253.1 ns ±13.0 | 154.4 ns ±5.1 (−39 %) | 165.5 ns ±4.3 (−35 %) |
| Exempt hit | 354.6 ns ±6.3 | 205.6 ns ±8.1 (−42 %) | 232.5 ns ±3.7 (−34 %) |
| Miss | 390.1 ns ±11.2 | 196.0 ns ±4.9 (−50 %) | 209.5 ns ±7.6 (−46 %) |
| 24 candidates | 9,409 ns ±468 | 4,803 ns ±178 (−49 %) | 5,092 ns ±221 (−46 %) |

**What it means:**

- **The search delivers:** it comes within 6 to 13 % of the prototype, and PR #542's indicative numbers (168 ns, 201 ns, 4.9 µs) hold.
- **The stores show less:** a disk-store lookup is 24 to 34 % faster, against 37 to 52 % for the prototype in #481. The disk store spends 80 to 110 ns per call above its search (276 against 166 ns for an active hit), and that fixed cost dilutes the gain; PR #542 said so, and [#547](https://github.com/milten89/OpenUrzednik.NET/issues/547) follows it up. The memory store, which has no prefix index yet ([#541](https://github.com/milten89/OpenUrzednik.NET/issues/541)), gains more, because its search was the slower part.
- **For a check:** 24 candidates cost 7.5 µs instead of 11.3 µs in the disk store, against 13 ms of hash chains (#478 below), so a check gets under 0.1 % faster. The gain matters for lookup throughput, not check latency.

## #482: hex decoding (#543)

### One hash

128 hex digits to 64 bytes, before (the develop job) and after (the 482 job). No case allocates.

| Decoder | .NET 10 before → after | .NET Framework before → after |
|---|---:|---:|
| **Package** (`HexBenchmarks.Library`; .NET 10: the BCL both times) | 9.43 ±0.24 → 9.20 ±0.18 ns | **173.31 ±4.54 → 116.44 ±1.42 ns (−33 %)** |
| Scalar loop kept for comparison (`HexBenchmarks.Scalar`, unchanged) | 51.11 → 50.95 ns | 181.55 → 181.53 ns |
| Prototype table (`JsonDecodeAlternatives.HexTable`, after only) | 59.25 ±0.54 ns | 109.75 ±2.07 ns |
| Prototype SIMD (.NET only, after only) | 5.97 ±0.05 ns | – |

### JSON decoder on .NET Framework

`JsonDecoderBenchmarks`, the only path where the change shows in a decode. .NET 10 uses the BCL before and after.

| Buffer | Before | After | MB/s before → after |
|---|---:|---:|---:|
| **256 KiB (default)** | **1,527.9 ms ±33.7 (median 1,519.3)** | **1,580.5 ms ±169.7 (median 1,592.1)** | **329 → 318** |
| 128 KiB | 1,699.5 ms ±66.1 (median 1,664.0) | 1,505.7 ms ±38.8 (median 1,491.7) | 296 → 334 |
| 64 KiB | 2,390.7 ms ±300.2 (median 2,169.5) | 1,928.4 ms ±99.5 (median 1,891.8) | 210 → 261 |

Allocations stayed unchanged within 0.3 % (256, 128 and 64 KiB: 4.41, 7.14 and 12.98 MB before, 4.4, 7.16 and 13.01 MB after). At 57 ns saved per hash, a decode of 3,698,339 hashes should save about 0.21 s (inferred).

**What it means:**

- **What it delivers:** .NET Framework and `netstandard2.0` apps (and .NET 8 and 9 apps since #286) decode a hash 1.5 times faster, at the table prototype's speed. PR #543 claimed 1.6 times (166 → 102 ns, indicative), and that holds.
- **The JSON decode at the default buffer shows no gain:** +3 % of the mean, inside the stalls' noise. The 64 and 128 KiB rows save 0.19 to 0.46 s, around the expected 0.21 s. Even when it shows, 0.21 s is about 1 % of a 20 s .NET Framework refresh.
- **The issue's 5 times (482 → 97 ns) didn't reproduce:** the issue measured the polyfill of 22.12. #507 replaced that polyfill with .NET's ported decoder (173 ns) before #482 started, so most of the gain #482 expected was already on `develop`. The large decode gain on .NET Framework (3.4 times in #464) needs the hand-written scanner, [#483](https://github.com/milten89/OpenUrzednik.NET/issues/483).

## #478: multi-buffer SHA-512 (#545)

`MaskCandidateAlternatives`, 478 job: the exact hash and 23 candidates of an account at the busiest bank, 24 chains.

| Case | .NET 10 | Alloc | .NET Framework | Alloc |
|---|---:|---:|---:|---:|
| **Package (#545): the exact hash, then the candidates in 8 lanes** | **13.44 ms ±0.10** | **1,496 B** | **61.94 ms ±1.27** | **0** |
| One by one, fused SHA-512 (the chain's speed before #478) | 50.26 ms ±0.49 | 0 | 59.97 ms ±0.66 | 0 |
| Prototype in the verifier's order (`ExactThenCandidates512`) | 13.97 ms ±0.09 | 0 | – | |
| Prototype, all 24 in 8 lanes (`MultiBuffer512`) | 11.84 ms ±0.05 | 0 | – | |
| Prototype, all 24 in 4 lanes, AVX2 (`MultiBuffer256`) | 17.55 ms ±0.18 | 0 | – | |
| Straightforward baseline, one by one | 71.31 ms ±1.42 | 96.0 MB | 327.91 ms ±17.94 | 245.5 MB |

The run has no row for the package before #478. On .NET it ran `HashChain.Compute` 24 times: 24 × 2.069 ms (the #477 table) is 49.7 ms, the same as the fused one-by-one row.

**What it means:**

- **.NET 10 with AVX-512:** a check whose exact hash misses at the busiest bank spends 13.4 ms on its chains instead of about 50 ms, 3.7 times less. PR #545 quoted 16.7 ms (indicative). The issue's 4.2 times is the all-in-lanes prototype (11.84 ms, 4.2 times here too). The verifier keeps ADR-0027's order (the exact hash first, on its own), and the package beats the prototype of that order (13.44 against 13.97 ms).
- **.NET Framework:** nothing changes (61.9 against 60.0 ms, within 4 %), as `netstandard2.0` has no vectors.
- **Allocation:** the package allocates 1,496 B per call where the prototypes allocate nothing. That's small next to the old 96 MB, but it's on the per-check path.
- **Not measured:** a CPU with AVX2 only. The 4-lane prototype takes 17.55 ms, still 2.9 times the one-by-one chain.

## #446: restore from the cold cache

`ColdFormatBenchmarks`: a restore through `OpenArchiveAsync` (the ministry's `.7z`, `WhiteListFlatFileMinistryArchiveFormat`) and `OpenBinaryAsync` (the binary day file, `WhiteListFlatFileBinaryArchiveFormat`). #446 doesn't change these two methods, so the develop rows serve as a control and as the .NET Framework numbers.

| Format | develop, .NET 10 | #446, .NET 10 | develop, .NET Framework |
|---|---:|---:|---:|
| **Ministry's `.7z`** (249.7 MB) | 14,078.5 ms ±59.0, 17.74 MB/s | **14,245.9 ms ±394.7 (median 14,011.5), 17.53 MB/s** | 19,794.0 ms ±84.6, 12.62 MB/s |
| **Binary day file** (237.3 MB) | 1,435.0 ms ±1,309.2 (median 782.9) | **443.5 ms ±21.3 (median 435.8), 535 MB/s** | 1,640.4 ms ±1,218.8 (median 694.4) |
| Binary day file under GZip (an idea) | 1,473.9 ms ±1,048.1 | 1,887.6 ms ±1,081.2 (median 1,301.2) | 1,559.3 ms ±368.9 |
| Binary day file under Brotli (an idea, .NET only) | 740.9 ms ±326.7 | 489.3 ms ±22.3, 484 MB/s | – |

Alloc: 12.75 and 4.63 MB for the `.7z` (second-long cases swing), 2.14 MB for the binary day file in both jobs.

**What it means:**

- **Restore times:** a day restores from the ministry's `.7z` in 14.2 s and from the binary day file in 0.44 s on .NET 10, 32 times faster, and the binary file is 12 MB smaller. The `.7z` format keeps the ministry's SHA-512 entry inside the kept file.
- **Control:** the `.7z` rows agree within the error. The develop job's binary rows hit the stalls (8 of 30 iterations over 1.6 s), so 443.5 ms is the clean number. The end-to-end scenario agrees: 546 to 586 ms for a binary restore in a fresh process, start-up included.
- **The compressed images:** GZip loses again. Brotli takes 10 % longer than the plain binary file and saves 0.3 MB, so it isn't worth its CPU.
