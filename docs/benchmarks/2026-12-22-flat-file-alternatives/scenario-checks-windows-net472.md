## Scenario: checks

- Date: 2026-12-22 00:56 +01:00
- OS: Microsoft Windows 10.0.26300  (X64)
- Runtime: .NET Framework 4.8.10011.0, X64
- Logical processors: 24
- Data set: real day 2026-12-14: 3,349,272 active, 349,067 exempt, 1,510 masks, 5,000 rounds (https://wykazpodatnikowvat.mf.gov.pl/plikplaski/20261214.7z)
- Data folder: ~\AppData\Local\OpenUrzednik\benchmarks\real

Checks of made-up accounts at bank 13200022 (23 masks: 24 chains and lookups per check), 10 s each after 1 s of warm-up; full-core: 24 workers.

### Checks per profile, memory cap: none

Cap: none

| Profile | Mode | Chains | Store | Workers | Checks | Checks/s | Mean ms | p50 ms | p99 ms | Max ms | Peak working set MB | Peak commit MB | Working set MB | Private MB | RssAnon MB | RssFile MB | Result |
|---|---|---|---|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|---|
| idle | - | - | - | - | - | - | - | - | - | - | 22.2 | 17.5 | 22.2 | 17.6 | n/a | n/a | ok |
| Baseline | latency | baseline-sequential | Baseline | 1 | 38 | 3.7 | 267.00 | 264.43 | 286.66 | 286.66 | 33.2 | 25.7 | 32.7 | 25.0 | n/a | n/a | ok |
| Baseline | full | baseline-sequential | Baseline | 24 | 0 | NaN | NaN | NaN | NaN | NaN | 48.4 | 44.4 | 40.0 | 31.6 | n/a | n/a | ok |
| Memory | latency | fused-scalar-sequential | MemoryRandomAccess | 1 | 195 | 19.5 | 51.17 | 50.92 | 56.19 | 56.36 | 33.1 | 25.8 | 33.0 | 25.4 | n/a | n/a | ok |
| Memory | full | fused-scalar-sequential | MemoryRandomAccess | 24 | 1433 | 141.8 | 167.80 | 175.81 | 206.74 | 229.60 | 49.8 | 46.4 | 49.5 | 45.0 | n/a | n/a | ok |
| Balanced | latency | fused-scalar-sequential | BalancedMapped | 1 | 186 | 18.6 | 53.51 | 51.18 | 80.95 | 88.12 | 35.5 | 25.9 | 32.4 | 24.7 | n/a | n/a | ok |
| Balanced | full | fused-scalar-sequential | BalancedMapped | 24 | 1421 | 140.6 | 168.80 | 175.45 | 210.04 | 231.37 | 78.2 | 37.5 | 32.7 | 25.0 | n/a | n/a | ok |
| Speed | latency | fused-scalar-parallel | BalancedMapped | 1 | 1176 | 117.6 | 8.50 | 8.53 | 10.75 | 14.47 | 55.6 | 28.4 | 36.5 | 27.9 | n/a | n/a | ok |
| Speed | full | fused-scalar-parallel | BalancedMapped | 24 | 1433 | 142.3 | 166.70 | 157.78 | 253.39 | 1,543.58 | 82.7 | 40.3 | 37.1 | 28.9 | n/a | n/a | ok |

### Checks per profile, memory cap: 64 MiB (67.1 MB)

Cap: Job Object: commit ≤ 64 MiB (JOB_OBJECT_LIMIT_PROCESS_MEMORY); the job refused JOB_OBJECT_LIMIT_WORKINGSET (error 1314, ERROR_PRIVILEGE_NOT_HELD), working set ≤ 64 MiB (SetProcessWorkingSetSizeEx on the child, QUOTA_LIMITS_HARDWS_MAX_ENABLE)

| Profile | Mode | Chains | Store | Workers | Checks | Checks/s | Mean ms | p50 ms | p99 ms | Max ms | Peak working set MB | Peak commit MB | Working set MB | Private MB | RssAnon MB | RssFile MB | Result |
|---|---|---|---|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|---|
| idle | - | - | - | - | - | - | - | - | - | - | 22.2 | 17.5 | 22.2 | 17.6 | n/a | n/a | ok |
| Baseline | latency | baseline-sequential | Baseline | 1 | 37 | 3.6 | 272.43 | 267.05 | 333.64 | 333.64 | 33.1 | 25.7 | 32.7 | 24.9 | n/a | n/a | ok, 0.98× uncapped checks/s |
| Baseline | full | baseline-sequential | Baseline | 24 | 0 | NaN | NaN | NaN | NaN | NaN | 48.2 | 44.4 | 39.8 | 31.5 | n/a | n/a | ok |
| Memory | latency | fused-scalar-sequential | MemoryRandomAccess | 1 | 191 | 19.1 | 52.28 | 51.13 | 64.49 | 71.13 | 33.1 | 25.9 | 33.1 | 25.5 | n/a | n/a | ok, 0.98× uncapped checks/s |
| Memory | full | fused-scalar-sequential | MemoryRandomAccess | 24 | 1432 | 141.5 | 167.20 | 172.00 | 199.04 | 214.64 | 49.8 | 46.4 | 49.6 | 45.0 | n/a | n/a | ok, 1.00× uncapped checks/s |
| Balanced | latency | fused-scalar-sequential | BalancedMapped | 1 | 188 | 18.7 | 53.30 | 51.26 | 77.50 | 84.99 | 35.5 | 25.8 | 32.4 | 24.6 | n/a | n/a | ok, 1.01× uncapped checks/s |
| Balanced | full | fused-scalar-sequential | BalancedMapped | 24 | 1440 | 142.3 | 165.57 | 172.04 | 210.42 | 251.35 | 67.1 | 37.5 | 30.0 | 25.0 | n/a | n/a | ok, 1.01× uncapped checks/s |
| Speed | latency | fused-scalar-parallel | BalancedMapped | 1 | 1191 | 119.1 | 8.40 | 8.42 | 10.71 | 13.00 | 55.9 | 28.4 | 36.4 | 27.7 | n/a | n/a | ok, 1.01× uncapped checks/s |
| Speed | full | fused-scalar-parallel | BalancedMapped | 24 | 1448 | 143.8 | 164.95 | 165.12 | 241.42 | 278.60 | 67.1 | 40.2 | 33.1 | 28.8 | n/a | n/a | ok, 1.01× uncapped checks/s |

### Checks per profile, memory cap: 128 MiB (134.2 MB)

Cap: Job Object: commit ≤ 128 MiB (JOB_OBJECT_LIMIT_PROCESS_MEMORY); the job refused JOB_OBJECT_LIMIT_WORKINGSET (error 1314, ERROR_PRIVILEGE_NOT_HELD), working set ≤ 128 MiB (SetProcessWorkingSetSizeEx on the child, QUOTA_LIMITS_HARDWS_MAX_ENABLE)

| Profile | Mode | Chains | Store | Workers | Checks | Checks/s | Mean ms | p50 ms | p99 ms | Max ms | Peak working set MB | Peak commit MB | Working set MB | Private MB | RssAnon MB | RssFile MB | Result |
|---|---|---|---|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|---|
| idle | - | - | - | - | - | - | - | - | - | - | 22.2 | 17.5 | 22.2 | 17.6 | n/a | n/a | ok |
| Baseline | latency | baseline-sequential | Baseline | 1 | 37 | 3.6 | 272.60 | 265.76 | 323.80 | 323.80 | 33.1 | 25.7 | 32.7 | 24.9 | n/a | n/a | ok, 0.98× uncapped checks/s |
| Baseline | full | baseline-sequential | Baseline | 24 | 0 | NaN | NaN | NaN | NaN | NaN | 48.2 | 44.3 | 39.8 | 31.5 | n/a | n/a | ok |
| Memory | latency | fused-scalar-sequential | MemoryRandomAccess | 1 | 192 | 19.2 | 52.01 | 51.14 | 61.88 | 62.15 | 33.1 | 25.8 | 33.1 | 25.4 | n/a | n/a | ok, 0.98× uncapped checks/s |
| Memory | full | fused-scalar-sequential | MemoryRandomAccess | 24 | 1454 | 143.6 | 165.41 | 172.53 | 201.53 | 220.12 | 49.8 | 46.4 | 49.6 | 45.0 | n/a | n/a | ok, 1.01× uncapped checks/s |
| Balanced | latency | fused-scalar-sequential | BalancedMapped | 1 | 193 | 19.2 | 52.04 | 51.05 | 63.51 | 65.80 | 35.6 | 25.8 | 32.4 | 24.6 | n/a | n/a | ok, 1.03× uncapped checks/s |
| Balanced | full | fused-scalar-sequential | BalancedMapped | 24 | 1444 | 142.5 | 166.64 | 174.31 | 204.47 | 218.91 | 78.7 | 37.6 | 32.7 | 25.0 | n/a | n/a | ok, 1.01× uncapped checks/s |
| Speed | latency | fused-scalar-parallel | BalancedMapped | 1 | 1174 | 117.3 | 8.52 | 8.52 | 10.86 | 12.55 | 55.6 | 28.4 | 36.4 | 27.7 | n/a | n/a | ok, 1.00× uncapped checks/s |
| Speed | full | fused-scalar-parallel | BalancedMapped | 24 | 1435 | 142.2 | 167.18 | 163.34 | 255.95 | 1,112.14 | 82.7 | 40.3 | 37.1 | 29.0 | n/a | n/a | ok, 1.00× uncapped checks/s |

### Checks per profile, memory cap: 256 MiB (268.4 MB)

Cap: Job Object: commit ≤ 256 MiB (JOB_OBJECT_LIMIT_PROCESS_MEMORY); the job refused JOB_OBJECT_LIMIT_WORKINGSET (error 1314, ERROR_PRIVILEGE_NOT_HELD), working set ≤ 256 MiB (SetProcessWorkingSetSizeEx on the child, QUOTA_LIMITS_HARDWS_MAX_ENABLE)

| Profile | Mode | Chains | Store | Workers | Checks | Checks/s | Mean ms | p50 ms | p99 ms | Max ms | Peak working set MB | Peak commit MB | Working set MB | Private MB | RssAnon MB | RssFile MB | Result |
|---|---|---|---|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|---|
| idle | - | - | - | - | - | - | - | - | - | - | 22.2 | 17.5 | 22.2 | 17.6 | n/a | n/a | ok |
| Baseline | latency | baseline-sequential | Baseline | 1 | 37 | 3.7 | 270.43 | 264.59 | 325.83 | 325.83 | 33.2 | 25.7 | 32.7 | 24.9 | n/a | n/a | ok, 0.98× uncapped checks/s |
| Baseline | full | baseline-sequential | Baseline | 24 | 0 | NaN | NaN | NaN | NaN | NaN | 47.0 | 43.2 | 38.6 | 30.3 | n/a | n/a | ok |
| Memory | latency | fused-scalar-sequential | MemoryRandomAccess | 1 | 188 | 18.8 | 53.07 | 51.18 | 71.89 | 78.85 | 33.1 | 25.9 | 33.1 | 25.5 | n/a | n/a | ok, 0.96× uncapped checks/s |
| Memory | full | fused-scalar-sequential | MemoryRandomAccess | 24 | 1427 | 141.2 | 168.27 | 173.72 | 207.01 | 213.88 | 49.8 | 46.4 | 49.6 | 45.0 | n/a | n/a | ok, 1.00× uncapped checks/s |
| Balanced | latency | fused-scalar-sequential | BalancedMapped | 1 | 191 | 19.0 | 52.33 | 51.09 | 72.27 | 72.44 | 35.6 | 25.9 | 32.4 | 24.7 | n/a | n/a | ok, 1.02× uncapped checks/s |
| Balanced | full | fused-scalar-sequential | BalancedMapped | 24 | 1452 | 143.4 | 165.24 | 172.62 | 204.64 | 215.75 | 78.7 | 37.6 | 32.8 | 25.0 | n/a | n/a | ok, 1.02× uncapped checks/s |
| Speed | latency | fused-scalar-parallel | BalancedMapped | 1 | 1185 | 118.4 | 8.44 | 8.45 | 10.73 | 11.39 | 56.2 | 28.6 | 36.8 | 28.3 | n/a | n/a | ok, 1.01× uncapped checks/s |
| Speed | full | fused-scalar-parallel | BalancedMapped | 24 | 1427 | 141.6 | 167.38 | 161.90 | 263.73 | 337.19 | 82.9 | 40.6 | 37.3 | 29.2 | n/a | n/a | ok, 0.99× uncapped checks/s |

A check: the chains of the exact account and of its bank's mask candidates, then one FindFirst of their hashes in the profile's
store (a miss, so every hash is looked up). Latency: one worker. Full-core: every worker runs checks in a loop with its own store;
Speed's checks are parallel themselves, so its workers share the cores. Peak working set: Process.PeakWorkingSet64 (Linux VmHWM).
Peak commit: Process.PeakPagedMemorySize64 (Windows), or under a Job Object its PeakProcessMemoryUsed when the child was killed.
The other memory columns are sampled at the child's end. Under a cap, the result compares checks/s with the uncapped run.

