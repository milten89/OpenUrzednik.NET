## Scenario: profiles

- Date: 2026-12-22 00:53 +01:00
- OS: Microsoft Windows 10.0.26300 (X64)
- Runtime: .NET 8.0.34, X64
- Logical processors: 24
- Data set: real day 2026-12-14: 3,349,272 active, 349,067 exempt, 1,510 masks, 5,000 rounds (https://wykazpodatnikowvat.mf.gov.pl/plikplaski/20261214.7z)
- Data folder: ~\AppData\Local\OpenUrzednik\benchmarks\real

### Profiles: peak memory per store and per refresh, each in its own process, memory cap: none

| Kind | Variant | Open or run ms | Lookups/s | Peak working set MB | Peak commit MB | Working set MB | Private MB | RssAnon MB | RssFile MB | Managed allocated MB |
|---|---|--:|--:|--:|--:|--:|--:|--:|--:|--:|
| idle | - | 0.0 | - | 30.2 | 8.7 | 29.9 | 8.5 | n/a | n/a | 0.9 |
| store | Baseline | 3.2 | 1,297,759 | 302.8 | 49.0 | 69.8 | 48.7 | n/a | n/a | 38.8 |
| store | MemoryRandomAccess | 4.9 | 209,533 | 70.7 | 49.1 | 70.4 | 48.8 | n/a | n/a | 39.6 |
| store | BalancedMapped | 3.3 | 2,180,024 | 300.8 | 48.9 | 69.9 | 48.6 | n/a | n/a | 38.8 |
| store | BalancedMappedHint | 3.4 | 2,345,217 | 300.8 | 48.9 | 69.9 | 48.6 | n/a | n/a | 38.8 |
| store | SpeedMappedPrefetch | 59.5 | 2,469,862 | 306.2 | 49.1 | 70.4 | 48.8 | n/a | n/a | 39.3 |
| store | SpeedManagedArray | 348.2 | 2,329,240 | 308.7 | 289.9 | 308.5 | 289.6 | n/a | n/a | 277.3 |
| refresh | Balanced | 15,124.3 | - | 114.6 | 88.1 | 114.3 | 87.8 | n/a | n/a | 76.3 |
| refresh | Memory | 14,560.9 | - | 118.3 | 92.4 | 117.7 | 91.3 | n/a | n/a | 85.9 |
| refresh | Speed | 11,462.1 | - | 125.7 | 106.0 | 120.5 | 96.2 | n/a | n/a | 98.4 |

### Profiles: peak memory per store and per refresh, each in its own process, memory cap: 64 MiB (67.1 MB)

Cap: Job Object: commit ≤ 64 MiB (JOB_OBJECT_LIMIT_PROCESS_MEMORY); the job refused JOB_OBJECT_LIMIT_WORKINGSET (error 1314, ERROR_PRIVILEGE_NOT_HELD), working set ≤ 64 MiB (SetProcessWorkingSetSizeEx on the child, QUOTA_LIMITS_HARDWS_MAX_ENABLE)

| Kind | Variant | Open or run ms | Lookups/s | Peak working set MB | Peak commit MB | Working set MB | Private MB | RssAnon MB | RssFile MB | Managed allocated MB |
|---|---|--:|--:|--:|--:|--:|--:|--:|--:|--:|
| idle | - | 0.0 | - | 29.9 | 7.9 | 29.6 | 7.8 | n/a | n/a | 0.9 |
| store | Baseline | 3.0 | 502,986 | 67.1 | 48.1 | 10.4 | 47.7 | n/a | n/a | 38.8 |
| store | MemoryRandomAccess | 4.6 | 215,828 | 67.1 | 49.0 | 66.8 | 47.9 | n/a | n/a | 39.6 |
| store | BalancedMapped | 3.3 | 711,239 | 67.1 | 48.1 | 10.6 | 47.7 | n/a | n/a | 38.8 |
| store | BalancedMappedHint | 3.6 | 661,407 | 67.1 | 48.0 | 10.4 | 46.9 | n/a | n/a | 38.8 |
| store | SpeedMappedPrefetch | 83.7 | 594,876 | 67.1 | 48.6 | 11.5 | 48.3 | n/a | n/a | 39.3 |
| store | SpeedManagedArray | failed: OutOfMemoryException (exit code 3) | | | 46.4 | | | | | |
| refresh | Balanced | failed: OutOfMemoryException (exit code 3) | | | 49.6 | | | | | |
| refresh | Memory | failed: OutOfMemoryException (exit code 3) | | | 52.4 | | | | | |
| refresh | Speed | failed: OutOfMemoryException (exit code 3) | | | 53.7 | | | | | |

### Profiles: peak memory per store and per refresh, each in its own process, memory cap: 128 MiB (134.2 MB)

Cap: Job Object: commit ≤ 128 MiB (JOB_OBJECT_LIMIT_PROCESS_MEMORY); the job refused JOB_OBJECT_LIMIT_WORKINGSET (error 1314, ERROR_PRIVILEGE_NOT_HELD), working set ≤ 128 MiB (SetProcessWorkingSetSizeEx on the child, QUOTA_LIMITS_HARDWS_MAX_ENABLE)

| Kind | Variant | Open or run ms | Lookups/s | Peak working set MB | Peak commit MB | Working set MB | Private MB | RssAnon MB | RssFile MB | Managed allocated MB |
|---|---|--:|--:|--:|--:|--:|--:|--:|--:|--:|
| idle | - | 0.0 | - | 29.9 | 8.4 | 29.6 | 8.1 | n/a | n/a | 0.9 |
| store | Baseline | 3.1 | 681,419 | 134.2 | 48.3 | 12.1 | 47.2 | n/a | n/a | 38.8 |
| store | MemoryRandomAccess | 4.6 | 207,766 | 70.4 | 49.1 | 70.1 | 48.1 | n/a | n/a | 39.6 |
| store | BalancedMapped | 3.3 | 971,786 | 134.2 | 48.4 | 11.4 | 47.3 | n/a | n/a | 38.8 |
| store | BalancedMappedHint | 3.5 | 957,616 | 134.2 | 48.4 | 11.9 | 47.3 | n/a | n/a | 38.8 |
| store | SpeedMappedPrefetch | 76.1 | 850,841 | 134.2 | 48.9 | 12.3 | 47.8 | n/a | n/a | 39.3 |
| store | SpeedManagedArray | failed: OutOfMemoryException (exit code 3) | | | 49.8 | | | | | |
| refresh | Balanced | 14,846.4 | - | 114.2 | 87.7 | 113.9 | 87.4 | n/a | n/a | 76.3 |
| refresh | Memory | 14,629.1 | - | 118.5 | 92.0 | 118.2 | 91.7 | n/a | n/a | 86.0 |
| refresh | Speed | 11,745.5 | - | 125.5 | 105.7 | 120.1 | 95.9 | n/a | n/a | 98.5 |

### Profiles: peak memory per store and per refresh, each in its own process, memory cap: 256 MiB (268.4 MB)

Cap: Job Object: commit ≤ 256 MiB (JOB_OBJECT_LIMIT_PROCESS_MEMORY); the job refused JOB_OBJECT_LIMIT_WORKINGSET (error 1314, ERROR_PRIVILEGE_NOT_HELD), working set ≤ 256 MiB (SetProcessWorkingSetSizeEx on the child, QUOTA_LIMITS_HARDWS_MAX_ENABLE)

| Kind | Variant | Open or run ms | Lookups/s | Peak working set MB | Peak commit MB | Working set MB | Private MB | RssAnon MB | RssFile MB | Managed allocated MB |
|---|---|--:|--:|--:|--:|--:|--:|--:|--:|--:|
| idle | - | 0.0 | - | 29.9 | 8.4 | 29.5 | 8.3 | n/a | n/a | 0.9 |
| store | Baseline | 3.1 | 1,262,371 | 268.4 | 48.6 | 37.0 | 47.5 | n/a | n/a | 38.8 |
| store | MemoryRandomAccess | 4.6 | 206,217 | 70.4 | 49.5 | 70.1 | 48.4 | n/a | n/a | 39.6 |
| store | BalancedMapped | 3.2 | 2,202,340 | 268.4 | 48.6 | 39.3 | 47.5 | n/a | n/a | 38.8 |
| store | BalancedMappedHint | 3.4 | 2,085,775 | 268.4 | 48.7 | 38.2 | 47.5 | n/a | n/a | 38.8 |
| store | SpeedMappedPrefetch | 62.8 | 2,396,154 | 268.4 | 48.6 | 36.6 | 48.2 | n/a | n/a | 39.3 |
| store | SpeedManagedArray | failed: OutOfMemoryException (exit code 3) | | | 50.0 | | | | | |
| refresh | Balanced | 14,374.6 | - | 114.4 | 88.4 | 114.1 | 88.1 | n/a | n/a | 76.3 |
| refresh | Memory | 14,529.5 | - | 117.9 | 92.0 | 117.2 | 90.3 | n/a | n/a | 85.9 |
| refresh | Speed | 11,635.8 | - | 125.4 | 105.6 | 120.4 | 97.0 | n/a | n/a | 98.4 |

Peak working set: Process.PeakWorkingSet64 (Linux VmHWM). Peak commit: Process.PeakPagedMemorySize64 (Windows: the peak of the
private bytes committed). The other columns are sampled at the child's end, after its work. A store's mapped pages count in its
working set (and RssFile) but are the shared page cache; Private and RssAnon are the store's own. Subtract the idle child's row
for what a variant adds to the runtime. Under a cap, a killed child's peak commit is the Job Object's PeakProcessMemoryUsed.

