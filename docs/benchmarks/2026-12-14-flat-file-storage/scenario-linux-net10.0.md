## Scenario: all

- Date: 2026-12-14 14:31 +01:00
- OS: Ubuntu 26.04.1 LTS (X64)
- Runtime: .NET 10.0.15, X64
- Logical processors: 24
- Data set: real day 2026-12-14: 3,349,272 active, 349,067 exempt, 1,510 masks, 5,000 rounds (https://wykazpodatnikowvat.mf.gov.pl/plikplaski/20261214.7z)
- Data folder: /home/runner/.local/share/OpenUrzednik/benchmarks/real

### End to end: a kept file to a checked day file (each run in a fresh process)

| Source | Run | Wall ms | Peak working set MB | Managed heap peak MB | Allocated MB | Work folder peak MB | Free-space drop MB | Day file MB |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| .7z (OpenArchiveAsync) | 1 | 18,778 | 145.6 | 74.4 | 74.9 | 486.9 | 487.0 | 237.3 |
| .7z (OpenArchiveAsync) | 2 | 17,952 | 145.6 | 75.0 | 74.9 | 487.0 | 490.0 | 237.3 |
| .7z (OpenArchiveAsync) | 3 | 17,586 | 143.4 | 74.3 | 74.7 | 487.0 | 487.0 | 237.3 |
| binary (OpenBinaryAsync) | 1 | 437 | 56.6 | 1.7 | 1.5 | 237.3 | 237.3 | 237.3 |
| binary (OpenBinaryAsync) | 2 | 355 | 55.9 | 1.6 | 1.5 | 237.3 | 237.3 | 237.3 |
| binary (OpenBinaryAsync) | 3 | 348 | 56.0 | 1.7 | 1.5 | 237.3 | 237.3 | 237.3 |

Peak working set: the child process's Process.PeakWorkingSet64 (its whole life, runtime start-up included). Allocated:
GC.GetTotalAllocatedBytes on .NET (n/a on .NET Framework). The free-space drop is the volume's, so other processes' writes count too.

### Readers: 4 processes looking the same day up for 5 s

| Store | Process | Working set MB | Private MB | WS - private MB | RssAnon MB | RssFile MB | PSS MB | Managed heap MB | Lookups/s |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| RandomAccess | 1 | 43.6 | 81.5 | n/a | 8.1 | 32.9 | 12.8 | 3.4 | 563,340 |
| RandomAccess | 2 | 43.8 | 81.5 | n/a | 8.1 | 33.0 | 12.8 | 3.4 | 558,399 |
| RandomAccess | 3 | 44.0 | 81.5 | n/a | 8.1 | 33.3 | 12.8 | 3.4 | 560,875 |
| RandomAccess | 4 | 44.1 | 81.5 | n/a | 8.1 | 33.4 | 12.8 | 3.4 | 568,200 |
| RandomAccess | **total** | **175.6** | **326.0** | | | | **51.2** | | |
| MemoryMapped | 1 | 280.4 | 80.8 | 199.7 | 7.3 | 270.4 | 71.4 | 2.6 | 2,556,706 |
| MemoryMapped | 2 | 280.6 | 80.7 | 199.9 | 7.3 | 270.6 | 71.4 | 2.6 | 2,564,486 |
| MemoryMapped | 3 | 280.5 | 80.8 | 199.7 | 7.3 | 270.5 | 71.4 | 2.6 | 2,551,776 |
| MemoryMapped | 4 | 280.7 | 80.8 | 199.9 | 7.3 | 270.7 | 71.4 | 2.6 | 2,564,013 |
| MemoryMapped | **total** | **1,122.3** | **323.1** | | | | **285.7** | | |
| ManagedArray | 1 | 283.2 | 365.2 | n/a | 245.8 | 34.3 | 251.1 | 239.8 | 2,655,904 |
| ManagedArray | 2 | 283.1 | 365.2 | n/a | 245.8 | 34.2 | 251.1 | 239.8 | 2,759,612 |
| ManagedArray | 3 | 283.2 | 365.1 | n/a | 245.8 | 34.3 | 251.1 | 239.8 | 2,414,865 |
| ManagedArray | 4 | 283.2 | 365.2 | n/a | 245.8 | 34.3 | 251.1 | 239.8 | 2,778,330 |
| ManagedArray | **total** | **1,132.8** | **1,460.7** | | | | **1,004.4** | | |
| Sqlite | 1 | 62.2 | 102.1 | n/a | 19.3 | 38.8 | 26.3 | 5.2 | 39,398 |
| Sqlite | 2 | 62.3 | 102.2 | n/a | 19.3 | 38.9 | 26.3 | 8.9 | 40,335 |
| Sqlite | 3 | 62.5 | 102.1 | n/a | 19.3 | 39.0 | 26.4 | 9.2 | 40,296 |
| Sqlite | 4 | 62.5 | 102.1 | n/a | 19.3 | 39.0 | 26.4 | 8.0 | 40,045 |
| Sqlite | **total** | **249.6** | **408.6** | | | | **105.5** | | |

Working set and private bytes: Process.WorkingSet64 and PrivateMemorySize64 of each child, sampled while all of them look up.
On Windows, WS - private approximates the shared pages each process maps; RssAnon, RssFile and PSS (Linux) come from /proc.

### Cold cache: 1000 lookups each, timed one by one (page cache dropped before each row)

| Store | Cache | Open ms | First µs | Median µs | p90 µs | p99 µs | Max µs | Mean µs |
|---|---|---:|---:|---:|---:|---:|---:|---:|
| RandomAccess | cold | 32.9 | 281.2 | 477.8 | 607.4 | 782.7 | 993.4 | 442.1 |
| RandomAccess | warm |  | 3.9 | 3.4 | 5.2 | 10.6 | 50.6 | 3.8 |
| MemoryMapped | cold | 11.8 | 17,897.8 | 6.6 | 18.5 | 26,848.4 | 83,652.9 | 817.4 |
| MemoryMapped | warm |  | 1.1 | 0.6 | 1.0 | 1.5 | 14.8 | 0.7 |
| ManagedArray | cold | 466.3 | 9.6 | 1.6 | 2.2 | 3.5 | 61.0 | 1.8 |
| ManagedArray | warm |  | 0.9 | 0.5 | 1.0 | 1.5 | 2.1 | 0.6 |
| Sqlite | cold | 10.7 | 1,162.2 | 699.9 | 1,220.7 | 2,538.5 | 90,926.4 | 888.4 |
| Sqlite | warm |  | 25.9 | 24.5 | 29.9 | 68.1 | 117.2 | 23.3 |

### Restore and validation, cold then warm

| Step | Cache | Wall ms |
|---|---|---:|
| BinaryDayValidator | cold | 389.9 |
| BinaryDayValidator | warm | 183.1 |
| restore from .7z (OpenArchiveAsync) | cold | 18,768.0 |
| restore from .7z (OpenArchiveAsync) | warm | 17,219.3 |
| restore from binary (OpenBinaryAsync) | cold | 333.5 |
| restore from binary (OpenBinaryAsync) | warm | 274.7 |

