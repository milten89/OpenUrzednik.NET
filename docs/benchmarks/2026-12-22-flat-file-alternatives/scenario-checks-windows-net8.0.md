## Scenario: checks

- Date: 2026-12-22 00:47 +01:00
- OS: Microsoft Windows 10.0.26300 (X64)
- Runtime: .NET 8.0.34, X64
- Logical processors: 24
- Data set: real day 2026-12-14: 3,349,272 active, 349,067 exempt, 1,510 masks, 5,000 rounds (https://wykazpodatnikowvat.mf.gov.pl/plikplaski/20261214.7z)
- Data folder: ~\AppData\Local\OpenUrzednik\benchmarks\real

Checks of made-up accounts at bank 13200022 (23 masks: 24 chains and lookups per check), 10 s each after 1 s of warm-up; full-core: 24 workers.

### Checks per profile, memory cap: none

Cap: none

| Profile | Mode | Chains | Store | Workers | Checks | Checks/s | Mean ms | p50 ms | p99 ms | Max ms | Peak working set MB | Peak commit MB | Working set MB | Private MB | RssAnon MB | RssFile MB | Result |
|---|---|---|---|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|---|
| idle | - | - | - | - | - | - | - | - | - | - | 30.7 | 8.8 | 30.4 | 9.2 | n/a | n/a | ok |
| Baseline | latency | baseline-sequential | Baseline | 1 | 163 | 16.2 | 61.35 | 61.08 | 66.43 | 67.54 | 51.1 | 23.1 | 48.5 | 22.5 | n/a | n/a | ok |
| Baseline | full | baseline-sequential | Baseline | 24 | 608 | 59.5 | 396.31 | 393.81 | 438.21 | 449.50 | 86.4 | 44.0 | 56.5 | 31.6 | n/a | n/a | ok |
| Memory | latency | multi-buffer-x8 | MemoryRandomAccess | 1 | 925 | 92.5 | 10.81 | 10.73 | 11.78 | 12.80 | 48.1 | 23.8 | 48.1 | 23.5 | n/a | n/a | ok |
| Memory | full | multi-buffer-x8 | MemoryRandomAccess | 24 | 7277 | 725.8 | 33.00 | 34.60 | 46.03 | 73.45 | 65.4 | 40.2 | 65.4 | 40.0 | n/a | n/a | ok |
| Balanced | latency | multi-buffer-x8 | BalancedMapped | 1 | 933 | 93.3 | 10.71 | 10.62 | 11.86 | 12.85 | 62.3 | 23.0 | 47.3 | 22.6 | n/a | n/a | ok |
| Balanced | full | multi-buffer-x8 | BalancedMapped | 24 | 7375 | 735.6 | 32.54 | 34.41 | 44.19 | 59.19 | 201.6 | 34.6 | 48.7 | 23.3 | n/a | n/a | ok |
| Speed | latency | multi-buffer-x4-parallel | BalancedMapped | 1 | 2164 | 216.3 | 4.62 | 4.58 | 5.38 | 6.33 | 80.5 | 23.4 | 49.1 | 22.9 | n/a | n/a | ok |
| Speed | full | multi-buffer-x4-parallel | BalancedMapped | 24 | 5890 | 588.2 | 40.67 | 39.34 | 91.60 | 235.31 | 176.7 | 38.1 | 51.8 | 26.2 | n/a | n/a | ok |

### Checks per profile, memory cap: 64 MiB (67.1 MB)

Cap: Job Object: commit ≤ 64 MiB (JOB_OBJECT_LIMIT_PROCESS_MEMORY); the job refused JOB_OBJECT_LIMIT_WORKINGSET (error 1314, ERROR_PRIVILEGE_NOT_HELD), working set ≤ 64 MiB (SetProcessWorkingSetSizeEx on the child, QUOTA_LIMITS_HARDWS_MAX_ENABLE)

| Profile | Mode | Chains | Store | Workers | Checks | Checks/s | Mean ms | p50 ms | p99 ms | Max ms | Peak working set MB | Peak commit MB | Working set MB | Private MB | RssAnon MB | RssFile MB | Result |
|---|---|---|---|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|---|
| idle | - | - | - | - | - | - | - | - | - | - | 30.4 | 8.0 | 30.1 | 7.9 | n/a | n/a | ok |
| Baseline | latency | baseline-sequential | Baseline | 1 | 165 | 16.4 | 60.84 | 60.66 | 65.35 | 65.39 | 44.4 | 16.1 | 41.8 | 15.8 | n/a | n/a | ok, 1.01× uncapped checks/s |
| Baseline | full | baseline-sequential | Baseline | 24 | 528 | 52.3 | 438.31 | 432.80 | 491.23 | 495.51 | 67.2 | 38.8 | 39.9 | 22.0 | n/a | n/a | ok, 0.88× uncapped checks/s |
| Memory | latency | multi-buffer-x8 | MemoryRandomAccess | 1 | 899 | 89.9 | 11.12 | 11.05 | 12.13 | 13.04 | 41.6 | 16.6 | 41.6 | 16.3 | n/a | n/a | ok, 0.97× uncapped checks/s |
| Memory | full | multi-buffer-x8 | MemoryRandomAccess | 24 | 7252 | 723.6 | 33.08 | 34.53 | 46.94 | 77.49 | 58.8 | 33.7 | 58.8 | 33.4 | n/a | n/a | ok, 1.00× uncapped checks/s |
| Balanced | latency | multi-buffer-x8 | BalancedMapped | 1 | 900 | 90.0 | 11.11 | 11.05 | 12.01 | 12.48 | 55.4 | 15.9 | 40.9 | 15.6 | n/a | n/a | ok, 0.96× uncapped checks/s |
| Balanced | full | multi-buffer-x8 | BalancedMapped | 24 | 7384 | 736.2 | 32.52 | 34.41 | 43.42 | 70.27 | 67.1 | 27.0 | 14.4 | 15.7 | n/a | n/a | ok, 1.00× uncapped checks/s |
| Speed | latency | multi-buffer-x4-parallel | BalancedMapped | 1 | 2157 | 215.7 | 4.64 | 4.60 | 5.38 | 6.41 | 67.1 | 16.6 | 38.5 | 16.3 | n/a | n/a | ok, 1.00× uncapped checks/s |
| Speed | full | multi-buffer-x4-parallel | BalancedMapped | 24 | 5897 | 588.9 | 40.64 | 39.80 | 89.07 | 421.20 | 67.2 | 30.5 | 22.7 | 18.9 | n/a | n/a | ok, 1.00× uncapped checks/s |

### Checks per profile, memory cap: 128 MiB (134.2 MB)

Cap: Job Object: commit ≤ 128 MiB (JOB_OBJECT_LIMIT_PROCESS_MEMORY); the job refused JOB_OBJECT_LIMIT_WORKINGSET (error 1314, ERROR_PRIVILEGE_NOT_HELD), working set ≤ 128 MiB (SetProcessWorkingSetSizeEx on the child, QUOTA_LIMITS_HARDWS_MAX_ENABLE)

| Profile | Mode | Chains | Store | Workers | Checks | Checks/s | Mean ms | p50 ms | p99 ms | Max ms | Peak working set MB | Peak commit MB | Working set MB | Private MB | RssAnon MB | RssFile MB | Result |
|---|---|---|---|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|---|
| idle | - | - | - | - | - | - | - | - | - | - | 30.5 | 8.4 | 30.2 | 8.2 | n/a | n/a | ok |
| Baseline | latency | baseline-sequential | Baseline | 1 | 162 | 16.1 | 61.62 | 61.40 | 66.94 | 67.56 | 50.5 | 22.3 | 48.0 | 21.9 | n/a | n/a | ok, 1.00× uncapped checks/s |
| Baseline | full | baseline-sequential | Baseline | 24 | 648 | 63.4 | 367.10 | 363.25 | 405.74 | 419.72 | 86.7 | 42.9 | 55.5 | 30.2 | n/a | n/a | ok, 1.07× uncapped checks/s |
| Memory | latency | multi-buffer-x8 | MemoryRandomAccess | 1 | 898 | 89.8 | 11.13 | 11.05 | 12.16 | 14.94 | 47.9 | 23.3 | 47.9 | 23.0 | n/a | n/a | ok, 0.97× uncapped checks/s |
| Memory | full | multi-buffer-x8 | MemoryRandomAccess | 24 | 7249 | 723.3 | 33.08 | 34.62 | 47.38 | 83.65 | 65.0 | 40.2 | 65.0 | 39.9 | n/a | n/a | ok, 1.00× uncapped checks/s |
| Balanced | latency | multi-buffer-x8 | BalancedMapped | 1 | 911 | 91.0 | 10.98 | 10.93 | 11.83 | 12.53 | 61.9 | 22.5 | 47.1 | 22.2 | n/a | n/a | ok, 0.98× uncapped checks/s |
| Balanced | full | multi-buffer-x8 | BalancedMapped | 24 | 7403 | 738.4 | 32.41 | 34.41 | 45.27 | 62.12 | 134.2 | 33.5 | 32.0 | 22.2 | n/a | n/a | ok, 1.00× uncapped checks/s |
| Speed | latency | multi-buffer-x4-parallel | BalancedMapped | 1 | 2155 | 215.5 | 4.64 | 4.60 | 5.42 | 6.22 | 80.8 | 23.0 | 49.0 | 22.7 | n/a | n/a | ok, 1.00× uncapped checks/s |
| Speed | full | multi-buffer-x4-parallel | BalancedMapped | 24 | 5940 | 593.3 | 40.33 | 40.11 | 83.39 | 368.47 | 134.2 | 37.0 | 45.4 | 24.8 | n/a | n/a | ok, 1.01× uncapped checks/s |

### Checks per profile, memory cap: 256 MiB (268.4 MB)

Cap: Job Object: commit ≤ 256 MiB (JOB_OBJECT_LIMIT_PROCESS_MEMORY); the job refused JOB_OBJECT_LIMIT_WORKINGSET (error 1314, ERROR_PRIVILEGE_NOT_HELD), working set ≤ 256 MiB (SetProcessWorkingSetSizeEx on the child, QUOTA_LIMITS_HARDWS_MAX_ENABLE)

| Profile | Mode | Chains | Store | Workers | Checks | Checks/s | Mean ms | p50 ms | p99 ms | Max ms | Peak working set MB | Peak commit MB | Working set MB | Private MB | RssAnon MB | RssFile MB | Result |
|---|---|---|---|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|---|
| idle | - | - | - | - | - | - | - | - | - | - | 30.5 | 8.7 | 30.2 | 8.4 | n/a | n/a | ok |
| Baseline | latency | baseline-sequential | Baseline | 1 | 163 | 16.2 | 61.47 | 61.27 | 66.43 | 67.00 | 50.5 | 22.5 | 48.0 | 21.8 | n/a | n/a | ok, 1.00× uncapped checks/s |
| Baseline | full | baseline-sequential | Baseline | 24 | 599 | 58.1 | 397.36 | 392.43 | 440.14 | 454.48 | 84.4 | 43.2 | 51.8 | 26.3 | n/a | n/a | ok, 0.98× uncapped checks/s |
| Memory | latency | multi-buffer-x8 | MemoryRandomAccess | 1 | 898 | 89.7 | 11.14 | 11.08 | 12.08 | 12.77 | 47.8 | 23.4 | 47.8 | 23.1 | n/a | n/a | ok, 0.97× uncapped checks/s |
| Memory | full | multi-buffer-x8 | MemoryRandomAccess | 24 | 7276 | 726.0 | 32.97 | 34.49 | 46.71 | 72.71 | 65.0 | 39.9 | 65.0 | 39.6 | n/a | n/a | ok, 1.00× uncapped checks/s |
| Balanced | latency | multi-buffer-x8 | BalancedMapped | 1 | 904 | 90.4 | 11.06 | 10.98 | 12.16 | 12.56 | 61.8 | 22.8 | 47.1 | 22.5 | n/a | n/a | ok, 0.97× uncapped checks/s |
| Balanced | full | multi-buffer-x8 | BalancedMapped | 24 | 7391 | 737.3 | 32.46 | 34.32 | 43.94 | 51.60 | 201.0 | 33.9 | 48.0 | 22.7 | n/a | n/a | ok, 1.00× uncapped checks/s |
| Speed | latency | multi-buffer-x4-parallel | BalancedMapped | 1 | 2146 | 214.5 | 4.66 | 4.59 | 5.40 | 6.21 | 80.1 | 23.0 | 48.7 | 22.5 | n/a | n/a | ok, 0.99× uncapped checks/s |
| Speed | full | multi-buffer-x4-parallel | BalancedMapped | 24 | 5915 | 590.7 | 40.52 | 39.87 | 84.62 | 200.50 | 177.6 | 37.6 | 52.1 | 26.1 | n/a | n/a | ok, 1.00× uncapped checks/s |

A check: the chains of the exact account and of its bank's mask candidates, then one FindFirst of their hashes in the profile's
store (a miss, so every hash is looked up). Latency: one worker. Full-core: every worker runs checks in a loop with its own store;
Speed's checks are parallel themselves, so its workers share the cores. Peak working set: Process.PeakWorkingSet64 (Linux VmHWM).
Peak commit: Process.PeakPagedMemorySize64 (Windows), or under a Job Object its PeakProcessMemoryUsed when the child was killed.
The other memory columns are sampled at the child's end. Under a cap, the result compares checks/s with the uncapped run.

