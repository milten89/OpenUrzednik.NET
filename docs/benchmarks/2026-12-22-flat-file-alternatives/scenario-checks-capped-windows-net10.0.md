## Scenario: checks

- Date: 2026-12-22 00:38 +01:00
- OS: Microsoft Windows 10.0.26300 (X64)
- Runtime: .NET 10.0.16, X64
- Logical processors: 24
- Data set: real day 2026-12-14: 3,349,272 active, 349,067 exempt, 1,510 masks, 5,000 rounds (https://wykazpodatnikowvat.mf.gov.pl/plikplaski/20261214.7z)
- Data folder: ~\AppData\Local\OpenUrzednik\benchmarks\real

Checks of made-up accounts at bank 13200022 (23 masks: 24 chains and lookups per check), 10 s each after 1 s of warm-up; full-core: 24 workers.

### Checks per profile, memory cap: none

Cap: none

| Profile | Mode | Chains | Store | Workers | Checks | Checks/s | Mean ms | p50 ms | p99 ms | Max ms | Peak working set MB | Peak commit MB | Working set MB | Private MB | RssAnon MB | RssFile MB | Result |
|---|---|---|---|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|---|
| idle | - | - | - | - | - | - | - | - | - | - | 30.9 | 8.8 | 30.5 | 8.7 | n/a | n/a | ok |
| Baseline | latency | baseline-sequential | Baseline | 1 | 153 | 15.2 | 65.56 | 63.42 | 89.51 | 93.64 | 51.6 | 23.4 | 49.2 | 22.9 | n/a | n/a | ok |
| Baseline | full | baseline-sequential | Baseline | 24 | 564 | 55.6 | 418.30 | 420.25 | 466.68 | 480.81 | 90.0 | 48.6 | 58.2 | 32.7 | n/a | n/a | ok |
| Memory | latency | multi-buffer-x8 | MemoryRandomAccess | 1 | 978 | 97.7 | 10.22 | 9.97 | 12.58 | 13.51 | 49.0 | 23.6 | 48.8 | 23.2 | n/a | n/a | ok |
| Memory | full | multi-buffer-x8 | MemoryRandomAccess | 24 | 7146 | 711.9 | 33.60 | 31.67 | 74.96 | 226.91 | 67.6 | 42.2 | 67.3 | 41.9 | n/a | n/a | ok |
| Balanced | latency | multi-buffer-x8 | BalancedMapped | 1 | 428 | 42.7 | 23.38 | 22.77 | 43.91 | 47.85 | 55.7 | 23.1 | 48.6 | 22.7 | n/a | n/a | ok |
| Balanced | full | multi-buffer-x8 | BalancedMapped | 24 | 7221 | 720.1 | 33.18 | 31.78 | 61.22 | 83.16 | 195.1 | 35.7 | 50.0 | 24.1 | n/a | n/a | ok |
| Speed | latency | multi-buffer-x4-parallel | BalancedMapped | 1 | 1625 | 162.5 | 6.15 | 4.76 | 26.16 | 53.60 | 74.6 | 24.1 | 49.3 | 23.0 | n/a | n/a | ok |
| Speed | full | multi-buffer-x4-parallel | BalancedMapped | 24 | 6299 | 629.4 | 38.04 | 37.28 | 78.60 | 434.84 | 185.3 | 39.6 | 53.2 | 27.5 | n/a | n/a | ok |

### Checks per profile, memory cap: 64 MiB (67.1 MB)

Cap: Job Object: commit ≤ 64 MiB (JOB_OBJECT_LIMIT_PROCESS_MEMORY); the job refused JOB_OBJECT_LIMIT_WORKINGSET (error 1314, ERROR_PRIVILEGE_NOT_HELD), working set ≤ 64 MiB (SetProcessWorkingSetSizeEx on the child, QUOTA_LIMITS_HARDWS_MAX_ENABLE)

| Profile | Mode | Chains | Store | Workers | Checks | Checks/s | Mean ms | p50 ms | p99 ms | Max ms | Peak working set MB | Peak commit MB | Working set MB | Private MB | RssAnon MB | RssFile MB | Result |
|---|---|---|---|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|---|
| idle | - | - | - | - | - | - | - | - | - | - | 30.7 | 8.2 | 30.5 | 7.9 | n/a | n/a | ok |
| Baseline | latency | baseline-sequential | Baseline | 1 | 125 | 12.4 | 79.61 | 68.64 | 185.16 | 196.04 | 44.8 | 16.8 | 42.9 | 16.6 | n/a | n/a | ok, 0.82× uncapped checks/s |
| Baseline | full | baseline-sequential | Baseline | 24 | 523 | 51.1 | 460.91 | 459.07 | 521.76 | 528.00 | 67.2 | 41.3 | 43.3 | 24.2 | n/a | n/a | ok, 0.92× uncapped checks/s |
| Memory | latency | multi-buffer-x8 | MemoryRandomAccess | 1 | 858 | 85.8 | 11.65 | 11.13 | 22.91 | 80.52 | 42.7 | 16.9 | 42.6 | 16.6 | n/a | n/a | ok, 0.88× uncapped checks/s |
| Memory | full | multi-buffer-x8 | MemoryRandomAccess | 24 | 7777 | 776.0 | 30.85 | 31.07 | 50.15 | 86.26 | 60.8 | 35.3 | 60.6 | 34.9 | n/a | n/a | ok, 1.09× uncapped checks/s |
| Balanced | latency | multi-buffer-x8 | BalancedMapped | 1 | 788 | 78.8 | 12.69 | 11.44 | 28.20 | 59.81 | 54.7 | 16.0 | 41.6 | 15.7 | n/a | n/a | ok, 1.84× uncapped checks/s |
| Balanced | full | multi-buffer-x8 | BalancedMapped | 24 | 7338 | 731.8 | 32.71 | 32.53 | 55.91 | 114.27 | 67.1 | 28.7 | 15.1 | 17.1 | n/a | n/a | ok, 1.02× uncapped checks/s |
| Speed | latency | multi-buffer-x4-parallel | BalancedMapped | 1 | 2207 | 220.7 | 4.53 | 4.52 | 5.05 | 7.13 | 67.1 | 17.0 | 35.5 | 16.6 | n/a | n/a | ok, 1.36× uncapped checks/s |
| Speed | full | multi-buffer-x4-parallel | BalancedMapped | 24 | 6105 | 610.0 | 39.24 | 38.51 | 84.57 | 181.78 | 67.2 | 32.8 | 17.6 | 20.4 | n/a | n/a | ok, 0.97× uncapped checks/s |

### Checks per profile, memory cap: 128 MiB (134.2 MB)

Cap: Job Object: commit ≤ 128 MiB (JOB_OBJECT_LIMIT_PROCESS_MEMORY); the job refused JOB_OBJECT_LIMIT_WORKINGSET (error 1314, ERROR_PRIVILEGE_NOT_HELD), working set ≤ 128 MiB (SetProcessWorkingSetSizeEx on the child, QUOTA_LIMITS_HARDWS_MAX_ENABLE)

| Profile | Mode | Chains | Store | Workers | Checks | Checks/s | Mean ms | p50 ms | p99 ms | Max ms | Peak working set MB | Peak commit MB | Working set MB | Private MB | RssAnon MB | RssFile MB | Result |
|---|---|---|---|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|---|
| idle | - | - | - | - | - | - | - | - | - | - | 30.7 | 8.3 | 30.4 | 8.1 | n/a | n/a | ok |
| Baseline | latency | baseline-sequential | Baseline | 1 | 128 | 12.8 | 78.02 | 72.47 | 121.41 | 138.25 | 51.1 | 23.3 | 49.2 | 23.0 | n/a | n/a | ok, 0.84× uncapped checks/s |
| Baseline | full | baseline-sequential | Baseline | 24 | 576 | 56.3 | 415.53 | 404.39 | 505.91 | 515.91 | 87.8 | 44.8 | 58.4 | 32.5 | n/a | n/a | ok, 1.01× uncapped checks/s |
| Memory | latency | multi-buffer-x8 | MemoryRandomAccess | 1 | 1005 | 100.4 | 9.95 | 9.91 | 10.78 | 11.56 | 48.8 | 23.3 | 48.6 | 23.0 | n/a | n/a | ok, 1.03× uncapped checks/s |
| Memory | full | multi-buffer-x8 | MemoryRandomAccess | 24 | 8180 | 816.1 | 29.33 | 30.54 | 42.31 | 62.49 | 67.1 | 41.6 | 66.8 | 41.2 | n/a | n/a | ok, 1.15× uncapped checks/s |
| Balanced | latency | multi-buffer-x8 | BalancedMapped | 1 | 976 | 97.6 | 10.24 | 10.19 | 11.04 | 12.01 | 63.8 | 22.5 | 47.9 | 22.2 | n/a | n/a | ok, 2.28× uncapped checks/s |
| Balanced | full | multi-buffer-x8 | BalancedMapped | 24 | 8293 | 827.4 | 28.93 | 30.22 | 43.03 | 62.73 | 134.2 | 35.2 | 38.0 | 23.6 | n/a | n/a | ok, 1.15× uncapped checks/s |
| Speed | latency | multi-buffer-x4-parallel | BalancedMapped | 1 | 2257 | 225.7 | 4.43 | 4.36 | 5.19 | 6.08 | 83.0 | 24.1 | 50.3 | 23.8 | n/a | n/a | ok, 1.39× uncapped checks/s |
| Speed | full | multi-buffer-x4-parallel | BalancedMapped | 24 | 6443 | 643.7 | 37.21 | 36.31 | 81.30 | 288.35 | 134.3 | 39.2 | 41.8 | 27.1 | n/a | n/a | ok, 1.02× uncapped checks/s |

### Checks per profile, memory cap: 256 MiB (268.4 MB)

Cap: Job Object: commit ≤ 256 MiB (JOB_OBJECT_LIMIT_PROCESS_MEMORY); the job refused JOB_OBJECT_LIMIT_WORKINGSET (error 1314, ERROR_PRIVILEGE_NOT_HELD), working set ≤ 256 MiB (SetProcessWorkingSetSizeEx on the child, QUOTA_LIMITS_HARDWS_MAX_ENABLE)

| Profile | Mode | Chains | Store | Workers | Checks | Checks/s | Mean ms | p50 ms | p99 ms | Max ms | Peak working set MB | Peak commit MB | Working set MB | Private MB | RssAnon MB | RssFile MB | Result |
|---|---|---|---|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|---|
| idle | - | - | - | - | - | - | - | - | - | - | 30.8 | 8.8 | 30.5 | 8.4 | n/a | n/a | ok |
| Baseline | latency | baseline-sequential | Baseline | 1 | 160 | 15.9 | 62.56 | 62.27 | 66.92 | 68.68 | 51.7 | 23.2 | 49.1 | 22.8 | n/a | n/a | ok, 1.04× uncapped checks/s |
| Baseline | full | baseline-sequential | Baseline | 24 | 633 | 62.3 | 368.39 | 363.71 | 425.73 | 444.96 | 89.3 | 44.9 | 58.1 | 32.7 | n/a | n/a | ok, 1.12× uncapped checks/s |
| Memory | latency | multi-buffer-x8 | MemoryRandomAccess | 1 | 966 | 96.5 | 10.36 | 10.29 | 11.15 | 12.34 | 49.7 | 24.4 | 49.6 | 24.1 | n/a | n/a | ok, 0.99× uncapped checks/s |
| Memory | full | multi-buffer-x8 | MemoryRandomAccess | 24 | 8142 | 812.4 | 29.47 | 30.58 | 43.29 | 63.95 | 67.1 | 41.6 | 67.0 | 41.2 | n/a | n/a | ok, 1.14× uncapped checks/s |
| Balanced | latency | multi-buffer-x8 | BalancedMapped | 1 | 973 | 97.2 | 10.28 | 10.22 | 11.16 | 11.72 | 63.8 | 22.7 | 47.9 | 22.4 | n/a | n/a | ok, 2.28× uncapped checks/s |
| Balanced | full | multi-buffer-x8 | BalancedMapped | 24 | 8319 | 830.1 | 28.84 | 30.36 | 42.82 | 58.59 | 219.7 | 35.5 | 49.8 | 23.9 | n/a | n/a | ok, 1.15× uncapped checks/s |
| Speed | latency | multi-buffer-x4-parallel | BalancedMapped | 1 | 2287 | 228.6 | 4.37 | 4.32 | 5.11 | 6.33 | 82.2 | 24.2 | 49.3 | 23.2 | n/a | n/a | ok, 1.41× uncapped checks/s |
| Speed | full | multi-buffer-x4-parallel | BalancedMapped | 24 | 6475 | 646.8 | 37.00 | 36.10 | 82.04 | 391.28 | 187.7 | 39.6 | 52.7 | 26.9 | n/a | n/a | ok, 1.03× uncapped checks/s |

A check: the chains of the exact account and of its bank's mask candidates, then one FindFirst of their hashes in the profile's
store (a miss, so every hash is looked up). Latency: one worker. Full-core: every worker runs checks in a loop with its own store;
Speed's checks are parallel themselves, so its workers share the cores. Peak working set: Process.PeakWorkingSet64 (Linux VmHWM).
Peak commit: Process.PeakPagedMemorySize64 (Windows), or under a Job Object its PeakProcessMemoryUsed when the child was killed.
The other memory columns are sampled at the child's end. Under a cap, the result compares checks/s with the uncapped run.

