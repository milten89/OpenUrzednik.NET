## Scenario: all

- Date: 2026-12-14 17:09 +01:00
- OS: Microsoft Windows 10.0.26300  (X64)
- Runtime: .NET Framework 4.8.10011.0, X64
- Logical processors: 24
- Data set: real day 2026-12-14: 3,349,272 active, 349,067 exempt, 1,510 masks, 5,000 rounds (https://wykazpodatnikowvat.mf.gov.pl/plikplaski/20261214.7z)
- Data folder: ~\AppData\Local\OpenUrzednik\benchmarks\real

### End to end: a kept file to a checked day file (each run in a fresh process)

| Source | Run | Wall ms | Peak working set MB | Managed heap peak MB | Allocated MB | Work folder peak MB | Free-space drop MB | Day file MB |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| .7z (OpenArchiveAsync) | 1 | 46,275 | 109.9 | 72.4 | n/a | 487.0 | 488.8 | 237.3 |
| .7z (OpenArchiveAsync) | 2 | 40,229 | 110.0 | 72.4 | n/a | 487.0 | 481.3 | 237.3 |
| .7z (OpenArchiveAsync) | 3 | 41,077 | 110.1 | 72.4 | n/a | 487.0 | 487.0 | 237.3 |
| binary (OpenBinaryAsync) | 1 | 1,288 | 33.8 | 3.7 | n/a | 237.3 | 237.3 | 237.3 |
| binary (OpenBinaryAsync) | 2 | 892 | 33.9 | 3.7 | n/a | 237.3 | 237.3 | 237.3 |
| binary (OpenBinaryAsync) | 3 | 865 | 33.8 | 3.7 | n/a | 237.3 | 237.3 | 237.3 |

Peak working set: the child process's Process.PeakWorkingSet64 (its whole life, runtime start-up included). Allocated:
GC.GetTotalAllocatedBytes on .NET (n/a on .NET Framework). The free-space drop is the volume's, so other processes' writes count too.

### Readers: 4 processes looking the same day up for 5 s

| Store | Process | Working set MB | Private MB | WS - private MB | RssAnon MB | RssFile MB | PSS MB | Managed heap MB | Lookups/s |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| RandomAccess | 1 | 25.9 | 20.8 | 5.1 | n/a | n/a | n/a | 2.9 | 32,060 |
| RandomAccess | 2 | 25.9 | 20.8 | 5.1 | n/a | n/a | n/a | 2.9 | 32,984 |
| RandomAccess | 3 | 25.9 | 20.8 | 5.1 | n/a | n/a | n/a | 2.9 | 33,864 |
| RandomAccess | 4 | 25.9 | 20.8 | 5.1 | n/a | n/a | n/a | 2.9 | 31,805 |
| RandomAccess | **total** | **103.6** | **83.1** | | | | n/a | | |
| MemoryMapped | 1 | 100.6 | 21.2 | 79.4 | n/a | n/a | n/a | 2.1 | 1,070,348 |
| MemoryMapped | 2 | 100.6 | 21.2 | 79.4 | n/a | n/a | n/a | 2.1 | 1,070,346 |
| MemoryMapped | 3 | 100.6 | 21.2 | 79.4 | n/a | n/a | n/a | 2.1 | 1,070,346 |
| MemoryMapped | 4 | 100.6 | 21.2 | 79.4 | n/a | n/a | n/a | 2.1 | 1,069,816 |
| MemoryMapped | **total** | **402.5** | **84.9** | | | | n/a | | |
| ManagedArray | 1 | 267.6 | 267.6 | n/a | n/a | n/a | n/a | 239.3 | 1,181,783 |
| ManagedArray | 2 | 267.6 | 266.0 | 1.6 | n/a | n/a | n/a | 239.3 | 1,107,409 |
| ManagedArray | 3 | 267.6 | 267.5 | 0.1 | n/a | n/a | n/a | 239.3 | 1,137,268 |
| ManagedArray | 4 | 267.7 | 266.1 | 1.6 | n/a | n/a | n/a | 239.3 | 1,143,272 |
| ManagedArray | **total** | **1,070.6** | **1,067.3** | | | | n/a | | |
| Sqlite | 1 | 45.7 | 33.4 | 12.3 | n/a | n/a | n/a | 3.2 | 7,953 |
| Sqlite | 2 | 45.6 | 33.3 | 12.4 | n/a | n/a | n/a | 4.3 | 8,113 |
| Sqlite | 3 | 45.7 | 33.4 | 12.3 | n/a | n/a | n/a | 4.3 | 8,113 |
| Sqlite | 4 | 45.6 | 33.2 | 12.4 | n/a | n/a | n/a | 3.5 | 7,979 |
| Sqlite | **total** | **182.7** | **133.4** | | | | n/a | | |

Working set and private bytes: Process.WorkingSet64 and PrivateMemorySize64 of each child, sampled while all of them look up.
On Windows, WS - private approximates the shared pages each process maps; RssAnon, RssFile and PSS (Linux) come from /proc.

### Cold cache: 1000 lookups each, timed one by one (Windows: uncached reads approximate a cold cache, other rows warm)

| Store | Cache | Open ms | First µs | Median µs | p90 µs | p99 µs | Max µs | Mean µs |
|---|---|---:|---:|---:|---:|---:|---:|---:|
| RandomAccess | as found | 2.1 | 62.9 | 11.9 | 22.3 | 41.0 | 88.4 | 13.1 |
| RandomAccess | warm |  | 5.7 | 12.5 | 27.0 | 80.1 | 3,887.7 | 25.8 |
| RandomAccess (uncached) | - | n/a: the uncached reads need .NET | | | | | | |
| MemoryMapped | as found | 0.5 | 14.0 | 5.2 | 7.1 | 10.9 | 17.4 | 5.1 |
| MemoryMapped | warm |  | 0.8 | 1.1 | 1.5 | 1.9 | 2.5 | 1.1 |
| ManagedArray | as found | 531.3 | 2.8 | 1.0 | 1.4 | 3.1 | 4.2 | 1.1 |
| ManagedArray | warm |  | 0.6 | 0.5 | 0.8 | 1.1 | 42.4 | 0.6 |
| Sqlite | as found | 5.6 | 251.9 | 83.3 | 151.0 | 280.1 | 4,782.3 | 110.9 |
| Sqlite | warm |  | 112.2 | 89.5 | 151.8 | 220.3 | 2,615.2 | 102.9 |

### Restore and validation, cold then warm

| Step | Cache | Wall ms |
|---|---|---:|
| (all) | - | not measured cold: needs --drop-caches (Linux); the warm times are BenchmarkDotNet's (BinaryValidatorBenchmarks, ColdFormatBenchmarks) |

