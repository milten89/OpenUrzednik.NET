# 2026-12-27: detecting a corrupted stored day file (block checksums)

The run behind spike [#505](https://github.com/milten89/OpenUrzednik.NET/issues/505): how the disk store can detect a stored day file that changed after its import (bit rot, a torn write, another process, a bad copy) without paying [#497](https://github.com/milten89/OpenUrzednik.NET/issues/497)'s full check on a day's first lookup. The prototypes are in [`benchmarks/OpenUrzednik.Benchmarks/Alternatives/Integrity/`](../../../benchmarks/OpenUrzednik.Benchmarks/Alternatives/Integrity/); the benchmark project and its commands are described in [`benchmarks/README.md`](../../../benchmarks/README.md).

The spike measures only and merges no production code. [Recommendation for #506](#recommendation-for-506) proposes a design; the maintainer decides, and [#506](https://github.com/milten89/OpenUrzednik.NET/issues/506) implements it with the ADR-0027 correction.

## Environment

- Machine: AMD Ryzen AI 9 HX 370 (Zen 5: AVX2 and AVX-512), 12 cores, 24 logical processors.
- Windows 11 (10.0.26300.10253), .NET SDK 11.0.101. Runtimes: .NET 10.0.16, and .NET Framework 4.8 (4.8.10011.0) for the `net472` job.
- Data: the real day 2026-12-14, as in the [#362 run](../2026-12-14-flat-file-storage/README.md): 3,349,272 active and 349,067 exempt hashes, 1,510 masks; the binary day file is 237.3 MB, 57,935 blocks of 4 KiB. The data set and the prototypes' copies of the day file stay in the local cache and aren't committed.
- Code: branch `docs/505-corruption-detection-spike` at `fabf706` (on `develop` at `0fca37d`).

## Files

- BenchmarkDotNet's exports for the 4 classes: `OpenUrzednik.Benchmarks.Alternatives.Integrity.<Class>-report-github.md` and `-report-full-compressed.json`.
- `scenario-integrity-windows-net10.0.md`: a day's first lookup in a fresh process per variant, warm cache, and the damage table.
- `scenario-integrity-cold-windows-net10.0.md`: the same with a cold cache (each child maps a fresh copy written with `FILE_FLAG_NO_BUFFERING`).

## Commands

From `benchmarks/`, with the .NET 11 SDK (`benchmarks/global.json`), on 27.12.2026 (BenchmarkDotNet 05:43 to 06:49, 101 cases; the scenarios 06:49 and 06:50).

```bash
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- run --data real --job medium \
  --exporters json markdown --runtimes net10.0 net472 \
  --filter '*BlockHashAlternatives*' '*IntegrityLookupAlternatives*' '*IntegrityOpenAlternatives*' '*IntegrityImportAlternatives*'
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- scenario integrity --runs 3 --data real
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- scenario integrity --runs 3 --cold --data real
```

`--job medium` is 2 launches of 15 iterations after 10 warm-ups. Every case ran; none failed. CRC-32C (`BitOperations.Crc32C`) runs on .NET only, so the .NET Framework rows have none. Times are means, with BenchmarkDotNet's 95th percentile where the table gives one. The scenarios report the median of 3 runs.

## Variants

Each variant maps the day file as the package does (the 64K prefix index, then a search of the bucket) and checks it in its own way. Opening checks what the package checks today without the checksum (the header, the day, the length against the counts, the masks).

| Variant | What it checks |
|---|---|
| `Library` | the package's `WhiteListFlatFileDiskStore` as it is: the whole file (SHA-256, the order, the indexes) on the first lookup (#497) |
| `FullXxh128` | #497's check after [#486](https://github.com/milten89/OpenUrzednik.NET/issues/486), prototyped: XXH128 of the whole file, the order and the indexes, at open |
| `Unchecked` | the header and the length only: the lower bound, with no protection |
| `InFile-<n>k`, `Lazy` | a table of one XXH3-64 per block of `n` KiB after the data in the day file (format 2); the header's checksum covers the header and the table. Opening checks the table and the masks' blocks; a lookup checks each block it touches the first time, and a bitmap remembers it |
| `TwoLevel-4k` | as `InFile-4k`, with a level 0 of one XXH3 per 4 KiB page of the table (a Merkle tree of fan-out 512), so opening checks only level 0 |
| `Sidecar-<n>k` | the same table in a sidecar file of the disk store beside an unchanged format-1 day file; the sidecar holds a copy of the day file's header, so a replaced day file shows as a stale sidecar |
| `Every` | the table, with every touched block hashed on every lookup (no bitmap) |
| `FullBlocks` | the table, with every block checked at open: format 2's full check |

`verify --integrity` passes for every variant (real day, .NET 10, rerun on 27.12.2026 after merging `develop`): the right answers on the known hits and misses, and the expected outcome on copies with one damaged byte in the looked-up hash, its index slot, an untouched block, the table, the header, and a stale or damaged sidecar.

## Summary

- **Lazy block checks cut a day's first lookup from 340 ms to 9 ms** in a fresh process (warm cache, .NET 10), against 202 ms for #497's check with XXH128 and 4.4 ms with no check at all. The child's whole run (the runtime's start, loading 65,536 known answers, the opening and 1,000 lookups) takes 155 ms instead of 541 ms.
- **They keep the working set at the pages lookups touch:** 67 MB after 1,000 lookups with 4 KiB blocks, against 295 to 299 MB for any full check, which reads every page of the file.
- **Steady-state lookups stay close to the unchecked lookup:** 2 to 15 % slower with 4 KiB blocks on .NET 10, and within the error on .NET Framework. Hashing the touched blocks on every lookup costs 2.8 times (.NET 10) to 5.8 times (.NET Framework) instead.
- **Every block variant detects damage in the bytes a lookup reads** and refuses that lookup. Damage in a block no lookup touches goes unnoticed without a full pass, and it can't change an answer: each lookup reads only blocks it has verified. Without a check, a damaged byte of the looked-up hash gives a wrong answer silently.
- **4 KiB blocks with XXH3-64 come out ahead.** Larger blocks open about 0.1 ms faster in-process, but read 4 or 16 pages on each first touch (83 and 133 MB after 1,000 lookups). CRC-32 hashes slower than XXH3 on both runtimes; the prototype's CRC-32C, a single-chain loop of its own, was slower still on .NET 10 (`System.IO.Hashing`'s CRC-32C wasn't measured). The table costs 0.5 MB beside the 237.3 MB file, and the import 6 % (.NET 10) to 30 % (.NET Framework).
- **The table's place doesn't change the speed:** in the file or in a sidecar, lookups cost the same and opening differs by 0.1 to 0.24 ms. The choice rests on the format, the cold cache and the store's file handling ([Recommendation](#recommendation-for-506)).

## Per measurement

Ratios are against each runtime's own baseline unless a column says otherwise.

### Block checksum

One block's checksum from memory, cycling through 16 MiB of the active list (more than the CPU caches hold), `BlockHashAlternatives`.

| Checksum | 4 KiB, .NET 10 | 16 KiB | 64 KiB | 4 KiB, .NET Framework | 16 KiB | 64 KiB |
|---|---:|---:|---:|---:|---:|---:|
| **XXH3-64** | **108.3 ns** | **370.9 ns** | 1,401.7 ns | **573.3 ns** | **2,232.0 ns** | **8,840.5 ns** |
| CRC-32 | 247.3 ns | 976.7 ns | 3,878.1 ns | 9,438.3 ns | 37,913.9 ns | 150,567.6 ns |
| CRC-32C (.NET only) | 347.3 ns | 1,418.2 ns | 5,711.7 ns | – | – | – |
| XXH128, for scale | 112.7 ns | 380.7 ns | 1,381.6 ns | 577.2 ns | 2,256.7 ns | 8,912.4 ns |

Nothing allocates. XXH3-64 runs at 38 to 47 GB/s on .NET 10 and 7.1 to 7.4 GB/s on .NET Framework. CRC-32 is 2.3 to 2.8 times slower on .NET 10 and 16 to 17 times slower on .NET Framework; CRC-32C is the slowest on .NET 10 and missing on .NET Framework, but the prototype computes it with a single-chain loop of its own over `BitOperations.Crc32C` (8 bytes per instruction, no interleaving; `BlockHashes.Crc32C`). `System.IO.Hashing` 11's CRC-32C (`Crc32ParameterSet.Crc32C`) wasn't measured, so rejecting CRC-32C is an inference from this loop. XXH128 costs the same as XXH3-64 but doubles the table.

### Steady-state lookup

One warm lookup with every touched block already checked (`Lazy`) or hashed again (`Every`), `IntegrityLookupAlternatives`, in ns. `Baseline` is the prototype's unchecked lookup in the mapped day file.

| Variant | Active hit, .NET 10 | Miss | 24 candidates | Active hit, .NET Framework | Miss | 24 candidates |
|---|---:|---:|---:|---:|---:|---:|
| Baseline | 247.2 | 406.4 | 9,485.8 | 374.8 | 629.6 | 15,368.7 |
| **Lazy, 4 KiB** | **283.8** | **413.3** | **10,609.4** | **377.1** | **616.4** | **14,917.5** |
| Lazy, 16 KiB | 286.4 | 460.9 | 10,733.0 | 381.6 | 619.9 | 15,261.8 |
| Lazy, 64 KiB | 290.2 | 450.9 | 10,897.3 | 379.7 | 631.0 | 15,415.6 |
| Every, 4 KiB | 677.3 | 1,153.1 | 27,224.4 | 2,104.2 | 3,644.7 | 87,026.7 |
| Every, 16 KiB | 1,576.9 | 2,770.4 | 67,580.6 | 5,627.1 | 10,657.5 | 256,931.3 |
| Every, 64 KiB | 3,676.9 | 6,630.7 | 160,239.3 | 18,951.6 | 36,831.2 | 890,013.5 |
| Every, 4 KiB, CRC-32C (table in a sidecar) | 1,348.9 | 2,281.5 | 54,830.3 | – | – | – |

p95 stays within 16 % of the mean for every row. On .NET 10 the bitmap costs 2 to 15 % with 4 KiB blocks (37 ns on a hit, 1.1 µs on 24 candidates) and up to 18 % with larger ones; on .NET Framework the lazy rows match the baseline within the error. Hashing on every lookup costs 2.75 to 2.88 times the baseline with 4 KiB blocks on .NET 10 and 5.6 to 5.8 times on .NET Framework, and grows with the block size.

### Open and first lookup, in-process

Open the day, look one active hit up (a new one each time), close; warm cache, `IntegrityOpenAlternatives`. `Beside` is what a variant adds next to the format-1 day file.

| Variant | .NET 10 | p95 | .NET Framework | p95 | Beside | Alloc (.NET 10) |
|---|---:|---:|---:|---:|---:|---:|
| Library (#497, SHA-256) | 218,202.3 µs | 224,591.0 µs | 246,078.8 µs | 251,470.1 µs | – | 1,334 KB |
| FullXxh128 (#497 after #486) | 113,656.4 µs | 121,057.8 µs | 182,862.2 µs | 197,657.2 µs | – | 939 KB |
| Unchecked | 128.3 µs | 135.1 µs | 815.7 µs | 920.5 µs | – | 169 KB |
| **InFile, 4 KiB** | **287.2 µs** | **308.6 µs** | **1,019.6 µs** | **1,069.6 µs** | **0.5 MB** | **178 KB** |
| InFile, 16 KiB | 187.7 µs | 194.0 µs | 871.0 µs | 904.1 µs | 0.1 MB | 173 KB |
| InFile, 64 KiB | 206.9 µs | 220.1 µs | 906.2 µs | 985.5 µs | 0.0 MB | 171 KB |
| TwoLevel, 4 KiB | 329.4 µs | 417.4 µs | 814.7 µs | 847.1 µs | 0.5 MB | 178 KB |
| Sidecar, 4 KiB | 524.1 µs | 615.9 µs | 1,110.5 µs | 1,209.9 µs | 0.5 MB | 179 KB |
| Sidecar, 16 KiB | 427.0 µs | 456.9 µs | 957.1 µs | 998.8 µs | 0.1 MB | 173 KB |
| Sidecar, 64 KiB | 444.8 µs | 534.2 µs | 1,001.1 µs | 1,119.3 µs | 0.0 MB | 172 KB |
| FullBlocks, 4 KiB | 89,303.5 µs | 94,928.5 µs | 133,295.2 µs | 142,371.6 µs | 0.5 MB | 178 KB |
| FullBlocks, 64 KiB | 85,902.4 µs | 90,825.4 µs | 128,656.1 µs | 134,435.2 µs | 0.0 MB | 172 KB |

The block variants open in 0.2 to 0.5 ms on .NET 10 and 0.8 to 1.1 ms on .NET Framework. On .NET 10 that is 400 to 1,200 times faster than the package's check today and 200 to 600 times faster than #486's; on .NET Framework, 220 to 300 and 160 to 220 times. The sidecar costs about 0.24 ms more on .NET 10 and 0.09 ms more on .NET Framework, which fits opening and checking a second file (an inference: the run doesn't time that on its own). Level 0 saves 0.2 ms on .NET Framework and nothing on .NET 10, for a 0.5 MB table. `FullBlocks` is a pass over every block without the order and index checks, so it isn't comparable one to one with `FullXxh128`. The `Library` row (218 ms here, 340 ms in a fresh process, below) is two to three times ADR-0027's "about 0.1 s" for #497's check; #506 corrects that figure.

### First lookup in a fresh process

`scenario integrity`, warm cache (every file read whole before each child), .NET 10. *First lookup* is the opening and one active hit, timed in the child; *Process* is the child's whole run, timed by the parent (the runtime's start, loading 65,536 known answers, the JIT and 1,000 lookups); *then* is the mean of the other 999 lookups. WS is the working set (resident mapped pages count); private bytes stay at 35 to 38.5 MB for every variant.

| Variant | First lookup | Process | Then, per lookup | Blocks checked | WS after the first | WS after 1,000 |
|---|---:|---:|---:|---:|---:|---:|
| Library | 339.55 ms | 541 ms | 2.60 µs | – | 299.0 MB | 299.1 MB |
| FullXxh128 | 202.28 ms | 372 ms | 1.59 µs | – | 295.6 MB | 295.6 MB |
| Unchecked | 4.42 ms | 138 ms | 3.99 µs | 0 | 56.4 MB | 64.1 MB |
| **InFile, 4 KiB** | **8.93 ms** | **155 ms** | **12.11 µs** | 2,425 | **57.4 MB** | **67.2 MB** |
| InFile, 16 KiB | 8.51 ms | 171 ms | 29.81 µs | 1,585 | 57.0 MB | 82.8 MB |
| InFile, 64 KiB | 8.58 ms | 224 ms | 76.16 µs | 1,164 | 57.0 MB | 133.0 MB |
| TwoLevel, 4 KiB | 8.48 ms | 156 ms | 12.34 µs | 2,425 | 57.0 MB | 67.2 MB |
| Sidecar, 4 KiB | 9.09 ms | 153 ms | 12.07 µs | 2,425 | 57.3 MB | 67.1 MB |
| Sidecar, 16 KiB | 8.77 ms | 170 ms | 29.23 µs | 1,585 | 57.1 MB | 82.9 MB |
| Sidecar, 64 KiB | 10.13 ms | 245 ms | 78.56 µs | 1,164 | 57.0 MB | 133.0 MB |
| FullBlocks, 64 KiB | 167.22 ms | 337 ms | 1.49 µs | 3,621 | 294.5 MB | 294.5 MB |

- The block variants' first lookup costs about 4.5 ms more than `Unchecked` here, against 0.16 ms in-process ([above](#open-and-first-lookup-in-process)): the likely reason is loading and JIT-compiling the hashing code in a fresh process (not measured on its own).
- The first 1,000 lookups check about 2.4 new blocks each. With 4 KiB blocks the other 999 lookups take 12.11 µs each against 3.99 µs for `Unchecked`, three times as long; with 16 and 64 KiB blocks, 30 and 76 µs. The working set grows with the block size too: 67, 83 and 133 MB. The reasons are inferred, not measured apart: each first touch of a block faults in all its pages and hashes all its bytes, and early in a process the hashing code still runs at tier 0. Once the blocks are checked and the code is warm, the gap shrinks to the 2 to 15 % of [Steady-state lookup](#steady-state-lookup). With 4 KiB blocks the working set ends 3 MB above `Unchecked`.
- A full check leaves the whole file resident: 295 to 299 MB.

### Cold cache

`scenario integrity --cold`: each child maps a fresh copy written with `FILE_FLAG_NO_BUFFERING`, so none of its pages is in the cache. Windows only.

| Variant | First lookup | Process | Then, per lookup | WS after 1,000 |
|---|---:|---:|---:|---:|
| Library | 438.98 ms | 659 ms | 2.06 µs | 298.7 MB |
| FullXxh128 | 282.74 ms | 437 ms | 1.47 µs | 295.4 MB |
| Unchecked | 6.14 ms | 422 ms | 280.12 µs | 65.2 MB |
| **InFile, 4 KiB** | **13.70 ms** | **422 ms** | **271.47 µs** | **69.5 MB** |
| InFile, 16 KiB | 12.28 ms | 480 ms | 318.37 µs | 84.1 MB |
| InFile, 64 KiB | 11.62 ms | 474 ms | 325.56 µs | 134.4 MB |
| TwoLevel, 4 KiB | 11.54 ms | 420 ms | 275.73 µs | 69.4 MB |
| Sidecar, 4 KiB | 12.54 ms | 432 ms | 289.01 µs | 69.3 MB |
| Sidecar, 16 KiB | 10.71 ms | 437 ms | 281.69 µs | 84.2 MB |
| Sidecar, 64 KiB | 11.88 ms | 476 ms | 323.87 µs | 134.3 MB |
| FullBlocks, 64 KiB | 248.69 ms | 407 ms | 1.45 µs | 294.5 MB |

- Cold, the first lookup takes 10.7 to 13.7 ms with a block table against 249 to 439 ms with a full check, which reads all 237 MB from the disk first.
- Later lookups then read from the disk: about 280 µs each on average. 4 KiB blocks add nothing measurable to that (271 against 280 µs, within the run's spread); 64 KiB blocks add about 45 µs, because each first touch reads 64 KiB.
- The full checks pay the whole read once and then look up from memory (1.5 to 2.1 µs). Over the child's 1,000 lookups the totals come close (the *Process* column: 407 to 659 ms for the full checks, 420 to 480 ms for the block variants), at four times the working set.

### Damage detection

`scenario integrity`: one byte XORed with `0x10` in a copy, then one lookup of an active hit. *Bucket*: a byte of the hash the lookup looks for; *slot*: a byte of its index slot; *untouched*: a byte of the active list in a block no lookup of the run touches. Warm cache, .NET 10; times are the child's opening and lookup until the outcome.

| Variant | Bucket | Slot | Untouched |
|---|---|---|---|
| Library | refused by the lookup, 291 ms | refused by the lookup, 286 ms | refused by the lookup, 357 ms |
| FullXxh128 | refused at open, 219 ms | refused at open, 214 ms | refused at open, 214 ms |
| Unchecked | **wrong answer**, 4.7 ms | right, 4.4 ms | right, 4.4 ms |
| InFile, TwoLevel, Sidecar (every block size), Lazy | refused by the lookup, 8.7 to 14.2 ms | refused by the lookup, 8.7 to 10.7 ms | right, 8.6 to 9.8 ms |
| FullBlocks, 64 KiB | refused at open, 156 ms | refused at open, 192 ms | refused at open, 121 ms |

Cold, the block variants refuse in 10 to 28 ms and the full checks in 301 to 491 ms. Cold `FullBlocks` takes 431 to 1,017 ms to refuse a damaged copy against 249 ms to open an undamaged one; the run doesn't explain that gap.

- "Right" on untouched damage means the lookup never read the damaged byte. The lazy variants report that damage when a later lookup touches its block, so no lookup answers from a damaged block.
- `Unchecked` shows the risk: a damaged byte of the looked-up hash turned a hit into a miss without any error.
- `verify --integrity` also covers damage the scenario doesn't time: a damaged header, a damaged table, a stale sidecar (its copy of the day file's header no longer matches) and a damaged sidecar fail the opening; a two-level file reports a damaged table page on the first lookup that uses it. The prototype stops there; #506's store would fall back to a full check and rebuild a stale or damaged sidecar.

## Recommendation for #506

**Ship a block table in the binary day file: one XXH3-64 (seed 0) per 4 KiB block of `[4096, end)`, after the masks at the next 4 KiB boundary, with the header's checksum covering the header and the table. The disk store checks the header and the table at open, and each block the first time a lookup reads it, remembered in a bitmap. Every profile uses it, with no option.**

- **Lazy, not every lookup.** Lazy keeps steady-state lookups within 2 to 15 % of today on .NET 10 and equal on .NET Framework; hashing every lookup costs 2.8 to 5.8 times. Lazy gives the guarantee #497 gives today: the file as it was when this process first checked it. The bitmap takes 7 KB per day; the package would set a bit with `Interlocked` after a block's check, so two threads may hash the same block once each, and reading the bit is a plain load.
- **4 KiB blocks.** In-process, 16 and 64 KiB blocks open faster (187.7 and 206.9 µs against 287.2 µs on .NET 10; 871.0 and 906.2 µs against 1,019.6 µs on .NET Framework), and in a fresh process the first lookup costs about the same at every size (8.5 to 10.1 ms). That 0.1 ms is small next to what larger blocks cost on first touch: 30 and 76 µs per lookup and 83 and 133 MB after 1,000 lookups, against 12 µs and 67 MB. A 4 KiB block is one page and holds a bucket of the active list (about 51 hashes, 3.3 KB) in one or two blocks.
- **XXH3-64.** The fastest checksum at every size on both runtimes (108 ns per 4 KiB block on .NET 10, 573 ns on .NET Framework), tied with XXH128, which doubles the table. It comes from `System.IO.Hashing`, which the package already takes: no new dependency. CRC-32 is 2.3 to 17 times slower; CRC-32C was measured only as the prototype's single-chain loop, so its rejection is an inference. 64 bits detect accidental damage; deliberate rewrites stay out of scope, as for any unkeyed checksum (ADR-0027).
- **In the day file, not a sidecar.** Both cost the same per lookup, and the sidecar opens 0.1 to 0.24 ms slower. The file wins on the rest:
  - one file per day, so the import's rename, delete, the deleted days' hidden files, retention and `ListDaysAsync` stay as they are, with no stale or missing table to detect;
  - the binary archive format keeps the day file, so the cold cache gets the table too: a restore can check per block, and the hot and cold copies of a day carry the same table ([Cold archives](#cold-archives-446));
  - the cost: a format change that has to land before `release/2.0` freezes version 1. Version 1 isn't released yet, so #506 can change its layout in place instead of adding version 2, which would leave one version to read (the maintainer decides).
- **No level 0, no full block pass at open.** Level 0 saves 0.2 ms at open on .NET Framework and nothing on .NET 10, for a second structure to specify and test. A full pass over the blocks (86 to 89 ms on .NET 10) stays for the import, `OpenBinaryAsync` and a restore, which read every byte.
- **What the full check becomes.** With the table, the header's checksum covers the table instead of the whole content, and a full check hashes every block against the table, plus the order, index and mask checks. The spike measured the table on top of #486's XXH128 pass (+6 % on .NET 10, +30 % on .NET Framework, once per import); #506 measures the import with the block pass alone.
- **Fallback.** A table that fails its checksum fails the header's check: the day is damaged as a whole and the store's `DamagedDay` option applies, so no lookup gets a wrong answer.
- **The profiles.** The design wins on both axes against #497's full check: a first lookup of 9 ms against 200 to 340 ms, and a working set of 57 to 67 MB against 295 to 299 MB. ADR-0027's rule puts such a step in every profile without a switch. It matters most for the Memory profile: #497's full check reads the whole file into the working set once per process, which undoes that profile's 73 MB; lazy blocks read only the pages a lookup touches. The spike prototyped the mapped store only: #506 measures the Memory profile's `RandomAccess` reads with block checks (one 4 KiB block read instead of a 3.3 KB bucket).

### ADR-0027 correction #506 needs

Before `release/2.0` is cut:

1. **The binary day file bullet:** the block table's place and fields (in the header's reserved bytes: its offset, block size and count), the header's checksum over the header and the table instead of the content, and version 1 changed in place or version 2 added.
2. **The disk store paragraph (#497's text):** the header and table at open, each block on its first read by a lookup, the bitmap, and the full check kept for the import, `OpenBinaryAsync` and restores; what `DamagedDay` does with a damaged block (below).
3. **Performance profiles:** the block check joins the list of steps that win on both axes, in every profile without an option.
4. **The `System.IO.Hashing` bullet:** `XxHash3` for the blocks, next to XXH128 and CRC-32, from the same package.
5. **The error contract:** whether a damaged block is a `WhiteListFlatFileChecksumMismatchError` with the algorithm `"XXH3"` and the block's checksums, or a new detail with the block's offset (ADR-0031).
6. **Considered and rejected options:** the sidecar, 16 and 64 KiB blocks, CRC-32, CRC-32C (measured only as the prototype's single-chain loop; #506 can measure `System.IO.Hashing`'s before the ADR rejects it), a check on every lookup, a level 0, and a full block pass at open. A Corrections entry with the maintainer's decision.

## Cold archives (#446)

The maintainer decided on 26.12.2026 in [#446](https://github.com/milten89/OpenUrzednik.NET/issues/446): the refresher redownloads a damaged cold archive by default and keeps the previous archive. Block-level repair was left to #505 and #506, because the ministry publishes only whole files.

**Can a store keep serving the undamaged blocks while a redownload fails?** Yes, in the hot store with lazy blocks. The damage table shows it: with a damaged byte in an untouched block, every lazy variant answers right, and a lookup that touches the damaged block is refused, never answered wrong. How many lookups fail depends on where the damage is:

- a block of the active list (64 hashes, buckets of about 51) fails the lookups of the 2 or 3 buckets it overlaps, 0.003 to 0.005 % of that list's 65,536 buckets; a block of the exempt list (buckets of about 5.3 hashes) overlaps about a dozen, about 0.02 %;
- a block of a prefix index (1,024 slots) fails 1/64 of that list's lookups;
- the header, the table or the masks, which the opening reads, fail the whole day.

**The cost.** Nothing on the lookup path beyond the lazy check: a second bitmap of the damaged blocks takes another 7 KB. The cost lies in the contract:

- **`DamagedDay`:** `Keep`, `Remove` and `Quarantine` decide for the whole day. Serving the good blocks means a `Keep` that fails only the lookups touching a damaged block (the store knows nothing else until a lookup touches more), a change to the option's documented behaviour. `Remove` and `Quarantine` would still discard a day in which one block of 57,935 is damaged.
- **What the store knows:** only the blocks lookups touched. Knowing the whole damage, to log it or to decide on a redownload, takes a full block pass: 86 to 89 ms on .NET 10, 129 to 133 ms on .NET Framework.
- **The cold archive:** today a restore runs the full check and refuses a damaged file, and ADR-0027 gives both stores only checked files. Serving a damaged archive's good blocks would mean importing it with its bad blocks marked: a change to the import contract.
- **The redownload:** the disk store never replaces a stored day, so a redownloaded day replaces a damaged hot day only after a delete. Past the ministry's 30 days a redownload fails for good, and the day's damaged blocks stay lost.
- **Evidence:** an answer from verified blocks is as faithful as one from an undamaged copy, but the kept copy of the day is no longer whole (ADR-0027, **Evidence**) until a good copy replaces it.

**Local repair, not prototyped.** With the table in the file, the hot day file and the cold binary archive of a day hold the same blocks and the same table. A block that fails in one copy can come from the other once its checksum matches the table, without the ministry. The disk store never rewrites a mapped file, so a repair writes a new 237 MB file and renames it into place. A sidecar would need a table beside each copy for the same.

**Proposed for #506:** ship the detection, and a `Keep` that fails only the lookups that touch a damaged block, since lazy checks give that behaviour at no cost. Leave importing a damaged archive and local repair out of #506; each changes a contract and needs the maintainer's decision.

## Not covered by this run

- **Linux and macOS.** Windows only; WSL 2 ran nothing. On Linux the cold mode drops the page cache instead of writing uncached copies.
- **.NET 8 and .NET 11.** 2.0 drops .NET 8 (#286); .NET 11 runs the `net10.0` build.
- **The scenarios on .NET Framework.** BenchmarkDotNet covers .NET Framework in-process; the fresh-process and cold rows are .NET 10.
- **A synthetic day of the same size.** #505 asked for one next to the real day; only the real day ran.
- **The Memory profile's `RandomAccess` store** with block checks, and **concurrent first touches** of a block: the prototype store is single-threaded.
- **The import with the block pass alone**, without #486's XXH128 pass.
- **File-system checksums** (ZFS, Btrfs, ReFS integrity streams) and **a background check after the first mapping**: not prototyped. The library can't require a file system, and a background check reads the whole file into the working set, as #497's check does.
