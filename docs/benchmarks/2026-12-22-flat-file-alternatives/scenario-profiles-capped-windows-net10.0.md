## Scenario: profiles

- Date: 2026-12-22 00:44 +01:00
- OS: Microsoft Windows 10.0.26300 (X64)
- Runtime: .NET 10.0.16, X64
- Logical processors: 24
- Data set: real day 2026-12-14: 3,349,272 active, 349,067 exempt, 1,510 masks, 5,000 rounds (https://wykazpodatnikowvat.mf.gov.pl/plikplaski/20261214.7z)
- Data folder: ~\AppData\Local\OpenUrzednik\benchmarks\real

### Profiles: peak memory per store and per refresh, each in its own process, memory cap: none

| Kind | Variant | Open or run ms | Lookups/s | Peak working set MB | Peak commit MB | Working set MB | Private MB | RssAnon MB | RssFile MB | Managed allocated MB |
|---|---|--:|--:|--:|--:|--:|--:|--:|--:|--:|
| idle | - | 0.0 | - | 30.5 | 8.8 | 30.2 | 8.5 | n/a | n/a | 0.7 |
| store | Baseline | 3.3 | 1,622,778 | 304.1 | 49.3 | 71.1 | 49.0 | n/a | n/a | 38.7 |
| store | MemoryRandomAccess | 5.5 | 195,277 | 72.7 | 50.4 | 72.4 | 50.1 | n/a | n/a | 39.5 |
| store | BalancedMapped | 3.5 | 2,393,519 | 302.2 | 49.4 | 71.2 | 49.1 | n/a | n/a | 38.7 |
| store | BalancedMappedHint | 3.7 | 2,315,934 | 302.3 | 49.6 | 71.4 | 49.3 | n/a | n/a | 38.7 |
| store | SpeedMappedPrefetch | 61.0 | 2,469,180 | 307.5 | 49.7 | 71.6 | 49.5 | n/a | n/a | 39.2 |
| store | SpeedManagedArray | 374.2 | 2,991,718 | 310.7 | 291.1 | 310.4 | 290.7 | n/a | n/a | 277.2 |
| refresh | Balanced | 13,428.2 | - | 114.8 | 88.1 | 114.5 | 88.0 | n/a | n/a | 76.2 |
| refresh | Memory | 12,857.0 | - | 119.9 | 92.8 | 119.6 | 92.7 | n/a | n/a | 85.9 |
| refresh | Speed | 11,217.4 | - | 127.7 | 105.2 | 127.4 | 102.5 | n/a | n/a | 98.3 |

### Profiles: peak memory per store and per refresh, each in its own process, memory cap: 64 MiB (67.1 MB)

Cap: Job Object: commit ≤ 64 MiB (JOB_OBJECT_LIMIT_PROCESS_MEMORY); the job refused JOB_OBJECT_LIMIT_WORKINGSET (error 1314, ERROR_PRIVILEGE_NOT_HELD), working set ≤ 64 MiB (SetProcessWorkingSetSizeEx on the child, QUOTA_LIMITS_HARDWS_MAX_ENABLE)

| Kind | Variant | Open or run ms | Lookups/s | Peak working set MB | Peak commit MB | Working set MB | Private MB | RssAnon MB | RssFile MB | Managed allocated MB |
|---|---|--:|--:|--:|--:|--:|--:|--:|--:|--:|
| idle | - | 0.0 | - | 30.4 | 7.9 | 30.1 | 7.8 | n/a | n/a | 0.7 |
| store | Baseline | 3.2 | 546,005 | 67.1 | 48.5 | 10.5 | 48.2 | n/a | n/a | 38.7 |
| store | MemoryRandomAccess | 7.0 | 200,469 | 67.1 | 49.8 | 66.8 | 49.4 | n/a | n/a | 39.5 |
| store | BalancedMapped | 3.6 | 700,763 | 67.1 | 48.6 | 10.9 | 48.3 | n/a | n/a | 38.7 |
| store | BalancedMappedHint | 4.5 | 692,729 | 67.1 | 48.5 | 10.6 | 48.2 | n/a | n/a | 38.7 |
| store | SpeedMappedPrefetch | 94.2 | 523,548 | 67.1 | 49.1 | 10.8 | 48.7 | n/a | n/a | 39.2 |
| store | SpeedManagedArray | failed: OutOfMemoryException (exit code 3) | | | 46.4 | | | | | |
| refresh | Balanced | failed: OutOfMemoryException (exit code 3) | | | 51.5 | | | | | |
| refresh | Memory | failed: OutOfMemoryException (exit code 3) | | | 51.7 | | | | | |
| refresh | Speed | failed: OutOfMemoryException (exit code 3) | | | 54.5 | | | | | |

### Profiles: peak memory per store and per refresh, each in its own process, memory cap: 128 MiB (134.2 MB)

Cap: Job Object: commit ≤ 128 MiB (JOB_OBJECT_LIMIT_PROCESS_MEMORY); the job refused JOB_OBJECT_LIMIT_WORKINGSET (error 1314, ERROR_PRIVILEGE_NOT_HELD), working set ≤ 128 MiB (SetProcessWorkingSetSizeEx on the child, QUOTA_LIMITS_HARDWS_MAX_ENABLE)

| Kind | Variant | Open or run ms | Lookups/s | Peak working set MB | Peak commit MB | Working set MB | Private MB | RssAnon MB | RssFile MB | Managed allocated MB |
|---|---|--:|--:|--:|--:|--:|--:|--:|--:|--:|
| idle | - | 0.0 | - | 30.4 | 9.2 | 30.1 | 8.1 | n/a | n/a | 0.7 |
| store | Baseline | 3.0 | 788,507 | 134.2 | 48.8 | 12.1 | 48.5 | n/a | n/a | 38.7 |
| store | MemoryRandomAccess | 5.7 | 198,301 | 72.4 | 49.8 | 72.2 | 49.5 | n/a | n/a | 39.5 |
| store | BalancedMapped | 3.5 | 978,863 | 134.2 | 48.8 | 11.8 | 48.5 | n/a | n/a | 38.7 |
| store | BalancedMappedHint | 3.7 | 984,377 | 134.2 | 48.8 | 11.7 | 48.5 | n/a | n/a | 38.7 |
| store | SpeedMappedPrefetch | 79.1 | 851,004 | 134.2 | 49.3 | 13.0 | 49.0 | n/a | n/a | 39.2 |
| store | SpeedManagedArray | failed: OutOfMemoryException (exit code 3) | | | 49.8 | | | | | |
| refresh | Balanced | 12,996.2 | - | 114.8 | 88.1 | 114.6 | 87.8 | n/a | n/a | 76.2 |
| refresh | Memory | 12,672.2 | - | 119.3 | 92.6 | 118.9 | 92.3 | n/a | n/a | 85.9 |
| refresh | Speed | 11,209.3 | - | 127.4 | 104.9 | 127.1 | 101.4 | n/a | n/a | 98.3 |

### Profiles: peak memory per store and per refresh, each in its own process, memory cap: 256 MiB (268.4 MB)

Cap: Job Object: commit ≤ 256 MiB (JOB_OBJECT_LIMIT_PROCESS_MEMORY); the job refused JOB_OBJECT_LIMIT_WORKINGSET (error 1314, ERROR_PRIVILEGE_NOT_HELD), working set ≤ 256 MiB (SetProcessWorkingSetSizeEx on the child, QUOTA_LIMITS_HARDWS_MAX_ENABLE)

| Kind | Variant | Open or run ms | Lookups/s | Peak working set MB | Peak commit MB | Working set MB | Private MB | RssAnon MB | RssFile MB | Managed allocated MB |
|---|---|--:|--:|--:|--:|--:|--:|--:|--:|--:|
| idle | - | 0.0 | - | 30.4 | 8.4 | 30.1 | 8.3 | n/a | n/a | 0.7 |
| store | Baseline | 3.0 | 1,525,239 | 268.4 | 49.1 | 36.4 | 48.7 | n/a | n/a | 38.7 |
| store | MemoryRandomAccess | 5.4 | 197,530 | 72.5 | 50.1 | 72.2 | 49.8 | n/a | n/a | 39.5 |
| store | BalancedMapped | 3.4 | 2,168,974 | 268.4 | 49.1 | 38.4 | 48.8 | n/a | n/a | 38.7 |
| store | BalancedMappedHint | 3.7 | 2,164,748 | 268.4 | 49.0 | 38.3 | 48.7 | n/a | n/a | 38.7 |
| store | SpeedMappedPrefetch | 65.8 | 2,289,105 | 268.4 | 49.6 | 36.9 | 49.3 | n/a | n/a | 39.2 |
| store | SpeedManagedArray | failed: OutOfMemoryException (exit code 3) | | | 50.1 | | | | | |
| refresh | Balanced | 13,196.5 | - | 114.9 | 88.6 | 114.4 | 88.2 | n/a | n/a | 76.2 |
| refresh | Memory | 12,931.0 | - | 119.0 | 92.3 | 118.8 | 92.0 | n/a | n/a | 85.9 |
| refresh | Speed | 11,241.9 | - | 127.1 | 104.7 | 126.9 | 101.6 | n/a | n/a | 98.3 |

Peak working set: Process.PeakWorkingSet64 (Linux VmHWM). Peak commit: Process.PeakPagedMemorySize64 (Windows: the peak of the
private bytes committed). The other columns are sampled at the child's end, after its work. A store's mapped pages count in its
working set (and RssFile) but are the shared page cache; Private and RssAnon are the store's own. Subtract the idle child's row
for what a variant adds to the runtime. Under a cap, a killed child's peak commit is the Job Object's PeakProcessMemoryUsed.

