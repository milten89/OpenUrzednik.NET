## Scenario: all

- Date: 2026-12-14 14:37 +01:00
- OS: Microsoft Windows 10.0.26300 (X64)
- Runtime: .NET 10.0.16, X64
- Logical processors: 24
- Data set: real day 2026-12-14: 3,349,272 active, 349,067 exempt, 1,510 masks, 5,000 rounds (https://wykazpodatnikowvat.mf.gov.pl/plikplaski/20261214.7z)
- Data folder: ~\AppData\Local\OpenUrzednik\benchmarks\real

### End to end: a kept file to a checked day file (each run in a fresh process)

| Source | Run | Wall ms | Peak working set MB | Managed heap peak MB | Allocated MB | Work folder peak MB | Free-space drop MB | Day file MB |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| .7z (OpenArchiveAsync) | 1 | 24,428 | 117.4 | 74.4 | 74.6 | 487.0 | 487.9 | 237.3 |
| .7z (OpenArchiveAsync) | 2 | 24,253 | 117.4 | 74.9 | 74.6 | 487.0 | 487.8 | 237.3 |
| .7z (OpenArchiveAsync) | 3 | 24,024 | 117.6 | 74.9 | 74.6 | 487.0 | 487.7 | 237.3 |
| binary (OpenBinaryAsync) | 1 | 609 | 38.9 | 1.8 | 1.5 | 237.3 | 239.1 | 237.3 |
| binary (OpenBinaryAsync) | 2 | 604 | 38.9 | 1.8 | 1.5 | 237.3 | 238.9 | 237.3 |
| binary (OpenBinaryAsync) | 3 | 662 | 39.3 | 1.8 | 1.5 | 237.3 | 237.7 | 237.3 |

Peak working set: the child process's Process.PeakWorkingSet64 (its whole life, runtime start-up included). Allocated:
GC.GetTotalAllocatedBytes on .NET (n/a on .NET Framework). The free-space drop is the volume's, so other processes' writes count too.

### Readers: 4 processes looking the same day up for 5 s

| Store | Process | Working set MB | Private MB | WS - private MB | RssAnon MB | RssFile MB | PSS MB | Managed heap MB | Lookups/s |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| RandomAccess | 1 | 35.2 | 12.8 | 22.4 | n/a | n/a | n/a | 4.1 | 36,195 |
| RandomAccess | 2 | 34.9 | 12.6 | 22.4 | n/a | n/a | n/a | 4.1 | 36,565 |
| RandomAccess | 3 | 35.7 | 13.3 | 22.4 | n/a | n/a | n/a | 4.1 | 36,195 |
| RandomAccess | 4 | 35.8 | 13.4 | 22.4 | n/a | n/a | n/a | 4.1 | 38,625 |
| RandomAccess | **total** | **141.7** | **52.1** | | | | n/a | | |
| MemoryMapped | 1 | 108.7 | 12.3 | 96.4 | n/a | n/a | n/a | 3.3 | 1,758,391 |
| MemoryMapped | 2 | 108.5 | 12.1 | 96.4 | n/a | n/a | n/a | 3.3 | 1,758,433 |
| MemoryMapped | 3 | 108.6 | 12.2 | 96.4 | n/a | n/a | n/a | 3.3 | 1,758,431 |
| MemoryMapped | 4 | 108.5 | 12.1 | 96.4 | n/a | n/a | n/a | 3.3 | 1,755,997 |
| MemoryMapped | **total** | **434.3** | **48.7** | | | | n/a | | |
| ManagedArray | 1 | 274.5 | 254.3 | 20.2 | n/a | n/a | n/a | 240.0 | 1,857,907 |
| ManagedArray | 2 | 274.4 | 254.1 | 20.3 | n/a | n/a | n/a | 240.0 | 1,764,293 |
| ManagedArray | 3 | 274.6 | 254.5 | 20.1 | n/a | n/a | n/a | 240.0 | 1,835,625 |
| ManagedArray | 4 | 274.5 | 254.2 | 20.3 | n/a | n/a | n/a | 240.0 | 1,847,400 |
| ManagedArray | **total** | **1,098.0** | **1,017.1** | | | | n/a | | |
| Sqlite | 1 | 50.2 | 24.2 | 26.0 | n/a | n/a | n/a | 7.9 | 8,035 |
| Sqlite | 2 | 50.1 | 24.2 | 25.9 | n/a | n/a | n/a | 9.9 | 8,374 |
| Sqlite | 3 | 50.1 | 24.2 | 25.9 | n/a | n/a | n/a | 9.9 | 8,374 |
| Sqlite | 4 | 50.1 | 24.1 | 26.0 | n/a | n/a | n/a | 8.9 | 8,190 |
| Sqlite | **total** | **200.5** | **96.7** | | | | n/a | | |

Working set and private bytes: Process.WorkingSet64 and PrivateMemorySize64 of each child, sampled while all of them look up.
On Windows, WS - private approximates the shared pages each process maps; RssAnon, RssFile and PSS (Linux) come from /proc.

### Cold cache: 1000 lookups each, timed one by one (Windows: uncached reads approximate a cold cache, other rows warm)

| Store | Cache | Open ms | First µs | Median µs | p90 µs | p99 µs | Max µs | Mean µs |
|---|---|---:|---:|---:|---:|---:|---:|---:|
| RandomAccess | as found | 1.6 | 12.9 | 11.1 | 20.2 | 31.4 | 45.2 | 12.0 |
| RandomAccess | warm |  | 5.1 | 10.5 | 20.1 | 32.8 | 86.1 | 11.8 |
| RandomAccess (uncached) | uncached | 33.3 | 321.1 | 393.5 | 558.9 | 713.2 | 4,968.9 | 402.4 |
| RandomAccess (uncached) | warm |  | 352.0 | 394.3 | 543.8 | 669.1 | 779.2 | 390.5 |
| MemoryMapped | as found | 0.6 | 11.8 | 475.0 | 947.6 | 1,372.0 | 1,716.7 | 537.3 |
| MemoryMapped | warm |  | 0.7 | 0.7 | 1.1 | 1.5 | 25.2 | 0.8 |
| ManagedArray | as found | 187.8 | 3.4 | 1.1 | 1.4 | 1.7 | 3.4 | 1.1 |
| ManagedArray | warm |  | 0.5 | 1.1 | 1.6 | 2.3 | 79.3 | 1.1 |
| Sqlite | as found | 0.5 | 59.6 | 84.7 | 112.3 | 143.8 | 198.9 | 82.3 |
| Sqlite | warm |  | 38.8 | 76.2 | 109.6 | 134.7 | 870.5 | 77.9 |

### Restore and validation, cold then warm

| Step | Cache | Wall ms |
|---|---|---:|
| (all) | - | not measured cold: needs --drop-caches (Linux); the warm times are BenchmarkDotNet's (BinaryValidatorBenchmarks, ColdFormatBenchmarks) |

