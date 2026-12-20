## Scenario: all

- Date: 2026-12-14 14:34 +01:00
- OS: Ubuntu 26.04.1 LTS (X64)
- Runtime: .NET 8.0.34, X64
- Logical processors: 24
- Data set: real day 2026-12-14: 3,349,272 active, 349,067 exempt, 1,510 masks, 5,000 rounds (https://wykazpodatnikowvat.mf.gov.pl/plikplaski/20261214.7z)
- Data folder: /home/runner/.local/share/OpenUrzednik/benchmarks/real

### End to end: a kept file to a checked day file (each run in a fresh process)

| Source | Run | Wall ms | Peak working set MB | Managed heap peak MB | Allocated MB | Work folder peak MB | Free-space drop MB | Day file MB |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| .7z (OpenArchiveAsync) | 1 | 21,012 | 143.9 | 75.3 | 75.7 | 486.4 | 487.0 | 237.3 |
| .7z (OpenArchiveAsync) | 2 | 18,566 | 142.5 | 75.0 | 75.4 | 486.7 | 487.0 | 237.3 |
| .7z (OpenArchiveAsync) | 3 | 18,942 | 143.1 | 75.0 | 75.4 | 487.0 | 487.0 | 237.3 |
| binary (OpenBinaryAsync) | 1 | 331 | 53.9 | 1.7 | 1.5 | 237.3 | 237.3 | 237.3 |
| binary (OpenBinaryAsync) | 2 | 329 | 53.7 | 1.7 | 1.5 | 237.3 | 237.3 | 237.3 |
| binary (OpenBinaryAsync) | 3 | 325 | 53.9 | 1.7 | 1.5 | 237.3 | 237.3 | 237.3 |

Peak working set: the child process's Process.PeakWorkingSet64 (its whole life, runtime start-up included). Allocated:
GC.GetTotalAllocatedBytes on .NET (n/a on .NET Framework). The free-space drop is the volume's, so other processes' writes count too.

### Readers: 4 processes looking the same day up for 5 s

| Store | Process | Working set MB | Private MB | WS - private MB | RssAnon MB | RssFile MB | PSS MB | Managed heap MB | Lookups/s |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| RandomAccess | 1 | 40.0 | 80.2 | n/a | 7.1 | 29.4 | 14.9 | 3.5 | 559,799 |
| RandomAccess | 2 | 40.1 | 80.2 | n/a | 7.1 | 29.5 | 14.9 | 3.5 | 566,930 |
| RandomAccess | 3 | 40.2 | 80.2 | n/a | 7.1 | 29.6 | 14.9 | 3.5 | 562,019 |
| RandomAccess | 4 | 40.2 | 80.2 | n/a | 7.1 | 29.6 | 14.9 | 3.5 | 569,557 |
| RandomAccess | **total** | **160.4** | **320.7** | | | | **59.6** | | |
| MemoryMapped | 1 | 276.0 | 79.5 | 196.5 | 6.2 | 266.3 | 73.3 | 2.7 | 2,491,219 |
| MemoryMapped | 2 | 276.1 | 79.5 | 196.6 | 6.2 | 266.4 | 73.3 | 2.7 | 2,485,249 |
| MemoryMapped | 3 | 276.3 | 79.4 | 196.9 | 6.2 | 266.6 | 73.3 | 2.7 | 2,493,183 |
| MemoryMapped | 4 | 276.1 | 79.5 | 196.7 | 6.2 | 266.4 | 73.3 | 2.7 | 2,483,638 |
| MemoryMapped | **total** | **1,104.5** | **317.8** | | | | **293.2** | | |
| ManagedArray | 1 | 279.7 | 364.3 | n/a | 245.3 | 30.4 | 253.8 | 239.8 | 2,410,281 |
| ManagedArray | 2 | 279.6 | 364.4 | n/a | 245.3 | 30.4 | 253.8 | 239.8 | 2,865,172 |
| ManagedArray | 3 | 279.3 | 364.0 | n/a | 244.9 | 30.5 | 253.3 | 239.8 | 2,648,831 |
| ManagedArray | 4 | 279.6 | 364.3 | n/a | 245.3 | 30.5 | 253.7 | 239.8 | 2,816,808 |
| ManagedArray | **total** | **1,118.2** | **1,456.9** | | | | **1,014.6** | | |
| Sqlite | 1 | 58.7 | 100.2 | n/a | 17.9 | 35.7 | 28.8 | 8.7 | 40,733 |
| Sqlite | 2 | 58.5 | 100.2 | n/a | 17.9 | 35.5 | 28.8 | 7.4 | 40,452 |
| Sqlite | 3 | 58.6 | 100.2 | n/a | 17.9 | 35.5 | 28.8 | 6.9 | 40,362 |
| Sqlite | 4 | 58.8 | 100.2 | n/a | 17.9 | 35.7 | 28.9 | 4.7 | 39,886 |
| Sqlite | **total** | **234.6** | **400.8** | | | | **115.3** | | |

Working set and private bytes: Process.WorkingSet64 and PrivateMemorySize64 of each child, sampled while all of them look up.
On Windows, WS - private approximates the shared pages each process maps; RssAnon, RssFile and PSS (Linux) come from /proc.

### Cold cache: 1000 lookups each, timed one by one (page cache dropped before each row)

| Store | Cache | Open ms | First µs | Median µs | p90 µs | p99 µs | Max µs | Mean µs |
|---|---|---:|---:|---:|---:|---:|---:|---:|
| RandomAccess | cold | 24.5 | 213.7 | 381.2 | 470.0 | 635.9 | 800.0 | 347.5 |
| RandomAccess | warm |  | 4.3 | 2.3 | 3.4 | 7.8 | 18.4 | 2.6 |
| MemoryMapped | cold | 14.1 | 10,762.7 | 4.7 | 11.4 | 4,993.6 | 10,801.8 | 159.0 |
| MemoryMapped | warm |  | 0.9 | 0.6 | 1.0 | 1.3 | 21.5 | 0.6 |
| ManagedArray | cold | 320.8 | 4.1 | 1.1 | 1.5 | 1.9 | 37.6 | 1.1 |
| ManagedArray | warm |  | 0.4 | 0.6 | 0.9 | 1.2 | 20.5 | 0.6 |
| Sqlite | cold | 5.7 | 1,457.8 | 550.8 | 863.7 | 1,398.5 | 21,160.2 | 601.0 |
| Sqlite | warm |  | 23.2 | 21.4 | 24.5 | 42.5 | 59.9 | 19.5 |

### Restore and validation, cold then warm

| Step | Cache | Wall ms |
|---|---|---:|
| BinaryDayValidator | cold | 387.0 |
| BinaryDayValidator | warm | 183.1 |
| restore from .7z (OpenArchiveAsync) | cold | 19,591.0 |
| restore from .7z (OpenArchiveAsync) | warm | 18,903.7 |
| restore from binary (OpenBinaryAsync) | cold | 372.4 |
| restore from binary (OpenBinaryAsync) | warm | 276.9 |

