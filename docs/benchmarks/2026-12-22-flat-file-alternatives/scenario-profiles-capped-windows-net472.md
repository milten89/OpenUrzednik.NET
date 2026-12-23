## Scenario: profiles

- Date: 2026-12-22 01:02 +01:00
- OS: Microsoft Windows 10.0.26300  (X64)
- Runtime: .NET Framework 4.8.10011.0, X64
- Logical processors: 24
- Data set: real day 2026-12-14: 3,349,272 active, 349,067 exempt, 1,510 masks, 5,000 rounds (https://wykazpodatnikowvat.mf.gov.pl/plikplaski/20261214.7z)
- Data folder: ~\AppData\Local\OpenUrzednik\benchmarks\real

### Profiles: peak memory per store and per refresh, each in its own process, memory cap: none

| Kind | Variant | Open or run ms | Lookups/s | Peak working set MB | Peak commit MB | Working set MB | Private MB | RssAnon MB | RssFile MB | Managed allocated MB |
|---|---|--:|--:|--:|--:|--:|--:|--:|--:|--:|
| idle | - | 0.0 | - | 22.6 | 17.9 | 22.6 | 17.9 | n/a | n/a | n/a |
| store | Baseline | 8.0 | 1,278,991 | 324.7 | 94.3 | 91.5 | 92.9 | n/a | n/a | n/a |
| store | MemoryRandomAccess | 8.4 | 178,837 | 92.2 | 94.3 | 92.1 | 93.7 | n/a | n/a | n/a |
| store | BalancedMapped | 7.5 | 1,986,663 | 322.6 | 94.8 | 91.5 | 92.9 | n/a | n/a | n/a |
| store | BalancedMappedHint | 7.3 | 2,160,408 | 322.7 | 94.8 | 91.6 | 92.9 | n/a | n/a | n/a |
| store | SpeedMappedPrefetch | 62.0 | 2,090,947 | 329.2 | 94.8 | 92.2 | 93.4 | n/a | n/a | n/a |
| store | SpeedManagedArray | 230.1 | 2,529,700 | 311.7 | 314.2 | 310.9 | 313.1 | n/a | n/a | n/a |
| refresh | Balanced | 19,885.6 | - | 106.3 | 98.8 | 104.7 | 96.7 | n/a | n/a | n/a |
| refresh | Memory | 22,887.1 | - | 107.5 | 100.0 | 106.0 | 97.9 | n/a | n/a | n/a |
| refresh | Speed | 15,690.9 | - | 119.5 | 114.5 | 119.4 | 112.4 | n/a | n/a | n/a |

### Profiles: peak memory per store and per refresh, each in its own process, memory cap: 64 MiB (67.1 MB)

Cap: Job Object: commit ≤ 64 MiB (JOB_OBJECT_LIMIT_PROCESS_MEMORY); the job refused JOB_OBJECT_LIMIT_WORKINGSET (error 1314, ERROR_PRIVILEGE_NOT_HELD), working set ≤ 64 MiB (SetProcessWorkingSetSizeEx on the child, QUOTA_LIMITS_HARDWS_MAX_ENABLE)

| Kind | Variant | Open or run ms | Lookups/s | Peak working set MB | Peak commit MB | Working set MB | Private MB | RssAnon MB | RssFile MB | Managed allocated MB |
|---|---|--:|--:|--:|--:|--:|--:|--:|--:|--:|
| idle | - | 0.0 | - | 22.6 | 17.9 | 22.6 | 17.9 | n/a | n/a | n/a |
| store | Baseline | failed: OutOfMemoryException (exit code 3) | | | 62.9 | | | | | |
| store | MemoryRandomAccess | failed: OutOfMemoryException (exit code 3) | | | 62.9 | | | | | |
| store | BalancedMapped | failed: OutOfMemoryException (exit code 3) | | | 63.0 | | | | | |
| store | BalancedMappedHint | failed: OutOfMemoryException (exit code 3) | | | 62.9 | | | | | |
| store | SpeedMappedPrefetch | failed: OutOfMemoryException (exit code 3) | | | 62.9 | | | | | |
| store | SpeedManagedArray | failed: OutOfMemoryException (exit code 3) | | | 62.9 | | | | | |
| refresh | Balanced | failed: OutOfMemoryException (exit code 3) | | | 57.9 | | | | | |
| refresh | Memory | failed: OutOfMemoryException (exit code 3) | | | 65.2 | | | | | |
| refresh | Speed | failed: OutOfMemoryException (exit code 3) | | | 60.5 | | | | | |

### Profiles: peak memory per store and per refresh, each in its own process, memory cap: 128 MiB (134.2 MB)

Cap: Job Object: commit ≤ 128 MiB (JOB_OBJECT_LIMIT_PROCESS_MEMORY); the job refused JOB_OBJECT_LIMIT_WORKINGSET (error 1314, ERROR_PRIVILEGE_NOT_HELD), working set ≤ 128 MiB (SetProcessWorkingSetSizeEx on the child, QUOTA_LIMITS_HARDWS_MAX_ENABLE)

| Kind | Variant | Open or run ms | Lookups/s | Peak working set MB | Peak commit MB | Working set MB | Private MB | RssAnon MB | RssFile MB | Managed allocated MB |
|---|---|--:|--:|--:|--:|--:|--:|--:|--:|--:|
| idle | - | 0.0 | - | 22.6 | 17.9 | 22.6 | 17.9 | n/a | n/a | n/a |
| store | Baseline | 5.5 | 741,442 | 134.2 | 94.3 | 8.3 | 92.8 | n/a | n/a | n/a |
| store | MemoryRandomAccess | 8.2 | 174,570 | 92.2 | 94.3 | 92.1 | 93.7 | n/a | n/a | n/a |
| store | BalancedMapped | 6.7 | 889,777 | 134.2 | 94.8 | 7.8 | 92.8 | n/a | n/a | n/a |
| store | BalancedMappedHint | 6.7 | 910,860 | 134.2 | 94.8 | 7.8 | 92.9 | n/a | n/a | n/a |
| store | SpeedMappedPrefetch | 89.0 | 762,241 | 134.2 | 94.8 | 9.3 | 93.4 | n/a | n/a | n/a |
| store | SpeedManagedArray | failed: OutOfMemoryException (exit code 3) | | | 94.3 | | | | | |
| refresh | Balanced | 19,507.3 | - | 106.3 | 98.8 | 104.7 | 96.7 | n/a | n/a | n/a |
| refresh | Memory | 22,678.2 | - | 107.6 | 100.1 | 106.2 | 98.0 | n/a | n/a | n/a |
| refresh | Speed | 15,322.7 | - | 118.8 | 114.2 | 118.7 | 112.0 | n/a | n/a | n/a |

### Profiles: peak memory per store and per refresh, each in its own process, memory cap: 256 MiB (268.4 MB)

Cap: Job Object: commit ≤ 256 MiB (JOB_OBJECT_LIMIT_PROCESS_MEMORY); the job refused JOB_OBJECT_LIMIT_WORKINGSET (error 1314, ERROR_PRIVILEGE_NOT_HELD), working set ≤ 256 MiB (SetProcessWorkingSetSizeEx on the child, QUOTA_LIMITS_HARDWS_MAX_ENABLE)

| Kind | Variant | Open or run ms | Lookups/s | Peak working set MB | Peak commit MB | Working set MB | Private MB | RssAnon MB | RssFile MB | Managed allocated MB |
|---|---|--:|--:|--:|--:|--:|--:|--:|--:|--:|
| idle | - | 0.0 | - | 22.6 | 17.9 | 22.5 | 17.8 | n/a | n/a | n/a |
| store | Baseline | 5.6 | 1,636,754 | 268.4 | 94.3 | 35.5 | 92.8 | n/a | n/a | n/a |
| store | MemoryRandomAccess | 8.4 | 176,792 | 92.3 | 94.3 | 92.2 | 93.7 | n/a | n/a | n/a |
| store | BalancedMapped | 6.5 | 2,089,156 | 268.4 | 94.8 | 37.6 | 92.9 | n/a | n/a | n/a |
| store | BalancedMappedHint | 6.9 | 2,092,089 | 268.4 | 94.8 | 37.2 | 92.8 | n/a | n/a | n/a |
| store | SpeedMappedPrefetch | 69.4 | 2,006,262 | 268.4 | 94.7 | 35.1 | 93.4 | n/a | n/a | n/a |
| store | SpeedManagedArray | failed: OutOfMemoryException (exit code 3) | | | 94.3 | | | | | |
| refresh | Balanced | 19,515.4 | - | 106.3 | 98.8 | 104.8 | 96.8 | n/a | n/a | n/a |
| refresh | Memory | 22,964.0 | - | 107.6 | 100.0 | 106.1 | 97.9 | n/a | n/a | n/a |
| refresh | Speed | 15,417.0 | - | 119.5 | 114.5 | 119.4 | 112.4 | n/a | n/a | n/a |

Peak working set: Process.PeakWorkingSet64 (Linux VmHWM). Peak commit: Process.PeakPagedMemorySize64 (Windows: the peak of the
private bytes committed). The other columns are sampled at the child's end, after its work. A store's mapped pages count in its
working set (and RssFile) but are the shared page cache; Private and RssAnon are the store's own. Subtract the idle child's row
for what a variant adds to the runtime. Under a cap, a killed child's peak commit is the Job Object's PeakProcessMemoryUsed.

