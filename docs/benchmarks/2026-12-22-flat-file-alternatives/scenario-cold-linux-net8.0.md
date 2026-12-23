## Scenario: cold

- Date: 2026-12-22 06:17 +01:00
- OS: Ubuntu 26.04.1 LTS (X64)
- Runtime: .NET 8.0.34, X64
- Logical processors: 24
- Data set: real day 2026-12-14: 3,349,272 active, 349,067 exempt, 1,510 masks, 5,000 rounds (https://wykazpodatnikowvat.mf.gov.pl/plikplaski/20261214.7z)
- Data folder: ~/.local/share/OpenUrzednik/benchmarks/real

### Cold cache: 1000 lookups each, timed one by one (page cache dropped before each row)

| Store | Cache | Open ms | First µs | Median µs | p90 µs | p99 µs | Max µs | Mean µs |
|---|---|---:|---:|---:|---:|---:|---:|---:|
| RandomAccess | cold | 34.7 | 244.8 | 383.1 | 562.7 | 637.9 | 828.6 | 383.3 |
| RandomAccess | warm |  | 3.0 | 1.9 | 3.1 | 7.0 | 27.2 | 2.3 |
| MemoryMapped | cold | 6.6 | 10,673.7 | 3.9 | 8.4 | 8,131.1 | 17,645.0 | 221.3 |
| MemoryMapped | warm |  | 0.9 | 0.5 | 0.8 | 1.0 | 8.5 | 0.5 |
| ManagedArray | cold | 361.8 | 3.9 | 1.1 | 1.6 | 2.0 | 5.0 | 1.2 |
| ManagedArray | warm |  | 0.2 | 0.4 | 0.6 | 0.8 | 26.7 | 0.4 |
| Sqlite | cold | 3.7 | 844.5 | 490.8 | 754.0 | 1,033.3 | 1,808.4 | 504.6 |
| Sqlite | warm |  | 25.6 | 16.8 | 18.7 | 30.5 | 49.6 | 15.2 |
| BalancedMapped | cold | 3.8 | 8,784.0 | 3.3 | 7.2 | 7,955.8 | 13,489.8 | 204.4 |
| BalancedMapped | warm |  | 0.4 | 0.4 | 0.6 | 0.8 | 8.8 | 0.4 |
| BalancedMappedHint | cold | 26.2 | 233.4 | 353.3 | 496.7 | 729.9 | 8,575.8 | 361.0 |
| BalancedMappedHint | warm |  | 1.0 | 0.6 | 0.9 | 1.2 | 1.6 | 0.6 |

### Restore and validation, cold then warm

| Step | Cache | Wall ms |
|---|---|---:|
| BinaryDayValidator | cold | 377.6 |
| BinaryDayValidator | warm | 137.8 |
| restore from .7z (OpenArchiveAsync) | cold | 15,408.4 |
| restore from .7z (OpenArchiveAsync) | warm | 14,901.7 |
| restore from binary (OpenBinaryAsync) | cold | 307.2 |
| restore from binary (OpenBinaryAsync) | warm | 209.1 |

