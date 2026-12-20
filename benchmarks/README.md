# Flat-file benchmarks

`OpenUrzednik.Benchmarks` measures how the White List flat file's days are stored and read ([#362](https://github.com/milten89/OpenUrzednik.NET/issues/362)), so [ADR-0027](../docs/adr/0027-white-list-flat-file-storage-and-lookup.md) can settle with numbers:

1. the disk store's read method: `RandomAccess` reads with the 64K prefix index, a memory-mapped file, or a managed array (the upper bound);
2. whether a SQLite store earns a package of its own;
3. the cold-cache format: the ministry's `.7z` or the library's binary day file.

It also measures the package's real pipeline through `InternalsVisibleTo`: the JSON decoder, the binary day writer and validator, the hash reader, `WhiteListFlatFileHash`, hex decoding, the 7z path, the archive checksum and the download. Published runs are indexed in [`docs/benchmarks/`](../docs/benchmarks/README.md).

The project is a console app in the solution: CI builds it for net8.0, net10.0 and net472 and never runs it, and it is never packed. `BenchmarkDotNet` and `Microsoft.Data.Sqlite` are referenced here and nowhere else.

## Requirements

- The .NET 11 SDK for `run`: `benchmarks/global.json` pins SDK 11.0.100, and BenchmarkDotNet builds each runtime's project below `benchmarks/`, so that file applies even when `run` starts from the repository root. `prepare`, `verify` and `scenario` also work with the .NET 10 SDK from the repository root, without the `net11.0` target (below).
- 7-Zip for the synthetic day's `.7z` (`7z`, `7zz` or `7za` on `PATH`, the default Windows install, or `OUN_BENCH_7Z`). Without it `prepare` builds no `.7z`, and `run` leaves out the cases that need one (the `SevenZip` restore, `SevenZipBenchmarks`, the `Archive` checksum), so the run still exits 0; the scenarios say what they skip.
- About 2 GB of disk for one data set (the JSON 503 MB, the `.7z` 250 MB, the binary day file 237 MB, the SQLite image 297 MB, the two compressed images, and the work files of a run), and 1 to 2 GB of memory for the in-memory store and the writer benchmark.
- .NET Framework 4.7.2 or later on Windows for the `net472`, `net48` and `net481` runs.

## Target frameworks

| Target | What it measures |
|---|---|
| `net10.0`, `net8.0` | The library's own builds for them. |
| `net11.0` | The library's `net10.0` build on the .NET 11 runtime (JIT, GC, BCL): what an app gets today without a library retarget. The numbers feed [#284](https://github.com/milten89/OpenUrzednik.NET/issues/284). |
| `net472`, `net48`, `net481` | The library's netstandard2.0 build on .NET Framework. |

`net11.0` is built only by a build started in `benchmarks/` with the .NET 11 SDK: `benchmarks/global.json` pins SDK 11.0.100 (`latestFeature`), so commands run from `benchmarks/` use it, while the repository root's `global.json` (SDK 10) and CI skip the target. The csproj also checks where the build started, because `dotnet format` run from the root loads projects with the newest SDK installed. BenchmarkDotNet 0.15.8, the latest stable version, doesn't know .NET 11 yet, so `run` turns a `--runtimes net11.0` into a job of its own (a CLI toolchain for that target; see `Infrastructure/BenchmarkRunner.cs`). That job takes only the `--job` preset, so `run` refuses `--iterationCount`, `--warmupCount`, `--launchCount`, `--invocationCount`, `--envVars`, `--affinity`, `--outliers` and the other job-shaping options together with a .NET 11 or later runtime: run `net11.0` in its own command with `--job`. With `--runtimes net11.0` alone, `--job` goes to that job and no job runs on the host. Remove all this once a stable BenchmarkDotNet lists `net11.0`.

.NET Framework 4.x is an in-place update on one CLR ([Microsoft Learn](https://learn.microsoft.com/dotnet/framework/install/versions-and-dependencies#remarks-for-version-45-and-later)), so `net472`, `net48` and `net481` run on the same installed runtime and differ only in compatibility quirks. The first published run measures all three. If they match, later runs keep only `net472`.

## Data

All commands read one prepared data set from the cache folder: `--cache <dir>`, else `OUN_BENCH_CACHE`, else `OpenUrzednik/benchmarks` under local application data (`%LOCALAPPDATA%` on Windows, `~/.local/share` on Linux). `--data synthetic|real` (or `OUN_BENCH_DATA`) picks the data set; the default is `synthetic`. Both options set the environment variables, so BenchmarkDotNet's child processes read the same data.

```bash
cd benchmarks
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- prepare --synthetic            # seed 362, scale 1
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- prepare --synthetic --scale 0.01  # a small day for a smoke run
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- prepare --real                 # today's file (Warsaw time)
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- prepare --real --date 2026-12-14 --refresh
```

- **Synthetic** (`prepare --synthetic [--seed N] [--scale 1.0]`): a day of the real file's shape and size. It has 3,349,272 active and 349,067 exempt random hashes, sorted and without duplicates, 1,510 valid masks and 5,000 rounds, written in the ministry's JSON layout at 136 bytes per hash, as in the real file. The same seed gives the same bytes on every runtime. Prepare writes the `.sha512sum` entry, the `.7z` with the ministry's switches (`7z a -t7z -m0=LZMA2 -md=32m -ms=on -mhc=on`), the binary day file through the package's `JsonDayDecoder`, and the images below. A full prepare took 231 s on the first machine, 208 s of it in 7-Zip.
- **Real** (`prepare --real [--date yyyy-MM-dd] [--refresh]`): downloads `https://wykazpodatnikowvat.mf.gov.pl/plikplaski/yyyyMMdd.7z` with a plain `HttpClient` and keeps the archive. The JSON and its `.sha512sum` come out of it through SharpCompress, and the binary day file through the package's `OpenArchiveAsync`. A day already prepared is reused; `--refresh` downloads it again. The real file holds pseudonymous hashes: it stays in the cache folder and is never committed. The ministry may limit downloads, so download only what a run needs.

Both build the same images from the binary day file: `queries.bin`, the known answers, with 65,536 hashes drawn from each list and 65,536 random hashes confirmed absent from both by a merge pass over the sorted lists (sets of equal size, far larger than the CPU caches, so a hit and a miss are measured alike); `day.sqlite`, the SQLite store; and `day.bin.gz` and `day.bin.br`, the compressed binary day file (Brotli only when prepared on .NET). The manifest is written last, so a data set without one counts as not prepared.

## Verify

```bash
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- verify
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net472 -- verify
```

`verify` checks every prototype store and every component before any number counts. The validator accepts the binary day file. The JSON decoder, the 7z path (streamed, and extracted first), the writer in both orders and the compressed images give back the same bytes. The checksum matches. The hash reader returns the file's hashes at every batch and buffer size. Every store finds each hit in its list, finds no miss, and returns the first hit of a batch. The hash struct, both hex decoders and every download method give the right answers too. Each benchmark repeats the checks it relies on in its global setup or after each iteration, and stops on a wrong answer.

## Run

`run` (the default command) is BenchmarkDotNet's switcher over every class. It takes BenchmarkDotNet's own arguments, and the results go to `artifacts/benchmarks/` in the repository.

```bash
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- run --filter '*Lookup*' --job short
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- run --filter '*' --job dry          # every benchmark once: a smoke test
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- run --filter '*' --job medium \
  --runtimes net10.0 net11.0 net8.0 net472 net48 net481 --exporters json markdown
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- run --list flat                     # the benchmarks' names
```

Quote the filter in bash, so the shell doesn't expand `*`. Without `--filter`, BenchmarkDotNet asks which classes to run. `--runtimes` builds and runs each runtime in its own process; a runtime that isn't installed fails its cases (net8.0 needs the .NET 8 runtime). Cases a machine can't run are filtered out, not failed: Brotli on .NET Framework, and the 7z cases when the data set has no `.7z`.

| Class | Question | What one operation is |
|---|---|---|
| `LookupBenchmarks` | 1, 2 | One lookup in each store (`Store`), warm: an exact hit of each list, a miss, and 24 candidates (all misses) one by one and in one batch (SQLite's batch is one `IN (…)` query per list). |
| `ImportBenchmarks` | 1, 2 | A verified binary day file into each store (`Target`): a rename, a copy, loading the managed arrays through the reader, a SQLite bulk insert in one transaction (journal and `synchronous` off, as the prototype store builds its image, so the insert time excludes durability). |
| `ColdFormatBenchmarks` | 3 | A restore through the public API (`Format`): `OpenArchiveAsync` from the `.7z`, `OpenBinaryAsync` from the binary day file, and from its GZip and Brotli images (ideas; Brotli on .NET only). |
| `JsonDecoderBenchmarks` | | `JsonDayDecoder`, JSON file to binary day file, by read buffer (16, 64, 256 KiB). |
| `BinaryWriterBenchmarks` | | `BinaryDayWriter` from memory, active or exempt list first, by batch. |
| `BinaryValidatorBenchmarks` | | `BinaryDayValidator` over the whole file, unbuffered or with an 80 KiB buffer. |
| `HashReaderBenchmarks` | | `WhiteListFlatFileHashReader` over the active list, by batch (1, 64, 4096) and buffer (16, 64, 256 KiB). |
| `HashStructBenchmarks` | | `Equals`, `CompareTo` (equal hashes, the worst case, and neighbours), the 16-bit prefix, `FromBytes`, `CopyTo`, per call. |
| `HexBenchmarks` | | One hash's 128 hex digits: what the decoder calls on this runtime (the BCL's on .NET 10 and later, the package's polyfill on net8.0 and .NET Framework) against the polyfill's scalar loop. |
| `SevenZipBenchmarks` | 3 | The `.7z` streamed into the decoder (the package's path), extracted to disk first and then decoded, and the LZMA decode alone. |
| `SevenZipTuningBenchmarks` | 3 | The LZMA decode alone by the archive file's read buffer (4, 80, 1,024 KiB) and SharpCompress's `ReaderOptions.BufferSize` (its default, 256, 1,024 KiB). |
| `ChecksumBenchmarks` | | SHA-512 of the JSON (checked against `.sha512sum`) and of the `.7z`. |
| `DownloadBenchmarks` | | The `.7z` from a minimal local HTTP/1.1 server (a `TcpListener` on port 0, serving from memory, so it holds its port from the start and costs the client side little) into a work file: `RestRequestExecutor.DownloadAsync` against an `HttpClient` copy with 16, 80 and 256 KiB buffers. Never the ministry's host. |

Every class has `[MemoryDiagnoser]` (allocated bytes and GC counts per operation) and the 95th percentile; the I/O classes add `MB/s`, `Mhash/s` and `Size MB` from the data set's sizes. The import, restore, decoder, writer and 7z classes take seconds per operation: `--job short` gives quick numbers, `--job medium` the ones to publish.

`ImportBenchmarks` `DiskCopy` copies the day file inside the cache folder by default: the same volume as the data set, and on ReFS, a Dev Drive or btrfs a copy can be a block clone, and the page cache holds both files, so the time is a lower bound. Set `OUN_BENCH_COPY_DIR` to a folder on another physical disk to time a real cross-volume copy; the benchmark makes the folder and removes its copies after each iteration.

## Scenarios

`scenario <name>` measures what BenchmarkDotNet can't, printing Markdown tables after an environment block. Redirect the output into a file to keep it with a run.

```bash
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- scenario end-to-end --runs 3
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- scenario readers --processes 4 --seconds 5 [--store MemoryMapped] [--prefault]
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- scenario cold [--store all] [--lookups 1000] [--drop-caches]
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- scenario all > scenario.md
```

- **end-to-end** (`--source archive|binary|all`, `--runs N`): a kept `.7z` or binary day file to a checked day file through `OpenArchiveAsync` or `OpenBinaryAsync`, each run in a fresh process. It reports the wall clock, the peak working set (`Process.PeakWorkingSet64`), the managed heap's peak and the bytes allocated, and the work folder's peak disk use. Disk use is taken twice: the folder's size sampled every 10 ms, and the drop of the volume's free space, which also counts files whose size the sampler can't read but also counts other processes' writes.
- **readers** (`--processes N`, `--store`, `--seconds`, `--prefault`): N processes look the same day up at once, one store at a time. Per process it reports the working set against private bytes (`WorkingSet64`, `PrivateMemorySize64`), and on Linux the split of the resident set (`RssAnon`, `RssFile`) and the proportional set size. That shows what the page cache shares between processes (memory-mapped, RandomAccess) and what each process holds alone (the in-memory store). `--prefault` touches every page of the mapping first, the worst case for the memory-mapped store.
- **cold** (`--store`, `--lookups`, `--drop-caches`): each lookup timed on its own right after a store opens (first, median, p90, p99, maximum), then the same lookups warm. With `--drop-caches` (below) it also times the validator and both restores cold, then warm.

### Cold page cache

- **Linux** (WSL 2 works): `--drop-caches` runs `sudo -n sh -c 'sync; echo 3 > /proc/sys/vm/drop_caches'` before each store and each step, so it needs passwordless sudo for that command. In WSL 2 it drops the Linux guest's cache, not the Windows host's: the virtual disk's file can still be cached by Windows, so a WSL cold read is a lower bound on a cold read from the disk.
- **Windows**: there is no drop without administrator tools. The cold scenario adds a RandomAccess row that opens the file with `FILE_FLAG_NO_BUFFERING` (sector-aligned reads into an aligned buffer, .NET only), so every read goes to the device. That only approximates a cold cache: the disk's own cache still answers, and the memory-mapped and in-memory rows stay warm. The validator and restore steps aren't timed cold on Windows; their warm times are BenchmarkDotNet's.

## Comparing runs

Run with `--exporters json`, then compare two runs (files or folders of `*-report-full*.json`) with [`compare.py`](compare.py):

```bash
uv run benchmarks/compare.py docs/benchmarks/2026-12-14-flat-file-storage/ artifacts/benchmarks/results/ --threshold 10
uv run benchmarks/compare.py base.json new.json --filter LookupBenchmarks --metrics mean,alloc
```

It matches benchmarks by class, method, parameters and runtime, prints the mean, the allocated bytes and the 99th percentile of each with the change in percent, and exits with 1 when a chosen metric grew by more than the threshold (default 10%). The 99th percentile comes from the actual workload iterations in the export, since BenchmarkDotNet's own statistics stop at P95. To show a change helps, run the same classes on the same machine before and after it, or against a stored run in `docs/benchmarks/`. Numbers from different machines don't compare.

## Adding a store

The prototype stores implement one internal interface, `Stores/IHashStore.cs`: `Find` (the list holding a hash, the active list first) and `FindFirst` (the first of the candidates found, in one call). Another library's lookup becomes one more `StoreKind` and one case in `HashStores.Open`. Give it an image in `prepare` if it needs one, and `verify`, the lookup benchmarks and the scenarios pick it up. Reference its package from this project only.
