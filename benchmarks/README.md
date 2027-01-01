# Flat-file benchmarks

`OpenUrzednik.Benchmarks` measures how the White List flat file's days are stored and read ([#362](https://github.com/milten89/OpenUrzednik.NET/issues/362)), so [ADR-0027](../docs/adr/0027-white-list-flat-file-storage-and-lookup.md) can settle with numbers:

1. the disk store's read method: `RandomAccess` reads with the 64K prefix index, a memory-mapped file, or a managed array (the upper bound);
2. whether a SQLite store earns a package of its own;
3. the cold-cache format: the ministry's `.7z` or the library's binary day file.

It also measures the package's real pipeline through `InternalsVisibleTo`: the JSON decoder, the binary day writer and validator, the hash reader, `WhiteListFlatFileHash`, hex decoding, the 7z path, the archive checksum and the download. With `OpenUrzednik.Benchmarks.ThirdParty` it compares the package with another offline White List library ([library comparison](#library-comparison), #465). Published runs are indexed in [`docs/benchmarks/`](../docs/benchmarks/README.md).

The project is a console app in the solution: CI builds it for net10.0 and net472 and never runs it, and it is never packed. `Microsoft.Data.Sqlite` is referenced here and nowhere else, and `System.IO.Hashing` (#464's XXH128) here and in the flat-file package (its checksums, ADR-0027); `BenchmarkDotNet` here and in `OpenUrzednik.Benchmarks.ThirdParty`, which CI builds for net10.0 and never runs either.

## Requirements

- The .NET 11 SDK for `run`: `benchmarks/global.json` pins SDK 11.0.100, and BenchmarkDotNet builds each runtime's project below `benchmarks/`, so that file applies even when `run` starts from the repository root. `prepare`, `verify` and `scenario` also work with the .NET 10 SDK from the repository root, without the `net11.0` target (below).
- 7-Zip for the synthetic day's `.7z` (`7z`, `7zz` or `7za` on `PATH`, the default Windows install, or `OUN_BENCH_7Z`). Without it `prepare` builds no `.7z`, and `run` leaves out the cases that need one (the `SevenZip` restore and repair, `SevenZipBenchmarks`, the `Archive` checksum), so the run still exits 0; the scenarios say what they skip.
- About 2 GB of disk for one data set (the JSON 503 MB, the `.7z` 250 MB, the binary day file 237 MB, the SQLite image 297 MB, the two compressed images, and the work files of a run), and 1 to 2 GB of memory for the in-memory store and the writer benchmark.
- .NET Framework 4.7.2 or later on Windows for the `net472`, `net48` and `net481` runs.

## Target frameworks

| Target | What it measures |
|---|---|
| `net10.0` | The library's own build for it. (2.0 dropped the library's `net8.0` build, #286; a .NET 8 app now gets its netstandard2.0 build, which this project can't measure on .NET 8.) |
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

`verify --alternatives` runs only the checks of the prototypes (`Alternatives/`, #464 and #505); plain `verify` runs them too. Each prototype is checked against the package's code or its step's baseline: the hash chains against the ministry's test pairs (`tests/…/Fixtures/20191121.json` and `dane_testowe.txt`, saved once from [gov.pl](https://www.gov.pl/attachment/7c2ce944-fc0c-4785-bf4b-59649be6f84d) into the cache folder or named by `OUN_BENCH_PAIRS`; without it that check is skipped), the JSON scanner against `day.bin` and damaged copies, the lookups against the known answers. The Eytzinger lookup builds its image once into `<data set>/alternatives/`.

## Run

`run` (the default command) is BenchmarkDotNet's switcher over every class. It takes BenchmarkDotNet's own arguments, and the results go to `artifacts/benchmarks/` in the repository.

```bash
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- run --filter '*Lookup*' --job short
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- run --filter '*' --job dry          # every benchmark once: a smoke test
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- run --filter '*' --job medium \
  --runtimes net10.0 net11.0 net472 net48 net481 --exporters json markdown
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- run --list flat                     # the benchmarks' names
```

Quote the filter in bash, so the shell doesn't expand `*`. Without `--filter`, BenchmarkDotNet asks which classes to run. `--runtimes` builds and runs each runtime in its own process; a runtime that isn't installed fails its cases. Cases a machine can't run are filtered out, not failed: Brotli on .NET Framework, the 7z cases when the data set has no `.7z`, and the #464 alternatives marked `[RunsOn]` for another runtime or for AVX2/AVX-512 hardware.

| Class | Question | What one operation is |
|---|---|---|
| `LookupBenchmarks` | 1, 2 | One lookup in each store (`Store`), warm: an exact hit of each list, a miss, and 24 candidates (all misses) one by one and in one batch (SQLite's batch is one `IN (…)` query per list). `LibraryDisk`, `LibraryDiskRandomAccess` (the same store with `ReadMethod = RandomAccess`, #480) and `LibraryMemory` are the package's own `WhiteListFlatFileDiskStore` and `WhiteListFlatFileMemoryStore` (#322), through their public `FindAsync`. |
| `CheckComparisonBenchmarks`, `PrepareComparisonBenchmarks` | #465 | The package's side of the [library comparison](#library-comparison), per profile (`Profile`): whole checks on the pairs `pairs` picked, and the day from download to a ready store. |
| `VerifierBenchmarks` | #322 | One check by the package's `WhiteListFlatFileVerifier` on each built-in store (`Store`): a NIP and an account at a bank without masks (one chain), at the bank with the most masks (one chain, then one per mask), and a NIP alone. |
| `ImportBenchmarks` | 1, 2 | A verified binary day file into each store (`Target`): a rename, a copy, each with the flush to the disk the package adds since #498 (`DiskRenameFlushed`: the just-written file flushed, then renamed; `DiskCopyFlushed`: the copy, then flushed), loading the managed arrays through the reader, a SQLite bulk insert in one transaction (journal and `synchronous` off, as the prototype store builds its image, so the insert time excludes durability), and the package's own `WhiteListFlatFileMemoryStore.ImportAsync` (`LibraryMemory`, #541: a day `OpenBinaryAsync` opened before the iteration, so only the store's load is timed, and `Allocated` is what the load allocates: the day's arrays (with #541, also its prefix indexes) and the reader's buffers; it uses only public API, so it runs on builds before #541 too). |
| `ColdFormatBenchmarks` | 3 | A restore through the public API (`Format`): `OpenArchiveAsync` from the `.7z`, `OpenBinaryAsync` from the binary day file, and from its GZip and Brotli images (ideas; Brotli on .NET only). |
| `RepairBenchmarks` | #554 | `WhiteListFlatFileRefresher.RepairAsync` of a day with a damaged block, from the disk archive store in each format (`Format`: the binary day file or the `.7z`) into the `WhiteListFlatFileDiskStore` that has the day open: the day decoded and checked as in `ColdFormatBenchmarks`, then the swap. Not measured yet. |
| `JsonDecoderBenchmarks` | | `JsonDayDecoder`, JSON file to binary day file, by read buffer (16, 64, 128, 256, 512 KiB). |
| `BinaryWriterBenchmarks` | | `BinaryDayWriter` from memory, active or exempt list first, by batch. |
| `BinaryValidatorBenchmarks` | | `BinaryDayValidator` over the whole file, unbuffered or with an 80 KiB buffer. |
| `HashReaderBenchmarks` | | `WhiteListFlatFileHashReader` over the active list, by batch (1, 64, 4096) and buffer (16, 64, 256 KiB). |
| `HashStructBenchmarks` | | `Equals`, `CompareTo` (equal hashes, the worst case, and neighbours), the 16-bit prefix, `FromBytes`, `CopyTo`, per call. |
| `HexBenchmarks` | | One hash's 128 hex digits: what the decoder calls on this runtime (the BCL's on .NET 10 and later, the table decoder on .NET Framework) against .NET's scalar loop as the package's polyfill had it before #482. |
| `PipelinedRefreshBenchmarks` | #487 | The package's refresh, `.7z` to a checked day file through `OpenArchiveAsync`, by decode path (`Decode`): the single stream (Balanced) and the pipelined decode with the JSON's SHA-512 inline (Speed; the client's internal `Pipeline` sets each). The run of 28.12.2026 also measured the SHA-512 on a thread of its own, since removed. `scenario end-to-end --decode single\|inline` gives each path's peak working set (`--decode` sets `DecodeMethod` whatever `--profile` says; without it the profile decides). |
| `SevenZipBenchmarks` | 3 | The `.7z` streamed into the decoder (the package's path), extracted to disk first and then decoded, and the LZMA decode alone. |
| `SevenZipTuningBenchmarks` | 3 | The LZMA decode alone by the archive file's read buffer (4, 80, 1,024 KiB) and SharpCompress's `ReaderOptions.BufferSize` (its default, 256, 1,024 KiB). |
| `ChecksumBenchmarks` | | SHA-512 of the JSON (checked against `.sha512sum`) and of the `.7z`. |
| `DownloadBenchmarks` | | The `.7z` from a minimal local HTTP/1.1 server (a `TcpListener` on port 0, serving from memory, so it holds its port from the start and costs the client side little) into a work file: `RestRequestExecutor.DownloadAsync` against an `HttpClient` copy with 16, 80 and 256 KiB buffers. Never the ministry's host. |
| `HashChainAlternatives` | #464 | One hash chain (5,000 rounds of SHA-512 + lowercase hex): the package's way, `TryHashData` with three hex encoders and the BCL's UTF-8 one, a reused `IncrementalHash` or `SHA512`, the .NET Framework providers (`Managed`, `Cng`, `Csp`), a fused managed SHA-512 that never leaves the 128-byte block, and the package's chain since #477 (`Package`: `IncrementalHash` on .NET, the fused SHA-512 on .NET Framework). |
| `MaskCandidateAlternatives` | #464, #478 | The 24 chains of an account in the busiest bank (23 masks; made-up masks on the synthetic day): one by one, on `Parallel.For`, and as 4- or 8-lane AVX2/AVX-512 multi-buffer SHA-512, alone and in parallel; `Package` runs the package's code in the verifier's order (the exact hash, then `HashChain.ComputeAll` over the candidates), `PackageSpeed` the same with the Speed profile's `HashChain.ComputeAllParallel` over every core (#479). |
| `LookupAlternatives` | #464 | One lookup (`Query`: an active hit, an exempt hit, a miss, 24 candidates) in the mapped `day.bin`: 8-byte pre-compare, branchless binary search, interpolation inside the bucket or over the whole list, the package's own `InterpolationSearch` (#481) on the same bucket, the index in memory, a 20- or 24-bit prefix index, an Eytzinger image. |
| `HashCompareAlternatives` | #464 | Per category: the order of neighbours and of equal hashes, equality (the struct against span, `ulong` and vector comparers), and the sort check with prefix counts of the whole active list. |
| `JsonDecodeAlternatives` | #464 | The JSON to `day.bin`: `JsonDayDecoder` (default buffer, and 256 KiB set explicitly; its own tokenizer since #483) against the hand-written scanner it came from, with four hex decoders; and one hash's hex alone (library, scalar, table, SSSE3). |
| `WriterAlternatives` | #464, #484 | The day file written from memory in the decoder's batches (1,024 hashes), active list first: the writer as it was before #484 (`Baseline`, one unbuffered write per batch) against the package's `BinaryDayWriter` since then (`Coalesced`: 1 MiB blocks at aligned offsets). #464's report also measured 4 MiB blocks, `PreallocationSize` with `RandomAccess` and write-through, which are no longer in the project. |
| `ArchiveChecksumAlternatives` | #464 | The `.7z` to a day file with the JSON's SHA-512 inline (the package), in a separate pass over an extracted file, or behind a bounded pipeline inline, on its own thread or not at all. |
| `SevenZipAlternatives` | #464 | The `.7z` to a day file through SharpCompress's archive API (the package), its `LzmaStream` straight over the packed stream, 7-Zip's own decoder (`7z e -so`, needs 7-Zip) and the pipelined chain (LZMA, SHA-512, scanner and write-behind on their own threads); and the LZMA2 decode alone per decoder (`DecodeRawLzma2Async` runs on .NET only: on .NET Framework it took two hours). |
| `ProfileLookupAlternatives` | #464 | One warm lookup in each profile's store: `RandomAccess` reads (Memory), the mapped file with and without #461's random-access hint (Balanced), the mapped file prefetched with the index in memory, and managed arrays (Speed). |
| `BlockHashAlternatives` | #505 | One block's checksum from memory by block size (4, 16, 64 KiB): XXH3-64, CRC-32 (`System.IO.Hashing`), CRC-32C (`BitOperations.Crc32C`, .NET only; and `System.IO.Hashing` 11.0's `Crc32ParameterSet.Crc32C`, `Crc32CLibrary`, #506) and XXH128 for scale. |
| `ProfileRefreshAlternatives` | #464 | Each profile's refresh, `.7z` to a day file: the package (Balanced), the same stream with 16 KiB buffers (Memory), and the pipelined chain with large buffers (Speed). Peak memory: `scenario profiles`; whole checks, full-core throughput and memory caps: `scenario checks`. |
| `WriteStallBenchmarks` | #548 | The diagnosis of the multi-second stalls in the cases that write the day file: the JSON decode at the default buffer and the binary day file's restore (`Source`), each with one change around the write (`Mode`), every iteration logged with its phases and the system's counters. Opt-in (`OUN_BENCH_STALLS=1`); see [Write stalls](#write-stalls). |

The integrity prototypes (a block table in the day file, in a sidecar, in two levels, full blocks; the SHA-256, SHA-512 and XXH128 validators of #464) and their benchmarks and scenario were removed after #506 put the block table in the format: their numbers stay in #464's and #505's reports under `docs/benchmarks/`.

Every class has `[MemoryDiagnoser]` (allocated bytes and GC counts per operation), the median and the 95th percentile; the I/O classes add `MB/s`, `Mhash/s` and `Size MB` from the data set's sizes. The import, restore, repair, decoder, writer and 7z classes take seconds per operation: `--job short` gives quick numbers, `--job medium` the ones to publish.

`ImportBenchmarks` `DiskCopy` and `DiskCopyFlushed` copy the day file inside the cache folder by default: the same volume as the data set, and on ReFS, a Dev Drive or btrfs a copy can be a block clone, and the page cache holds both files, so the time is a lower bound. `DiskRenameFlushed` makes its source file with the same copy, so on those file systems its flush can have little to write, a lower bound too. Set `OUN_BENCH_COPY_DIR` to a folder on another physical disk to time a real cross-volume copy; the benchmark makes the folder and removes its copies after each iteration.

## Scenarios

`scenario <name>` measures what BenchmarkDotNet can't, printing Markdown tables after an environment block. `--out <file>` also writes the output into that file, to keep it with a run.

```bash
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- scenario end-to-end --runs 3
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- scenario readers --processes 4 --seconds 5 [--store MemoryMapped] [--prefault]
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- scenario cold [--store all] [--lookups 1000] [--drop-caches]
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- scenario profiles [--lookups 4] [--drop-caches] [--cap 64,128,256]
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- scenario checks [--seconds 10] [--workers N] [--mode both] [--cap 64,128,256]
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- scenario all --out scenario.md
```

- **end-to-end** (`--source archive|binary|all`, `--runs N`, `--profile memory|balanced|speed`, #485; `--decode single|inline`, #487, the archive's decode method whatever the profile says): a kept `.7z` or binary day file to a checked day file through `OpenArchiveAsync` or `OpenBinaryAsync`, each run in a fresh process. It reports the wall clock, the peak working set (`Process.PeakWorkingSet64`), the managed heap's peak and the bytes allocated, and the work folder's peak disk use. Disk use is taken twice: the folder's size sampled every 10 ms, and the drop of the volume's free space, which also counts files whose size the sampler can't read but also counts other processes' writes.
- **readers** (`--processes N`, `--store`, `--seconds`, `--prefault`): N processes look the same day up at once, one store at a time. Per process it reports the working set against private bytes (`WorkingSet64`, `PrivateMemorySize64`), and on Linux the split of the resident set (`RssAnon`, `RssFile`) and the proportional set size. That shows what the page cache shares between processes (memory-mapped, RandomAccess) and what each process holds alone (the in-memory store). `--prefault` touches every page of the mapping first, the worst case for the memory-mapped store.
- **cold** (`--store`, `--lookups`, `--drop-caches`): each lookup timed on its own right after a store opens (first, median, p90, p99, maximum), then the same lookups warm. With `--store all` (the default) two #464 rows follow: the Balanced profile's mapped store without and with #461's hint (`BalancedMapped`, `BalancedMappedHint`). With `--drop-caches` (below) it also times the validator and both restores cold, then warm.
- **profiles** (`--lookups N`, `--drop-caches`; #464): each profile's store and refresh (`ProfileStore`, `RefreshProfile`) alone in a child process, after an idle child for the runtime's share. A store opens and looks every known hash up N times; a refresh turns the `.7z` into a day file once and checks it. It reports the open or run time, lookups per second, the peak working set, the peak commit (`PeakPagedMemorySize64`, Windows), and the working set, private bytes and Linux `RssAnon`/`RssFile` at the end. `--cap` runs every child under each memory cap (below). It isn't part of `all`.
- **checks** (`--seconds S`, `--warmup S`, `--workers N`, `--mode latency|full|both`, `--cap`; #464): whole checks per profile (`CheckProfile`), each profile and mode in a child process after an idle child. A check is the 24 chains of a made-up account at the busiest bank (made-up masks on the synthetic day) and one `FindFirst` of their hashes in the profile's store; each check uses a new account. Baseline: the baseline chain and ADR-0027's store. Memory: the package's chains on one thread in the verifier's order (#478: AVX-512, else AVX2 multi-buffer, else one chain at a time) and `RandomAccess` reads. Balanced: the same chains and the mapped day file. Speed: the package's Speed profile (#479: the candidates across every core in runs of an AVX2 pass, else of one chain) and the mapped day file. One check's digests are checked against the baseline chain's first. Latency mode runs one worker: mean, p50, p99 and maximum per check. Full-core mode runs N workers (default: the logical processors), each with its own store: checks per second and p99. Both report the child's memory as `profiles` does. It isn't part of `all`.


### Memory cap

`--cap 64,128,256` (MiB; `none` for an uncapped run, which runs first when the list leaves it out) runs each child of `profiles` and `checks` under each cap, one table per cap, and never the parent. A child that dies under the cap shows how (commit limit, OOM killer, `OutOfMemoryException`, timeout) and the run goes on; under a cap `checks` also compares checks per second with the uncapped run. The line under each table's title says which mechanism applied.

- **Windows**: a Job Object per child with a commit limit (`JOB_OBJECT_LIMIT_PROCESS_MEMORY`) and kill-on-close. The commit doesn't count a mapped file's pages, so the working set gets a hard maximum too: the job's `JOB_OBJECT_LIMIT_WORKINGSET`, or, where the job refuses it (error 1314 without the privilege, as for a normal user), `SetProcessWorkingSetSizeEx` with `QUOTA_LIMITS_HARDWS_MAX_ENABLE` on the child. The child waits for a line on its input until it's in the job, since a job doesn't count what a process committed before it joined. .NET sets its GC heap limit to 75 % of a job's commit limit, so a managed allocation can fail before the commit does.
- **Linux** (WSL 2): a cgroup v2 with `memory.max` and `memory.swap.max=0`, which charges the page cache the child faults in. It uses `systemd-run --user --scope -p MemoryMax=… -p MemorySwapMax=0` when a user manager runs (WSL 2 with `systemd=true`), else a cgroup in `/sys/fs/cgroup` made through `sudo -n`; with neither it fails before any child runs.

### Cold page cache

- **Linux** (WSL 2 works): `--drop-caches` runs `sudo -n sh -c 'sync; echo 3 > /proc/sys/vm/drop_caches'` before each store and each step, so it needs passwordless sudo for that command. In WSL 2 it drops the Linux guest's cache, not the Windows host's: the virtual disk's file can still be cached by Windows, so a WSL cold read is a lower bound on a cold read from the disk.
- **Windows**: there is no drop without administrator tools. The cold scenario adds a RandomAccess row that opens the file with `FILE_FLAG_NO_BUFFERING` (sector-aligned reads into an aligned buffer, .NET only), so every read goes to the device. That only approximates a cold cache: the disk's own cache still answers, and the memory-mapped and in-memory rows stay warm. The validator and restore steps aren't timed cold on Windows; their warm times are BenchmarkDotNet's.

## Comparing runs

Run with `--exporters json`, then compare two runs (files or folders of `*-report-full*.json`, one set of results each: a benchmark found twice stops it) with [`compare.py`](compare.py) (`--base-params NAME=VALUE` pairs one parameter value of the baseline with a run that lacks the parameter, as the [library comparison](#library-comparison) does):

```bash
uv run benchmarks/compare.py docs/benchmarks/2026-12-14-flat-file-storage/ artifacts/benchmarks/results/ --threshold 10
uv run benchmarks/compare.py base.json new.json --filter LookupBenchmarks --metrics mean,alloc
```

It matches benchmarks by class, method, parameters and runtime, prints the mean, the median, the allocated bytes and the 99th percentile of each with the change in percent, and exits with 1 when a chosen metric grew by more than the threshold (default 10%; `--metrics` picks from `mean`, `median`, `p99` and `alloc`, default `mean,p99,alloc`). The 99th percentile comes from the actual workload iterations in the export, since BenchmarkDotNet's own statistics stop at P95. To show a change helps, run the same classes on the same machine before and after it, or against a stored run in `docs/benchmarks/`. Numbers from different machines don't compare.

## Write stalls

In the overnight run of 27.12.2026 ([#546](../docs/benchmarks/2026-12-27-overnight/README.md)), most cases that write the 237 MB day file (`JsonDecoderBenchmarks`, the binary, GZip and Brotli restores of `ColdFormatBenchmarks`) had iterations that took several seconds more than the rest, up to 10 s, mostly several in a row ([#548](https://github.com/milten89/OpenUrzednik.NET/issues/548)). On .NET 10, the cases that write the file more slowly had none: the 16 KiB JSON decode (about 1.6 s per iteration) and the `.7z` restore (14 s), in that run's exports. Both affected classes already write to a new path in every iteration and delete the file in `[IterationCleanup]`, outside the measured time; the flush to the disk the package adds since #498 is inside it, as in the package. The tables now always show the median next to the mean (`FlatFileConfig`), and `compare.py` compares medians too, since a stall moves the mean and not the median.

`WriteStallBenchmarks` looks for the cause. It repeats the two writes that stalled most (`Source`): `JsonDecode`, `JsonDayDecoder` at its default buffer (as `JsonDecoderBenchmarks` with `BufferKiB=256`), and `BinaryRestore`, `OpenBinaryAsync` from `day.bin` (as `ColdFormatBenchmarks` with `Format=Binary`; the client's internal hook makes its work file a `FileStream` subclass that times the flush and the close, opened as the client opens it). Each case changes one thing around the write (`Mode`):

| Mode | What changes | A stall that stays or goes says |
|---|---|---|
| `Package` | Nothing: the control. | It should stall as in #546. |
| `NoDiskFlush` (restore only) | The flush to the disk (`FlushFileBuffers`) empties only the stream's buffer, and the file is deleted after the iteration as usual: mostly before the lazy writer reaches it, so most of the file is never written (inferred, not measured: `gap_disk_write_mb` shows how much was). | Gone: the flush waits for the device. Still there, in the writes: the file cache throttles the writer. |
| `LazyWrite` (restore only) | No flush to the disk and no delete until the launch ends: the lazy writer writes every file behind the run. | Stalls in the writes while the dirty cache is high: the file cache throttles the writer once the lazy writer falls behind the device. |
| `WriteThrough` (restore only) | The work file is opened with `FileOptions.WriteThrough`, so each write goes to the device. | Stays, in the writes: the device itself slows down, without the file cache. |
| `KeepFiles` | No file is deleted until the launch ends. | Gone: the delete (the file system freeing and trimming the clusters) slows the next write. Stays: the device or Defender. |
| `Cooldown5s`, `Cooldown30s` | 5 or 30 s with nothing from the benchmark after each iteration, outside the measured time. | Gone: a backlog that drains when the machine idles: the device's own write cache, the lazy writer, or Defender's scans of the earlier files. Only the run in a folder Defender excludes (below) tells those apart. |

The JSON decoder's writer flushes and opens its file itself, so `NoDiskFlush`, `LazyWrite` and `WriteThrough` run with the restore only (`FlatFileConfig` filters the other combinations out). `KeepFiles` and the cooldowns run with both. `KeepFiles` and `LazyWrite` keep 42 files (10 GB) per launch of the night's job and stop before the volume gets under 10 GB free.

The class is opt-in: `FlatFileConfig` drops it unless `OUN_BENCH_STALLS=1` is set, so `--filter '*'` leaves it out (one pass of its 11 cases with the night's job below writes about 220 GB). The written files go to the class's own folder, `work/WriteStallBenchmarks` in the data set (every benchmark class's work folder is now named after the class, not after BenchmarkDotNet's generated `Runnable_N`), and every launch empties it first, so files an interrupted launch kept go with the next one. Each launch then waits 60 s with nothing from the benchmark before its first write (`OUN_BENCH_STALL_PAUSE` seconds; 0 for none), so a case starts after the previous case's writes settled, and logs what the disk and Defender did in that pause.

Every iteration goes to a CSV in `artifacts/benchmarks/stalls/<run>/`, one per case and launch (`<Source>-<Mode>-<runtime>-<time>-<pid>.csv`), written as the run goes. A run is one `run` command: `OUN_BENCH_STALL_RUN` names it, else `run` names it after the time it started.

- **The header** (`#` lines): the run and the case; the work directory (a path under the local application data folder starts with `%LOCALAPPDATA%`, so a published log names no user's profile folder); the volume (file system, free and total space), the disk under it (model, bus, capacity) and Defender (real-time protection, and whether the folder is excluded: Windows shows the exclusions to administrators only, so a normal run logs "unknown" with the reason); the idle pause's disk writes and Defender CPU.
- **The write's phases** (`total_ms` is the benchmark method's body, which BenchmarkDotNet measures): the writes, the flush to the disk, the restore's check of the file before the close, the close, and the untimed check, delete and cooldown after it. The JSON decoder's flush is the time from its last write to the close, the only work between the two (inferred from `BinaryDayWriter`).
- **The free space** of the volume before the write (`free_gb`).
- **Windows performance counters** over the timed write, read through PDH with English counter names: Defender's engine (`MsMpEng`) CPU in seconds, the bytes written to the physical disks, their average write latency and queue, the file cache's dirty pages at the start and the end, the processors' busy time and clock against the nominal one (lower: power or thermal throttling). The `gap_*` columns hold Defender's CPU and the disk writes between the previous write and this one. A counter the machine doesn't have stays empty and is listed in the header; on another OS all of them are empty.

`uv run benchmarks/stalls.py [path ...]` summarizes them per run, never merging two: each run's machine from the headers, then per case the iterations, the stalls (more than twice the case's 25th percentile, `--factor`; each launch's first, cold write left out), and the median of every column over the normal and over the stalled iterations. A path is a run's folder, a folder of runs (the default, `artifacts/benchmarks/stalls`, is every run in it) or one CSV.

`OUN_BENCH_STALL_DIR=<folder>` writes the files to `<folder>/WriteStallBenchmarks` instead (emptied at every launch too); the case names in the logs then end with `-StallDir`.

### Overnight diagnosis

The night measures the cases on the cache folder's volume, then the cases that can't tell the device from Defender in a folder Defender excludes, then the same cases on the cache folder's volume again, right next to them and as a check of the night's drift. The excluded folder is on the same volume and disk as the cache folder, so only Defender differs.

**Before the night (the maintainer, as administrator, from the repository root).** A Defender exclusion is a change to the system that only the maintainer makes, and removes after the night; no agent sets one. The folder must be on the cache folder's volume (`C:` on the machine of #546):

```powershell
New-Item -ItemType Directory C:\oun-stalls
Add-MpPreference -ExclusionPath C:\oun-stalls
# The check: True when the folder is listed. The runs log "folder excluded: unknown" (they aren't elevated), so this file is the record.
# It holds only the check, not the exclusion list, and isn't published with the run.
New-Item -ItemType Directory -Force artifacts\benchmarks\stalls | Out-Null
(Get-MpPreference).ExclusionPath -contains 'C:\oun-stalls' | Out-File -Encoding utf8 artifacts\benchmarks\stalls\defender-check.txt
```

A trusted Dev Drive is the other way to the same answer, also a change to the system for the maintainer: Defender scans it in performance mode, after the file operation instead of during it ([Microsoft Learn](https://learn.microsoft.com/defender-endpoint/microsoft-defender-endpoint-antivirus-performance-mode)); `fsutil devdrv query <letter>:` as administrator shows its trust. It also changes the file system (ReFS, which the logs' header names), so the exclusion is the cleaner control.

**The night**, on an idle machine, from `benchmarks/` in a PowerShell window of the normal user, with the real data set prepared (the [#546 run](../docs/benchmarks/2026-12-27-overnight/README.md) used 2026-12-14). .NET 10 only: the cause is the operating system's or the disk's, which both runtimes share. BenchmarkDotNet writes the class's reports under the same names in every command, so each step moves them into its run's folder.

```powershell
$env:OUN_BENCH_STALLS = '1'
$job = '--data', 'real', '--job', 'medium', '--iterationCount', '30', '--exporters', 'json', 'markdown'
$runs = '..\artifacts\benchmarks\stalls'
$adjacent = '*WriteStallBenchmarks.Write(Source: *, Mode: Package)*', '*WriteStallBenchmarks.Write(Source: *, Mode: KeepFiles)*',
    '*WriteStallBenchmarks.Write(Source: *, Mode: Cooldown5s)*'

# 1. Every case on the cache folder's volume.
$env:OUN_BENCH_STALL_RUN = 'night-1-all'
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- run @job --filter '*WriteStallBenchmarks*'
Move-Item ..\artifacts\benchmarks\results "$runs\night-1-all\results"

# 2. Package, KeepFiles and Cooldown5s of both sources in the excluded folder.
$env:OUN_BENCH_STALL_RUN = 'night-2-excluded'
$env:OUN_BENCH_STALL_DIR = 'C:\oun-stalls'
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- run @job --filter $adjacent
Move-Item ..\artifacts\benchmarks\results "$runs\night-2-excluded\results"
Remove-Item Env:OUN_BENCH_STALL_DIR

# 3. The same cases on the cache folder's volume again: next to step 2, and the night's drift against step 1.
$env:OUN_BENCH_STALL_RUN = 'night-3-again'
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- run @job --filter $adjacent
Move-Item ..\artifacts\benchmarks\results "$runs\night-3-again\results"

uv run stalls.py $runs > "$runs\summary.md"
```

After the night, the maintainer removes the exclusion as administrator: `Remove-MpPreference -ExclusionPath C:\oun-stalls`, then `Remove-Item C:\oun-stalls`.

- **Cases**: step 1 runs 11 cases in this order: `JsonDecode` with `Package`, `KeepFiles`, `Cooldown5s`, `Cooldown30s`, then `BinaryRestore` with `Package`, `NoDiskFlush`, `LazyWrite`, `WriteThrough`, `KeepFiles`, `Cooldown5s`, `Cooldown30s`. Steps 2 and 3 run 6 each. `--job medium --iterationCount 30` is 2 launches of 30 iterations after 10 warm-ups: 84 writes per case with the jitting and the memory diagnoser's one in each launch. In #546, `--job medium` (about 50 writes per case) showed bursts in almost every case that writes the file fast.
- **Duration**: 3 h 17 min on 31.12.2026: step 1 2 h 11 min, step 2 32 min, step 3 34 min (the estimate was 3½ to 4 hours). A case without a cooldown takes 1 to 3 minutes of writes (the sanity runs of #548's preparation on 30.12.2026, one case each, `--job short`, not published: 0.4 to 1.1 s per write without a stall, 3.4 to 8.3 s with one) and 2 minutes of idle pauses (2 launches × 60 s); `Cooldown5s` adds 7 minutes (84 × 5 s), `Cooldown30s` 42 minutes; each command's build takes about 30 s.
- **Disk**: the night writes about 460 GB to the disk (1,932 writes of 237.7 MB), wear worth weighing on an SSD; `--iterationCount 15` (54 writes per case) brings it to about 300 GB and the night to about 2¾ hours. `KeepFiles` and `LazyWrite` need about 20 GB free (42 files and the 10 GB they leave). The logs' headers record the disk's model and capacity and the volume's free space; the write-up names them.

One of the sanity runs (`BinaryRestore` with `Package`, while other builds ran on the machine) stalled in 5 of 8 writes, 3.4 to 8.3 s, all in the flush, with a disk write latency of 11 to 33 ms against 0.2 to 1 ms, and Defender's engine used 0.8 to 3.9 s of CPU during each. That's indicative only: it fits the device and Defender alike. The night separates them:

| Cause | What the logs show |
|---|---|
| The device (its own write cache filling, or folding it back) | Step 2 stalls as steps 1 and 3 do: in the flush, with a high disk write latency. `WriteThrough` stalls in the writes. The cooldowns lose the stalls, `KeepFiles` keeps them, in both folders. |
| Defender scanning the new files | Step 2 loses the stalls (or most of them) that steps 1 and 3 have; its Defender CPU stays low. |
| The Windows file cache | `NoDiskFlush` stalls in the writes, or `LazyWrite` does while the dirty cache is high; `WriteThrough` doesn't stall. |
| The file system's delete | `KeepFiles` loses the stalls in both folders. |
| The processor (power or thermal) | The writes stretch with a low CPU clock and a low disk latency. |
| Drift over the night | Step 3's `Package` differs from step 1's: read steps 2 and 3 against each other, not against step 1. |

The night of 31.12.2026 ruled out Defender's scanning of the written file as the cause (the excluded folder stalled too; whether it adds to how often they happen isn't settled) and placed the stalls in the flush, with the disk's write latency up; the maintainer's hypothesis, the drive's own write cache filling, is not proven and the data only partly supports it ([the run](../docs/benchmarks/2026-12-31-write-stalls/README.md)).

## Library comparison

[#465](https://github.com/milten89/OpenUrzednik.NET/issues/465) compares the package with [PolishOpenData.BialaLista.Offline](https://www.nuget.org/packages/PolishOpenData.BialaLista.Offline/1.12.0) 1.12.0 (MIT licence, as is its dependency PolishOpenData.Core 1.12.0), the only other offline White List library #465 found on nuget.org (29.12.2026); #595 checked that it works and that its answers match the API's. Its public API is check-level only (`PrepareAsync`, `CheckAsync`, `CheckManyAsync`), so the comparison measures whole checks and the preparation of a day, not lookups behind `IHashStore`. The run of 31.12.2026 is in [`docs/benchmarks/2026-12-31-offline-library-comparison`](../docs/benchmarks/2026-12-31-offline-library-comparison/README.md).

A Dependabot update of PolishOpenData.BialaLista.Offline changes what this comparison measures (the library's code, and the SharpCompress version it brings): after it merges, open an issue to rerun the comparison (the `benchmarker` agent).

The library depends on SharpCompress 1.0.0 (unlisted on nuget.org), which replaces the package's 0.51.0 in any project that references both, and the package's 7z code didn't build against it (checked with its 0.50.x code, #465). So its side has a project of its own, `OpenUrzednik.Benchmarks.ThirdParty` (net10.0 only), which references the library and BenchmarkDotNet and nothing of ours, and compiles in this project's data set, runner, child processes, loopback server and comparison files (`Comparison/`). `Directory.Packages.props` pins the library's version, and Dependabot leaves it alone: a new version goes with a new run.

The package's side runs every profile (`Profile`: Memory, Balanced, Speed): the profile in the options of the download client, the refresher and the verifier, and the disk store's read method as the dependency injection package picks it (file reads for Memory, the mapped file otherwise). The library has one way to run. Both sides have a class of the same name with the same methods, so [`compare.py`](compare.py) pairs each profile with the library's results through `--base-params Profile=<profile>`:

| Class | What one operation is |
|---|---|
| `CheckComparisonBenchmarks` | One whole check of a NIP and an account, input validation included (the package's verifier validates the strings it gets; the library's side parses them with `Nip.Parse` and `Nrb.Parse` in each operation): a listed pair (`CheckListed`), a made-up account at the bank with the most masks (`CheckMissAtMaskedBank`: one chain, then one per mask, nothing found), and a pair found through a virtual-account mask (`CheckVirtualHit`). `CheckMany` checks 1,024 pairs (every pair of `comparison.txt`, repeated) spread over the cores and reports the time per check: the library's `CheckManyAsync`, which uses `Parallel.For`, and `Parallel.For` over the package's verifier, which has no batch method. The package's day is imported into a disk store; the library uses its index of the day, built by the first run from the data set's `.7z` and kept in `<data set>/thirdparty/PolishOpenData.BialaLista.Offline-<version>/`. |
| `PrepareComparisonBenchmarks` | The day from download to a ready store, in an empty folder: the package's `WhiteListFlatFileRefresher.RefreshAsync` (download, decode and check, import into the disk store; no archive store) and the library's `PrepareAsync` (download, check and decode, write its index). Both download the data set's `.7z` from the loopback server of `DownloadBenchmarks`, through a handler that refuses every other request, so the network stays out of the numbers and the ministry's host is never asked. `Allocated` is what one preparation allocates. |

The library and the package's download client run on a clock fixed on the data set's day, so a kept data set stays usable: the library refuses a day more than 30 days before its today, and the package's download client, which the refresher uses, checks the day against its today too. The package's verifier reads its clock only for its metrics and keeps the default one.

### Memory and disk

`memory` measures what BenchmarkDotNet doesn't: the peak working set and the store's size on disk. For each variant (each profile of the package; the library's one way, `Default`), a child process prepares the day into an empty folder, and a second child opens the store the first left there and checks every pair of `comparison.txt` once and the 1,024-pair batch once. Each row gives the step's time (the process's start and the data set's opening left out), the child's peak working set (`Process.PeakWorkingSet64`), private bytes at its end, the bytes it allocated (on .NET) and the size of the store folder: the package's day file, or the library's index. The parent serves the archive over loopback, so its bytes aren't in a child's memory. The output is one Markdown table; `--out <file>` also writes it to a file.

```bash
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- memory --data real [--profile all|memory|balanced|speed] [--out package-memory.md]
dotnet run -c Release --project OpenUrzednik.Benchmarks.ThirdParty -- memory --data real [--out library-memory.md]
```

### Pairs

The day's file holds only hashes, so a listed pair can't come from it. `pairs` reads a candidate file with one `[label;]nip;account` per line (digits only, `#` for a comment): `--candidates <file>`, else `OUN_BENCH_CHECK_PAIRS`, else `check-pairs.txt` in the cache folder. Keep it there with the data, never in the repository. `pairs` skips an account whose ISO 13616 check digits (mod 97) fail, and says so: the package checks only an account's shape, while the library's `Nrb.Parse` refuses such an account, which would stop the library's side in its global setup. The package's verifier (Balanced) checks every other pair on the data set's day. The first pair on the active list without a mask becomes the listed pair, the first found through a mask the virtual-account hit, and the miss is a made-up NIP with a made-up account at the bank with the most masks, as in `VerifierBenchmarks`. `pairs` writes these three, then every other candidate the package can check, with the package's answers, to `comparison.txt` in the data set's folder. Nothing calls the White List API: each side checks every pair of the file in its global setup and stops when an answer differs. The candidates must be on the list on the data set's day. The pairs #595 checked against the API on 30.12.2026 (large companies' published accounts and two banks' virtual-account masks) give the same answers on the real data set's day, 14.12.2026.

```bash
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- pairs --data real [--candidates <file>]
```

### Overnight run

Run both sides on an idle machine from `benchmarks/` (the .NET 11 SDK, as `run` needs), one after the other, with the same job and runtime:

```bash
cd benchmarks
dotnet run -c Release --project OpenUrzednik.Benchmarks -f net10.0 -- prepare --real --date 2026-12-14     # reuses a prepared day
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

`compare.py` then shows the library's numbers against each profile's; its exit code means nothing here. The library's first check run builds its index (one `PrepareAsync`), and the index stays for later runs. A run killed in the middle leaves folders under `<data set>/work`; the next run deletes them as it starts: `run` the library stores' `library-…` folders, `memory` its own `memory-…` folders, and each prepare class, in its setup, its iteration folders. The package's side also runs on .NET Framework (`--runtimes net10.0 net472`); the library's side doesn't, since this comparison builds only its net10.0 side.

## Adding a store

The prototype stores implement one internal interface, `Stores/IHashStore.cs`: `Find` (the list holding a hash, the active list first) and `FindFirst` (the first of the candidates found, in one call). Another library's lookup becomes one more `StoreKind` and one case in `HashStores.Open`; a library that keeps its lookup internal gets a comparison of whole checks instead ([library comparison](#library-comparison)). Give it an image in `prepare` if it needs one, and `verify`, the lookup benchmarks and the scenarios pick it up. Reference its package from this project only.
