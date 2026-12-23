## Scenario: checks

- Date: 2026-12-22 01:18 +01:00
- OS: Ubuntu 26.04.1 LTS (X64)
- Runtime: .NET 10.0.16, X64
- Logical processors: 24
- Data set: real day 2026-12-14: 3,349,272 active, 349,067 exempt, 1,510 masks, 5,000 rounds (https://wykazpodatnikowvat.mf.gov.pl/plikplaski/20261214.7z)
- Data folder: ~/.local/share/OpenUrzednik/benchmarks/real

Checks of made-up accounts at bank 13200022 (23 masks: 24 chains and lookups per check), 10 s each after 1 s of warm-up; full-core: 24 workers.

### Checks per profile, memory cap: none

Cap: none

| Profile | Mode | Chains | Store | Workers | Checks | Checks/s | Mean ms | p50 ms | p99 ms | Max ms | Peak working set MB | Peak commit MB | Working set MB | Private MB | RssAnon MB | RssFile MB | Result |
|---|---|---|---|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|---|
| idle | - | - | - | - | - | - | - | - | - | - | 38.8 | 0.0 | 38.8 | 68.9 | 3.4 | 32.9 | ok |
| Baseline | latency | baseline-sequential | Baseline | 1 | 148 | 14.8 | 67.44 | 65.99 | 81.48 | 86.15 | 101.1 | 0.0 | 65.1 | 91.9 | 19.2 | 41.8 | ok |
| Baseline | full | baseline-sequential | Baseline | 24 | 408 | 39.0 | 591.06 | 584.94 | 664.39 | 677.35 | 318.7 | 0.0 | 74.7 | 130.1 | 28.5 | 42.1 | ok |
| Memory | latency | multi-buffer-x8 | MemoryRandomAccess | 1 | 957 | 95.7 | 10.45 | 10.41 | 11.15 | 12.51 | 64.5 | 0.0 | 64.5 | 92.1 | 18.8 | 41.7 | ok |
| Memory | full | multi-buffer-x8 | MemoryRandomAccess | 24 | 8112 | 809.5 | 29.57 | 30.68 | 40.57 | 67.28 | 83.4 | 0.0 | 83.4 | 138.9 | 37.4 | 41.8 | ok |
| Balanced | latency | multi-buffer-x8 | BalancedMapped | 1 | 955 | 95.5 | 10.46 | 10.39 | 11.60 | 14.36 | 189.6 | 0.0 | 63.7 | 91.4 | 18.1 | 41.6 | ok |
| Balanced | full | multi-buffer-x8 | BalancedMapped | 24 | 8018 | 800.1 | 29.92 | 31.14 | 40.93 | 64.10 | 1,652.8 | 0.0 | 66.3 | 113.3 | 20.2 | 41.9 | ok |
| Speed | latency | multi-buffer-x4-parallel | BalancedMapped | 1 | 2198 | 219.7 | 4.55 | 4.49 | 5.38 | 16.37 | 255.8 | 0.0 | 66.9 | 169.9 | 19.9 | 42.4 | ok |
| Speed | full | multi-buffer-x4-parallel | BalancedMapped | 24 | 6067 | 605.4 | 39.53 | 38.36 | 71.34 | 168.82 | 1,366.3 | 0.0 | 70.0 | 456.0 | 22.7 | 42.6 | ok |

### Checks per profile, memory cap: 64 MiB (67.1 MB)

Cap: cgroup v2 through systemd-run --user --scope: MemoryMax=64M, MemorySwapMax=0

| Profile | Mode | Chains | Store | Workers | Checks | Checks/s | Mean ms | p50 ms | p99 ms | Max ms | Peak working set MB | Peak commit MB | Working set MB | Private MB | RssAnon MB | RssFile MB | Result |
|---|---|---|---|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|---|
| idle | - | - | - | - | - | - | - | - | - | - | 38.9 | 0.0 | 38.9 | 68.3 | 3.3 | 32.9 | ok |
| Baseline | latency | baseline-sequential | Baseline | 1 | 155 | 15.5 | 64.39 | 63.95 | 69.78 | 74.78 | 95.6 | 0.0 | 57.7 | 84.6 | 11.8 | 41.8 | ok, 1.05× uncapped checks/s |
| Baseline | full | baseline-sequential | Baseline | 24 | 308 | 29.7 | 762.26 | 755.90 | 896.00 | 921.38 | 291.6 | 0.0 | 70.4 | 125.2 | 24.3 | 42.0 | ok, 0.76× uncapped checks/s |
| Memory | latency | multi-buffer-x8 | MemoryRandomAccess | 1 | 956 | 95.6 | 10.45 | 10.38 | 11.70 | 12.40 | 57.2 | 0.0 | 57.2 | 84.2 | 11.5 | 41.8 | ok, 1.00× uncapped checks/s |
| Memory | full | multi-buffer-x8 | MemoryRandomAccess | 24 | 7836 | 781.6 | 30.62 | 31.56 | 43.68 | 73.08 | 75.9 | 0.0 | 75.9 | 131.4 | 29.9 | 41.8 | ok, 0.97× uncapped checks/s |
| Balanced | latency | multi-buffer-x8 | BalancedMapped | 1 | 961 | 96.0 | 10.41 | 10.35 | 11.43 | 13.38 | 182.8 | 0.0 | 56.5 | 83.4 | 10.7 | 41.8 | ok, 1.01× uncapped checks/s |
| Balanced | full | multi-buffer-x8 | BalancedMapped | 24 | 7856 | 784.2 | 30.53 | 31.52 | 42.81 | 65.10 | 1,620.6 | 0.0 | 58.9 | 105.2 | 12.7 | 42.0 | ok, 0.98× uncapped checks/s |
| Speed | latency | multi-buffer-x4-parallel | BalancedMapped | 1 | 2116 | 211.6 | 4.72 | 4.66 | 5.92 | 8.45 | 245.7 | 0.0 | 59.7 | 162.0 | 12.6 | 42.5 | ok, 0.96× uncapped checks/s |
| Speed | full | multi-buffer-x4-parallel | BalancedMapped | 24 | 6146 | 613.1 | 39.03 | 37.52 | 70.21 | 116.13 | 1,377.2 | 0.0 | 62.6 | 456.2 | 15.2 | 42.7 | ok, 1.01× uncapped checks/s |

### Checks per profile, memory cap: 128 MiB (134.2 MB)

Cap: cgroup v2 through systemd-run --user --scope: MemoryMax=128M, MemorySwapMax=0

| Profile | Mode | Chains | Store | Workers | Checks | Checks/s | Mean ms | p50 ms | p99 ms | Max ms | Peak working set MB | Peak commit MB | Working set MB | Private MB | RssAnon MB | RssFile MB | Result |
|---|---|---|---|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|---|
| idle | - | - | - | - | - | - | - | - | - | - | 38.9 | 0.0 | 38.9 | 68.5 | 3.3 | 33.0 | ok |
| Baseline | latency | baseline-sequential | Baseline | 1 | 149 | 14.8 | 67.42 | 66.51 | 75.13 | 81.22 | 101.8 | 0.0 | 65.1 | 91.8 | 19.1 | 41.8 | ok, 1.00× uncapped checks/s |
| Baseline | full | baseline-sequential | Baseline | 24 | 397 | 38.6 | 593.27 | 597.20 | 664.91 | 686.81 | 315.9 | 0.0 | 74.9 | 138.3 | 28.6 | 42.1 | ok, 0.99× uncapped checks/s |
| Memory | latency | multi-buffer-x8 | MemoryRandomAccess | 1 | 952 | 95.2 | 10.51 | 10.41 | 11.74 | 13.88 | 64.4 | 0.0 | 64.4 | 91.8 | 18.8 | 41.6 | ok, 0.99× uncapped checks/s |
| Memory | full | multi-buffer-x8 | MemoryRandomAccess | 24 | 7869 | 785.0 | 30.50 | 31.54 | 42.51 | 68.46 | 83.3 | 0.0 | 83.3 | 138.8 | 37.4 | 41.7 | ok, 0.97× uncapped checks/s |
| Balanced | latency | multi-buffer-x8 | BalancedMapped | 1 | 957 | 95.7 | 10.44 | 10.36 | 11.80 | 12.86 | 189.5 | 0.0 | 63.6 | 91.0 | 18.0 | 41.6 | ok, 1.00× uncapped checks/s |
| Balanced | full | multi-buffer-x8 | BalancedMapped | 24 | 7957 | 793.7 | 30.16 | 31.41 | 41.26 | 70.99 | 1,646.1 | 0.0 | 66.3 | 112.9 | 20.2 | 42.0 | ok, 0.99× uncapped checks/s |
| Speed | latency | multi-buffer-x4-parallel | BalancedMapped | 1 | 2161 | 216.1 | 4.63 | 4.57 | 5.83 | 6.68 | 254.7 | 0.0 | 66.5 | 160.6 | 19.4 | 42.5 | ok, 0.98× uncapped checks/s |
| Speed | full | multi-buffer-x4-parallel | BalancedMapped | 24 | 6102 | 608.9 | 39.29 | 37.63 | 74.00 | 127.02 | 1,382.7 | 0.0 | 70.6 | 455.9 | 23.2 | 42.7 | ok, 1.01× uncapped checks/s |

### Checks per profile, memory cap: 256 MiB (268.4 MB)

Cap: cgroup v2 through systemd-run --user --scope: MemoryMax=256M, MemorySwapMax=0

| Profile | Mode | Chains | Store | Workers | Checks | Checks/s | Mean ms | p50 ms | p99 ms | Max ms | Peak working set MB | Peak commit MB | Working set MB | Private MB | RssAnon MB | RssFile MB | Result |
|---|---|---|---|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|---|
| idle | - | - | - | - | - | - | - | - | - | - | 38.9 | 0.0 | 38.9 | 68.8 | 3.3 | 33.0 | ok |
| Baseline | latency | baseline-sequential | Baseline | 1 | 149 | 14.9 | 66.92 | 66.45 | 74.41 | 75.58 | 102.2 | 0.0 | 65.2 | 91.8 | 19.1 | 41.9 | ok, 1.01× uncapped checks/s |
| Baseline | full | baseline-sequential | Baseline | 24 | 377 | 35.9 | 638.18 | 632.83 | 758.92 | 771.49 | 311.3 | 0.0 | 74.8 | 130.0 | 28.5 | 42.2 | ok, 0.92× uncapped checks/s |
| Memory | latency | multi-buffer-x8 | MemoryRandomAccess | 1 | 958 | 95.7 | 10.44 | 10.37 | 11.76 | 12.54 | 64.4 | 0.0 | 64.4 | 92.1 | 18.8 | 41.6 | ok, 1.00× uncapped checks/s |
| Memory | full | multi-buffer-x8 | MemoryRandomAccess | 24 | 7910 | 789.0 | 30.34 | 31.46 | 41.59 | 139.19 | 83.3 | 0.0 | 83.3 | 138.8 | 37.4 | 41.7 | ok, 0.97× uncapped checks/s |
| Balanced | latency | multi-buffer-x8 | BalancedMapped | 1 | 961 | 96.0 | 10.41 | 10.36 | 11.51 | 12.86 | 190.2 | 0.0 | 63.7 | 91.3 | 18.0 | 41.7 | ok, 1.01× uncapped checks/s |
| Balanced | full | multi-buffer-x8 | BalancedMapped | 24 | 7917 | 789.9 | 30.30 | 31.48 | 41.37 | 82.47 | 1,631.3 | 0.0 | 66.3 | 113.2 | 20.2 | 41.9 | ok, 0.99× uncapped checks/s |
| Speed | latency | multi-buffer-x4-parallel | BalancedMapped | 1 | 2168 | 216.8 | 4.61 | 4.56 | 5.60 | 8.43 | 254.3 | 0.0 | 66.1 | 169.1 | 19.2 | 42.3 | ok, 0.99× uncapped checks/s |
| Speed | full | multi-buffer-x4-parallel | BalancedMapped | 24 | 6225 | 621.4 | 38.51 | 36.99 | 71.93 | 110.82 | 1,392.9 | 0.0 | 70.3 | 447.3 | 22.9 | 42.6 | ok, 1.03× uncapped checks/s |

A check: the chains of the exact account and of its bank's mask candidates, then one FindFirst of their hashes in the profile's
store (a miss, so every hash is looked up). Latency: one worker. Full-core: every worker runs checks in a loop with its own store;
Speed's checks are parallel themselves, so its workers share the cores. Peak working set: Process.PeakWorkingSet64 (Linux VmHWM).
Peak commit: Process.PeakPagedMemorySize64 (Windows), or under a Job Object its PeakProcessMemoryUsed when the child was killed.
The other memory columns are sampled at the child's end. Under a cap, the result compares checks/s with the uncapped run.

