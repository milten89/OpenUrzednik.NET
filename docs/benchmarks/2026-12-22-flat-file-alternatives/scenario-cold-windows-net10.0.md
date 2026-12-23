## Scenario: cold

- Date: 2026-12-22 01:06 +01:00
- OS: Microsoft Windows 10.0.26300 (X64)
- Runtime: .NET 10.0.16, X64
- Logical processors: 24
- Data set: real day 2026-12-14: 3,349,272 active, 349,067 exempt, 1,510 masks, 5,000 rounds (https://wykazpodatnikowvat.mf.gov.pl/plikplaski/20261214.7z)
- Data folder: ~\AppData\Local\OpenUrzednik\benchmarks\real

### Cold cache: 1000 lookups each, timed one by one (Windows: uncached reads approximate a cold cache, other rows warm)

| Store | Cache | Open ms | First µs | Median µs | p90 µs | p99 µs | Max µs | Mean µs |
|---|---|---:|---:|---:|---:|---:|---:|---:|
| RandomAccess | as found | 1.1 | 12.1 | 7.3 | 13.1 | 22.5 | 50.8 | 8.0 |
| RandomAccess | warm |  | 3.5 | 6.5 | 12.1 | 19.5 | 109.8 | 7.3 |
| RandomAccess (uncached) | uncached | 33.4 | 300.3 | 344.1 | 483.7 | 603.9 | 719.9 | 355.8 |
| RandomAccess (uncached) | warm |  | 284.4 | 335.3 | 467.1 | 641.5 | 9,284.9 | 386.7 |
| MemoryMapped | as found | 0.3 | 5.9 | 457.7 | 972.9 | 1,474.7 | 6,072.9 | 547.0 |
| MemoryMapped | warm |  | 0.9 | 0.8 | 1.3 | 1.5 | 25.2 | 0.9 |
| ManagedArray | as found | 105.4 | 2.1 | 0.7 | 0.9 | 1.5 | 2.1 | 0.7 |
| ManagedArray | warm |  | 0.2 | 0.2 | 0.2 | 0.3 | 0.3 | 0.2 |
| Sqlite | as found | 0.3 | 33.6 | 503.9 | 792.9 | 1,108.2 | 2,088.1 | 506.8 |
| Sqlite | warm |  | 22.9 | 41.8 | 48.2 | 58.2 | 85.8 | 37.5 |
| BalancedMapped | as found | 6.1 | 8.1 | 2.8 | 3.9 | 7.1 | 12.5 | 2.8 |
| BalancedMapped | warm |  | 0.3 | 0.4 | 0.6 | 0.8 | 1.1 | 0.4 |
| BalancedMappedHint | as found | 0.3 | 2.0 | 2.5 | 3.3 | 4.5 | 7.6 | 2.4 |
| BalancedMappedHint | warm |  | 0.3 | 0.3 | 0.5 | 0.7 | 0.9 | 0.3 |

### Restore and validation, cold then warm

| Step | Cache | Wall ms |
|---|---|---:|
| (all) | - | not measured cold: needs --drop-caches (Linux); the warm times are BenchmarkDotNet's (BinaryValidatorBenchmarks, ColdFormatBenchmarks) |

