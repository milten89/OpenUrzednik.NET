# 2026-12-14: flat-file storage, lookup and pipeline

The run behind [#362](https://github.com/milten89/OpenUrzednik.NET/issues/362) and the corrections of [ADR-0027](../../adr/0027-white-list-flat-file-storage-and-lookup.md) of 14.12.2026. The benchmark project and its commands are described in [`benchmarks/README.md`](../../../benchmarks/README.md).

## Environment

- Machine: AMD Ryzen AI 9 HX 370, 12 cores, 24 logical processors.
- Windows: Windows 11 (10.0.26300.10251), .NET SDK 11.0.101. Runtimes: .NET 10.0.16, .NET 11.0.1, .NET Framework 4.8 (4.8.10011.0), which runs the `net472`, `net48` and `net481` jobs alike.
- Linux: Ubuntu 26.04.1 LTS in WSL 2 on the same machine (kernel 6.18.58.1, 15.6 GB of memory given to WSL), .NET 10.0.15 and .NET 8.0.34. Scenarios only.
- Data: the real day 2026-12-14 (`20261214.7z`, 249.7 MB): 3,349,272 active and 349,067 exempt hashes, 1,510 masks, 5,000 rounds. The JSON is 503.0 MB, the binary day file 237.3 MB, the SQLite image 297.3 MB. The data set stays in the local cache and isn't committed (pseudonymous hashes).
- Code: branch `feature/362-flat-file-benchmarks` on `develop` at `6f94348`, with the benchmark project of #362's PR.

## Files

- BenchmarkDotNet's exports, as written: `OpenUrzednik.Benchmarks.Benchmarks.<Class>-report-github.md` and `-report-full-compressed.json` for 13 classes. `HexBenchmarks` and `JsonDecoderBenchmarks` come from a later rerun with `--job medium` (the hex benchmark now calls the package's own polyfill), which replaces their first runs. `LookupBenchmarks` comes from a rerun of 20.12.2026 with 65,536 hashes per case instead of 2,048 hits (Lookup per store, below); `prepare` drew the new known answers from the same real day. `DownloadBenchmarks` also comes from a rerun of 20.12.2026: the first run's local server, an `HttpListener`, was itself the bottleneck (64.78 MB/s for every client path), and the benchmark now serves from a minimal `TcpListener`-based server.
- The scenarios' output: `scenario-linux-net10.0.md`, `scenario-linux-net8.0.md` (WSL 2, with `--drop-caches`), `scenario-windows-net10.0.md` and `scenario-windows-net472.md`. The `net472` readers scenario first hung on a bug in its stop signal; the file is the rerun after the fix.

## Commands

From `benchmarks/`, with the .NET 11 SDK (`benchmarks/global.json`). The command lines below are rebuilt from the runs' settings; the logs don't record them.

```bash
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- prepare --real --date 2026-12-14
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- verify --data real

# Lookup, hash struct, hash reader (--job medium, five runtimes)
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- run --data real \
  --filter '*LookupBenchmarks*' '*HashStructBenchmarks*' '*HashReaderBenchmarks*' \
  --job medium --runtimes net10.0 net11.0 net472 net48 net481 --exporters json markdown

# Import, restore, 7z, writer, validator, download, checksum (--job short)
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- run --data real \
  --filter '*ImportBenchmarks*' '*ColdFormatBenchmarks*' '*SevenZipBenchmarks*' '*BinaryWriterBenchmarks*' \
  '*BinaryValidatorBenchmarks*' '*DownloadBenchmarks*' '*ChecksumBenchmarks*' \
  --job short --runtimes net10.0 net11.0 net472 --exporters json markdown

# Hex and JSON decoder (--job medium)
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- run --data real \
  --filter '*HexBenchmarks*' '*JsonDecoderBenchmarks*' --job medium --runtimes net10.0 net11.0 net472 --exporters json markdown

# 7z buffer tuning (--job short)
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- run --data real \
  --filter '*SevenZipTuningBenchmarks*' --job short --runtimes net10.0 net472 --exporters json markdown

# Scenarios: Linux (WSL 2) with a dropped page cache, Windows without
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- scenario all --data real --drop-caches > scenario-linux-net10.0.md
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net8.0 -- scenario all --data real --drop-caches > scenario-linux-net8.0.md
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- scenario all --data real > scenario-windows-net10.0.md
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net472 -- scenario all --data real > scenario-windows-net472.md
```

`--job medium` is 2 launches of 15 iterations after 10 warm-ups; `--job short` is 1 launch of 3 iterations after 3 warm-ups, so its error columns are wide. Numbers below are means unless a column says otherwise.

## Lookup per store (question 1, question 2)

One warm lookup, `LookupBenchmarks`. Means in ns (rounded to whole ns above 1 µs). Each case cycles through 65,536 known hashes (hits from each list, misses), far more than the CPU caches hold, so a hit and a miss are measured alike. The first run drew only 2,048 hits per list, which stayed in the CPU cache and made hits look several times faster (a mapped exact hit 42 ns); these rows are a rerun of 20.12.2026 on the same machine and data.

| Store | Runtime | Exact hit, active | Exact hit, exempt | Miss | 24 candidates, one by one | 24 candidates, one batch |
|---|---|---:|---:|---:|---:|---:|
| RandomAccess | .NET 10 | 4,099 | 7,207 | 6,767 | 158,865 | 167,088 |
| MemoryMapped | .NET 10 | 246.8 | 349.7 | 369.7 | 9,010 | 8,896 |
| ManagedArray | .NET 10 | 194.2 | 252.5 | 257.4 | 6,239 | 6,317 |
| SQLite | .NET 10 | 24,681 | 48,551 | 48,419 | 1,173,563 | 430,250 |
| RandomAccess | .NET Framework 4.7.2 | 4,152 | 7,599 | 8,686 | 219,617 | 207,123 |
| MemoryMapped | .NET Framework 4.7.2 | 371.0 | 598.4 | 619.6 | 15,231 | 14,967 |
| ManagedArray | .NET Framework 4.7.2 | 435.6 | 421.1 | 414.8 | 12,581 | 9,620 |
| SQLite | .NET Framework 4.7.2 | 38,409 | 81,074 | 76,309 | 1,796,717 | 446,953 |

No store allocates on a lookup except SQLite (480 B for an exact hit on .NET 10, 23,040 B for 24 candidates one by one). On disk a day is 237.3 MB in the binary day file and 297.3 MB in SQLite.

## Several processes on one day

`scenario readers`: 4 processes look the same day up for 5 s. Totals of the 4 processes; lookups per second are per process.

| Store | Linux .NET 10: PSS MB | Linux: lookups/s | Windows .NET 10: private MB | Windows: working set MB | Windows: lookups/s | Windows .NET Framework: private MB |
|---|---:|---:|---:|---:|---:|---:|
| RandomAccess | 51.2 | 558,399–568,200 | 52.1 | 141.7 | 36,195–38,625 | 83.1 |
| MemoryMapped | 285.7 | 2,551,776–2,564,486 | 48.7 | 434.3 | 1,755,997–1,758,433 | 84.9 |
| ManagedArray | 1,004.4 | 2,414,865–2,778,330 | 1,017.1 | 1,098.0 | 1,764,293–1,857,907 | 1,067.3 |
| SQLite | 105.5 | 39,398–40,335 | 96.7 | 200.5 | 8,035–8,374 | 133.4 |

The mapped day is one copy in the page cache, shared by the processes (Linux: about 71 MB of proportional set size each, about 270 MB of file pages mapped in each); the managed array puts about 240 MB on each process's heap. .NET 8 on Linux gives the same picture (PSS 293.2 MB mapped, 1,014.6 MB managed).

## Cold page cache

`scenario cold`: 1,000 lookups timed one by one right after the store opens. Linux (WSL 2) drops the guest's page cache before each row, so the Windows host may still cache the virtual disk: a lower bound on a cold read. Microseconds.

| Store | Runtime | Open ms | First | Median | p90 | p99 | Max | Warm median |
|---|---|---:|---:|---:|---:|---:|---:|---:|
| RandomAccess | Linux .NET 10 | 32.9 | 281.2 | 477.8 | 607.4 | 782.7 | 993.4 | 3.4 |
| MemoryMapped | Linux .NET 10 | 11.8 | 17,897.8 | 6.6 | 18.5 | 26,848.4 | 83,652.9 | 0.6 |
| ManagedArray | Linux .NET 10 | 466.3 | 9.6 | 1.6 | 2.2 | 3.5 | 61.0 | 0.5 |
| SQLite | Linux .NET 10 | 10.7 | 1,162.2 | 699.9 | 1,220.7 | 2,538.5 | 90,926.4 | 24.5 |
| RandomAccess | Linux .NET 8 | 24.5 | 213.7 | 381.2 | 470.0 | 635.9 | 800.0 | 2.3 |
| MemoryMapped | Linux .NET 8 | 14.1 | 10,762.7 | 4.7 | 11.4 | 4,993.6 | 10,801.8 | 0.6 |
| RandomAccess, uncached reads | Windows .NET 10 | 33.3 | 321.1 | 393.5 | 558.9 | 713.2 | 4,968.9 | 394.3 |

The mapped file's median is low, but its first lookups fault in large parts of the file: the tail reaches 27 ms at p99 on Linux .NET 10 and 5 ms on .NET 8, on the same machine, so it varies from run to run. [#461](https://github.com/milten89/OpenUrzednik.NET/issues/461) tries a random-access hint on the mapping. The managed array's cost moves into its open (the whole day is read, 466 ms). On Windows only `RandomAccess` with `FILE_FLAG_NO_BUFFERING` approximates a cold read; the other Windows rows stayed warm.

## Import (question 1, question 2)

A verified binary day file into each store, `ImportBenchmarks` (`--job short`).

| Target | .NET 10 | .NET 11 | .NET Framework 4.7.2 | Allocated (.NET 10) |
|---|---:|---:|---:|---:|
| Disk store, rename | 981.6 µs | 926.1 µs | 956.1 µs | 0 |
| Disk store, copy (same volume) | 82.4 ms | 86.7 ms | 92.4 ms | 160 B |
| Managed array | 157.0 ms | 147.3 ms | 451.9 ms | 238,654,216 B |
| SQLite, one transaction | 5,796.1 ms | 6,345.5 ms | 9,010.1 ms | 918,451,192 B |

The copy stays on one volume and may be a block clone, so it is a lower bound for a copy across disks.

## Cold-cache format (question 3)

A restore through the public API, `ColdFormatBenchmarks` (`--job short`): `OpenArchiveAsync` from the `.7z`, `OpenBinaryAsync` from the binary day file and from its compressed images.

| Format | Size MB | .NET 10 | .NET 11 | .NET Framework 4.7.2 | Allocated (.NET 10) |
|---|---:|---:|---:|---:|---:|
| Ministry's `.7z` | 249.7 | 22,430.7 ms | 23,362.0 ms | 35,217.6 ms | 20.65 MB |
| Binary day file | 237.3 | 548.3 ms | 547.7 ms | 839.5 ms | 1.21 MB |
| Binary day file, GZip | 236.9 | 1,325.1 ms | 1,322.4 ms | 3,097.9 ms | 1.69 MB |
| Binary day file, Brotli | 237.0 | 570.5 ms | 619.2 ms | n/a (.NET only) | 1.82 MB |

The hashes are random bytes: GZip and Brotli save 0.4 and 0.3 MB of 237.3 MB, and GZip doubles the restore. With a dropped cache on Linux (.NET 10, `scenario cold`), a restore from the binary day file took 333.5 ms cold and 274.7 ms warm, from the `.7z` 18,768.0 ms cold and 17,219.3 ms warm; the validator alone 389.9 ms cold and 183.1 ms warm.

## End to end

`scenario end-to-end`: a kept file to a checked day file, each run in a fresh process, 3 runs (range).

| Source | Runtime | Wall | Peak working set MB | Managed heap peak MB | Work folder peak MB |
|---|---|---:|---:|---:|---:|
| `.7z` | Linux .NET 10 | 17,586–18,778 ms | 143.4–145.6 | 74.3–75.0 | 486.9–487.0 |
| `.7z` | Linux .NET 8 | 18,566–21,012 ms | 142.5–143.9 | 75.0–75.3 | 486.4–487.0 |
| `.7z` | Windows .NET 10 | 24,024–24,428 ms | 117.4–117.6 | 74.4–74.9 | 487.0 |
| `.7z` | Windows .NET Framework 4.8 | 40,229–46,275 ms | 109.9–110.1 | 72.4 | 487.0 |
| Binary day file | Linux .NET 10 | 348–437 ms | 55.9–56.6 | 1.6–1.7 | 237.3 |
| Binary day file | Linux .NET 8 | 325–331 ms | 53.7–53.9 | 1.7 | 237.3 |
| Binary day file | Windows .NET 10 | 604–662 ms | 38.9–39.3 | 1.8 | 237.3 |
| Binary day file | Windows .NET Framework 4.8 | 865–1,288 ms | 33.8–33.9 | 3.7 | 237.3 |

A restore from the `.7z` needs about 487 MB of work space (the archive copy and the day file); from the binary day file, the day file only.

## Components

| Component | Result (.NET 10 unless stated) | Follow-up |
|---|---|---|
| JSON decoder, read buffer 16 / 64 (default) / 256 KiB | 2,116.0 / 993.3 / 701.4 ms; allocated 13.63 / 4.2 / 2.2 MB. .NET Framework 4.7.2: 9,436.1 / 4,741.4 / 4,678.6 ms | [#463](https://github.com/milten89/OpenUrzednik.NET/issues/463): default 256 KiB |
| 7z decode, archive file buffer × SharpCompress `ReaderOptions.BufferSize` | 80 KiB × default (today's callers): 20.73 s; 1 MiB × 256 KiB: 12.28 s; 1 MiB × 1 MiB: 12.46 s; every other combination of 4 / 80 / 1,024 KiB × default / 256 / 1,024 KiB: 19.60–20.92 s. .NET Framework 4.7.2: 26.19 s, 16.04 s, 16.77 s, 24.23–27.60 s | [#462](https://github.com/milten89/OpenUrzednik.NET/issues/462): 1 MiB file buffer and 256 KiB reader buffer |
| 7z path | Streamed into the decoder 22.35 s; extracted to disk first, then decoded 20.15 s; the LZMA decode alone 19.61 s. .NET Framework 4.7.2: 35.20 / 35.46 / 28.65 s | none: the decode is most of the cost |
| Memory-mapped day, cold first lookups | p99 26,848.4 µs on Linux .NET 10 (above) | [#461](https://github.com/milten89/OpenUrzednik.NET/issues/461): random-access hint |
| Hex, one hash (128 digits) | The BCL's decoder 10.36 ns, the polyfill's scalar loop 641.40 ns. .NET Framework 4.7.2 (the polyfill): 885.83 ns against 857.42 ns. No allocations | none |
| Binary day validator, whole file | 256.2 ms unbuffered, 275.6 ms with an 80 KiB buffer (926 and 861 MB/s); .NET Framework 4.7.2: 312.2 and 353.3 ms | none |
| Binary day writer, by batch 64 / 1,024 / 16,384 hashes | Active list first: 1,739.3 / 392.7 / 289.0 ms; exempt list first: 1,564.9 / 438.0 / 309.4 ms. .NET Framework 4.7.2, active first: 5,487.0 / 744.6 / 369.0 ms | none |
| Hash reader, active list, batch 64 / 4,096 | 64 KiB buffer (the default, 1,024 hashes): 69.67 / 70.55 ms; 256 KiB: 44.68 / 44.97 ms; batch 1 with 64 KiB: 111.54 ms. .NET Framework 4.7.2, 64 KiB: 160.22 / 153.11 ms; 256 KiB: 126.11 / 118.43 ms | [#466](https://github.com/milten89/OpenUrzednik.NET/issues/466): 256 KiB default |
| `WhiteListFlatFileHash` | `Equals` 1.561 ns, `CompareTo` equal 1.735 ns, neighbours 1.065 ns, prefix 4.043 ns, `FromBytes` 1.153 ns, `CopyTo` 3.010 ns; .NET Framework 4.7.2: 2.832 / 2.973 / 1.639 / 17.892 / 21.538 / 15.182 ns. No allocations | none |
| SHA-512 checksum | The JSON 1,157.5 ms (435 MB/s), the `.7z` 568.6 ms (439 MB/s); .NET Framework 4.7.2: 1,156.5 and 547.0 ms | none |
| Download from a local server (rerun of 20.12.2026) | `RestRequestExecutor.DownloadAsync` 205.1 ms (1,218 MB/s); `HttpClient` copy with 16 / 80 / 256 KiB buffers: 214.4 / 183.9 / 250.3 ms, within each other's error (`--job short`). .NET Framework 4.7.2: the executor 304.7 ms and 4.5 MB allocated, the `HttpClient` copies 837.6 / 401.1 / 287.6 ms and 226.7 / 134.1 / 1.8 MB. The client side costs a fraction of a second; the real host's network decides the download's time | none |

## .NET 11 against .NET 10

The library's `net10.0` build on .NET 11.0.1, for [#284](https://github.com/milten89/OpenUrzednik.NET/issues/284). Most results are within each other's error: the memory-mapped and managed-array lookups (246.8 against 243.3 ns for a mapped exact hit, rerun of 20.12.2026), the restores (548.3 against 547.7 ms from the binary day file), the decoder, the validator and the checksum. The differences beyond the error:

- Faster on .NET 11: the hash reader with batch 1 and a 16 KiB buffer (294.91 against 451.37 ms); the writer with batch 64 (1,553.9 against 1,739.3 ms).
- Slower on .NET 11: hex decoding through the BCL (18.61 against 10.36 ns per hash); the hash reader with a 16 KiB buffer and batch 64 or 4,096 (214.11 against 178.70 ms, 201.95 against 159.90 ms); the SQLite import (6,345.5 against 5,796.1 ms); a SQLite exact hit (41,534 against 24,681 ns, rerun of 20.12.2026).

## .NET Framework 4.7.2, 4.8 and 4.8.1

The three jobs run the same installed runtime (4.8.10011.0) and agree within their error on the lookups and the hash reader: for example a memory-mapped exact hit takes 371.0, 374.6 and 375.5 ns (rerun of 20.12.2026), and the hash reader with batch 4,096 and a 256 KiB buffer 118.43, 119.87 and 119.92 ms. Only the nanosecond-scale `WhiteListFlatFileHash` cases spread more between the jobs (`FromBytes` 21.538, 36.274 and 38.781 ns) on the same runtime. Later runs measure `net472` only, as [`benchmarks/README.md`](../../../benchmarks/README.md) plans.
