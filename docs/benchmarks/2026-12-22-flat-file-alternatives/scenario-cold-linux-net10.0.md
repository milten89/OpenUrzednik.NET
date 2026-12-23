## Scenario: cold

- Date: 2026-12-22 04:43 +01:00
- OS: Ubuntu 26.04.1 LTS (X64)
- Runtime: .NET 10.0.16, X64
- Logical processors: 24
- Data set: real day 2026-12-14: 3,349,272 active, 349,067 exempt, 1,510 masks, 5,000 rounds (https://wykazpodatnikowvat.mf.gov.pl/plikplaski/20261214.7z)
- Data folder: ~/.local/share/OpenUrzednik/benchmarks/real

### Cold cache: 1000 lookups each, timed one by one (page cache dropped before each row)

| Store | Cache | Open ms | First µs | Median µs | p90 µs | p99 µs | Max µs | Mean µs |
|---|---|---:|---:|---:|---:|---:|---:|---:|
| RandomAccess | cold | 24.6 | 237.3 | 405.1 | 587.3 | 702.8 | 6,186.6 | 424.9 |
| RandomAccess | warm |  | 2.7 | 1.6 | 2.6 | 6.6 | 17.5 | 2.0 |
| MemoryMapped | cold | 12.5 | 9,897.9 | 3.9 | 8.6 | 7,583.8 | 17,997.6 | 213.1 |
| MemoryMapped | warm |  | 0.6 | 0.5 | 0.8 | 1.3 | 41.4 | 0.5 |
| ManagedArray | cold | 284.1 | 3.1 | 0.8 | 1.0 | 1.3 | 29.5 | 0.8 |
| ManagedArray | warm |  | 0.1 | 0.2 | 0.3 | 0.4 | 0.6 | 0.2 |
| Sqlite | cold | 3.5 | 783.5 | 502.2 | 728.0 | 1,174.4 | 21,651.8 | 521.6 |
| Sqlite | warm |  | 15.4 | 16.5 | 17.9 | 26.8 | 45.6 | 14.8 |
| BalancedMapped | cold | 5.6 | 9,331.7 | 3.2 | 7.3 | 7,514.0 | 15,889.6 | 204.9 |
| BalancedMapped | warm |  | 0.6 | 0.2 | 0.5 | 0.9 | 13.5 | 0.3 |
| BalancedMappedHint | cold | 25.0 | 181.2 | 340.6 | 468.6 | 703.3 | 996.3 | 339.6 |
| BalancedMappedHint | warm |  | 0.8 | 0.6 | 0.9 | 1.3 | 1.7 | 0.6 |

### Restore and validation, cold then warm

| Step | Cache | Wall ms |
|---|---|---:|
| BinaryDayValidator | cold | 348.5 |
| BinaryDayValidator | warm | 137.1 |
| restore from .7z (OpenArchiveAsync) | cold | 13,033.0 |
| restore from .7z (OpenArchiveAsync) | warm | 13,069.8 |
| restore from binary (OpenBinaryAsync) | cold | 342.8 |
| restore from binary (OpenBinaryAsync) | warm | 208.0 |

