## Scenario: profiles

- Date: 2026-12-22 04:50 +01:00
- OS: Ubuntu 26.04.1 LTS (X64)
- Runtime: .NET 8.0.34, X64
- Logical processors: 24
- Data set: real day 2026-12-14: 3,349,272 active, 349,067 exempt, 1,510 masks, 5,000 rounds (https://wykazpodatnikowvat.mf.gov.pl/plikplaski/20261214.7z)
- Data folder: ~/.local/share/OpenUrzednik/benchmarks/real

### Profiles: peak memory per store and per refresh, each in its own process, memory cap: none

| Kind | Variant | Open or run ms | Lookups/s | Peak working set MB | Peak commit MB | Working set MB | Private MB | RssAnon MB | RssFile MB | Managed allocated MB |
|---|---|--:|--:|--:|--:|--:|--:|--:|--:|--:|
| idle | - | 0.0 | - | 37.4 | 0.0 | 37.4 | 68.6 | 3.7 | 30.0 | 0.2 |
| store | Baseline | 6.0 | 1,501,825 | 312.8 | 0.0 | 77.4 | 116.2 | 42.2 | 31.1 | 38.1 |
| store | MemoryRandomAccess | 28.3 | 70,372 | 78.2 | 0.0 | 78.2 | 116.8 | 42.8 | 31.3 | 38.9 |
| store | BalancedMapped | 6.9 | 1,943,255 | 312.8 | 0.0 | 77.4 | 116.2 | 42.2 | 31.1 | 38.1 |
| store | BalancedMappedHint | 27.0 | 64,625 | 307.4 | 0.0 | 77.5 | 116.2 | 42.2 | 31.2 | 38.1 |
| store | SpeedMappedPrefetch | 173.9 | 2,472,395 | 313.1 | 0.0 | 77.9 | 116.6 | 42.6 | 31.1 | 38.6 |
| store | SpeedManagedArray | 400.4 | 2,266,182 | 316.2 | 0.0 | 316.2 | 390.9 | 280.0 | 31.7 | 276.6 |
| refresh | Balanced | 14,915.2 | - | 137.0 | 0.0 | 137.0 | 197.0 | 85.2 | 45.1 | 75.3 |
| refresh | Memory | 15,654.4 | - | 142.1 | 0.0 | 142.1 | 199.7 | 90.2 | 45.2 | 85.4 |
| refresh | Speed | 12,663.8 | - | 142.2 | 0.0 | 142.2 | 196.0 | 96.1 | 40.4 | 97.7 |

### Profiles: peak memory per store and per refresh, each in its own process, memory cap: 64 MiB (67.1 MB)

Stopped by hand at this point: under a cgroup cap the page cache of the mapped day file counts against the cap, so the capped rows depend on the kernel, not the runtime. The .NET 10 file has them.
