## Scenario: profiles

- Date: 2026-12-22 01:24 +01:00
- OS: Ubuntu 26.04.1 LTS (X64)
- Runtime: .NET 10.0.16, X64
- Logical processors: 24
- Data set: real day 2026-12-14: 3,349,272 active, 349,067 exempt, 1,510 masks, 5,000 rounds (https://wykazpodatnikowvat.mf.gov.pl/plikplaski/20261214.7z)
- Data folder: ~/.local/share/OpenUrzednik/benchmarks/real

### Profiles: peak memory per store and per refresh, each in its own process, memory cap: none

| Kind | Variant | Open or run ms | Lookups/s | Peak working set MB | Peak commit MB | Working set MB | Private MB | RssAnon MB | RssFile MB | Managed allocated MB |
|---|---|--:|--:|--:|--:|--:|--:|--:|--:|--:|
| idle | - | 0.0 | - | 38.5 | 0.0 | 38.5 | 68.8 | 3.2 | 32.7 | 0.1 |
| store | Baseline | 9.4 | 1,359,086 | 315.3 | 0.0 | 79.9 | 117.1 | 42.8 | 34.1 | 38.1 |
| store | MemoryRandomAccess | 28.2 | 72,993 | 80.6 | 0.0 | 80.6 | 117.8 | 43.5 | 34.1 | 38.9 |
| store | BalancedMapped | 8.0 | 2,162,962 | 315.3 | 0.0 | 79.7 | 117.2 | 42.8 | 34.0 | 38.1 |
| store | BalancedMappedHint | 28.0 | 64,358 | 309.6 | 0.0 | 80.0 | 115.7 | 42.8 | 34.2 | 38.1 |
| store | SpeedMappedPrefetch | 149.6 | 2,493,514 | 315.6 | 0.0 | 80.3 | 116.2 | 43.3 | 33.9 | 38.6 |
| store | SpeedManagedArray | 343.4 | 2,825,926 | 318.7 | 0.0 | 318.7 | 391.7 | 280.6 | 34.6 | 276.6 |
| refresh | Balanced | 13,144.1 | - | 140.1 | 0.0 | 140.1 | 196.3 | 85.8 | 48.8 | 75.3 |
| refresh | Memory | 13,932.8 | - | 143.2 | 0.0 | 143.2 | 199.9 | 89.0 | 48.7 | 85.3 |
| refresh | Speed | 12,556.5 | - | 149.5 | 0.0 | 149.5 | 200.1 | 100.2 | 44.8 | 97.7 |

### Profiles: peak memory per store and per refresh, each in its own process, memory cap: 64 MiB (67.1 MB)

Cap: cgroup v2 through systemd-run --user --scope: MemoryMax=64M, MemorySwapMax=0

| Kind | Variant | Open or run ms | Lookups/s | Peak working set MB | Peak commit MB | Working set MB | Private MB | RssAnon MB | RssFile MB | Managed allocated MB |
|---|---|--:|--:|--:|--:|--:|--:|--:|--:|--:|
| idle | - | 0.0 | - | 38.4 | 0.0 | 38.4 | 68.2 | 3.2 | 32.6 | 0.1 |
| store | Baseline | killed: timed out | | |  | | | | | |
| store | MemoryRandomAccess | 30.1 | 3,272 | 79.9 | 0.0 | 79.9 | 117.3 | 43.5 | 33.4 | 38.9 |
| store | BalancedMapped | killed: timed out | | |  | | | | | |
| store | BalancedMappedHint | 98.1 | 3,349 | 97.2 | 0.0 | 79.2 | 116.6 | 42.7 | 33.4 | 38.1 |
| store | SpeedMappedPrefetch | killed: timed out | | |  | | | | | |
| store | SpeedManagedArray | failed: OutOfMemoryException (exit code 3) | | |  | | | | | |
| refresh | Balanced | failed: OutOfMemoryException (exit code 3) | | |  | | | | | |
| refresh | Memory | failed: OutOfMemoryException (exit code 3) | | |  | | | | | |
| refresh | Speed | failed: OutOfMemoryException (exit code 3) | | |  | | | | | |

### Profiles: peak memory per store and per refresh, each in its own process, memory cap: 128 MiB (134.2 MB)

Cap: cgroup v2 through systemd-run --user --scope: MemoryMax=128M, MemorySwapMax=0

| Kind | Variant | Open or run ms | Lookups/s | Peak working set MB | Peak commit MB | Working set MB | Private MB | RssAnon MB | RssFile MB | Managed allocated MB |
|---|---|--:|--:|--:|--:|--:|--:|--:|--:|--:|
| idle | - | 0.0 | - | 38.4 | 0.0 | 38.4 | 68.4 | 3.2 | 32.7 | 0.1 |
| store | Baseline | killed: timed out | | |  | | | | | |
| store | MemoryRandomAccess | 26.7 | 4,843 | 79.8 | 0.0 | 79.8 | 117.5 | 43.5 | 33.2 | 38.9 |
| store | BalancedMapped | killed: timed out | | |  | | | | | |
| store | BalancedMappedHint | 28.3 | 5,857 | 164.3 | 0.0 | 79.2 | 115.7 | 42.8 | 33.4 | 38.1 |
| store | SpeedMappedPrefetch | killed: timed out | | |  | | | | | |
| store | SpeedManagedArray | failed: OutOfMemoryException (exit code 3) | | |  | | | | | |
| refresh | Balanced | 23,979.6 | - | 135.5 | 0.0 | 135.5 | 196.5 | 86.5 | 43.5 | 75.3 |
| refresh | Memory | 22,416.4 | - | 136.9 | 0.0 | 136.9 | 200.3 | 89.0 | 42.4 | 85.3 |
| refresh | Speed | 14,377.3 | - | 143.9 | 0.0 | 142.3 | 200.4 | 98.4 | 39.3 | 97.7 |

### Profiles: peak memory per store and per refresh, each in its own process, memory cap: 256 MiB (268.4 MB)

Cap: cgroup v2 through systemd-run --user --scope: MemoryMax=256M, MemorySwapMax=0

| Kind | Variant | Open or run ms | Lookups/s | Peak working set MB | Peak commit MB | Working set MB | Private MB | RssAnon MB | RssFile MB | Managed allocated MB |
|---|---|--:|--:|--:|--:|--:|--:|--:|--:|--:|
| idle | - | 0.0 | - | 38.4 | 0.0 | 38.4 | 68.7 | 3.2 | 32.6 | 0.1 |
| store | Baseline | 5.6 | 28,315 | 298.7 | 0.0 | 79.1 | 117.0 | 42.7 | 33.4 | 38.1 |
| store | MemoryRandomAccess | 25.5 | 29,550 | 79.9 | 0.0 | 79.9 | 117.8 | 43.5 | 33.4 | 38.9 |
| store | BalancedMapped | 7.7 | 33,614 | 299.1 | 0.0 | 79.2 | 117.1 | 42.7 | 33.4 | 38.1 |
| store | BalancedMappedHint | 28.5 | 16,030 | 297.8 | 0.0 | 79.3 | 117.1 | 42.7 | 33.6 | 38.1 |
| store | SpeedMappedPrefetch | 181.0 | 29,775 | 298.1 | 0.0 | 79.6 | 117.6 | 43.3 | 33.4 | 38.6 |
| store | SpeedManagedArray | failed: OutOfMemoryException (exit code 3) | | |  | | | | | |
| refresh | Balanced | 24,088.8 | - | 134.8 | 0.0 | 134.8 | 195.9 | 83.8 | 45.4 | 75.3 |
| refresh | Memory | 20,472.8 | - | 139.2 | 0.0 | 139.2 | 200.6 | 89.0 | 44.7 | 85.3 |
| refresh | Speed | 13,240.4 | - | 146.5 | 0.0 | 146.5 | 200.3 | 100.1 | 41.8 | 97.7 |

Peak working set: Process.PeakWorkingSet64 (Linux VmHWM). Peak commit: Process.PeakPagedMemorySize64 (Windows: the peak of the
private bytes committed). The other columns are sampled at the child's end, after its work. A store's mapped pages count in its
working set (and RssFile) but are the shared page cache; Private and RssAnon are the store's own. Subtract the idle child's row
for what a variant adds to the runtime. Under a cap, a killed child's peak commit is the Job Object's PeakProcessMemoryUsed.

