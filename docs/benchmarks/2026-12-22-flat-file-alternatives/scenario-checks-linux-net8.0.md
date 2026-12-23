## Scenario: checks

- Date: 2026-12-22 04:44 +01:00
- OS: Ubuntu 26.04.1 LTS (X64)
- Runtime: .NET 8.0.34, X64
- Logical processors: 24
- Data set: real day 2026-12-14: 3,349,272 active, 349,067 exempt, 1,510 masks, 5,000 rounds (https://wykazpodatnikowvat.mf.gov.pl/plikplaski/20261214.7z)
- Data folder: ~/.local/share/OpenUrzednik/benchmarks/real

Checks of made-up accounts at bank 13200022 (23 masks: 24 chains and lookups per check), 10 s each after 1 s of warm-up; full-core: 24 workers.

### Checks per profile, memory cap: none

Cap: none

| Profile | Mode | Chains | Store | Workers | Checks | Checks/s | Mean ms | p50 ms | p99 ms | Max ms | Peak working set MB | Peak commit MB | Working set MB | Private MB | RssAnon MB | RssFile MB | Result |
|---|---|---|---|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|---|
| idle | - | - | - | - | - | - | - | - | - | - | 37.9 | 0.0 | 37.9 | 68.6 | 3.7 | 30.4 | ok |
| Baseline | latency | baseline-sequential | Baseline | 1 | 123 | 12.3 | 81.47 | 80.76 | 88.58 | 88.68 | 280.0 | 0.0 | 62.3 | 90.8 | 18.7 | 38.1 | ok |
| Baseline | full | baseline-sequential | Baseline | 24 | 336 | 32.1 | 697.81 | 694.60 | 761.59 | 769.78 | 3,089.1 | 0.0 | 71.6 | 128.6 | 27.5 | 38.4 | ok |
| Memory | latency | multi-buffer-x8 | MemoryRandomAccess | 1 | 893 | 89.3 | 11.20 | 11.15 | 12.28 | 13.87 | 61.8 | 0.0 | 61.8 | 91.3 | 18.6 | 38.0 | ok |
| Memory | full | multi-buffer-x8 | MemoryRandomAccess | 24 | 7093 | 707.7 | 33.82 | 35.15 | 46.65 | 78.92 | 79.3 | 0.0 | 79.3 | 136.7 | 35.9 | 38.1 | ok |
| Balanced | latency | multi-buffer-x8 | BalancedMapped | 1 | 897 | 89.7 | 11.15 | 11.10 | 12.53 | 15.27 | 294.8 | 0.0 | 61.0 | 90.6 | 17.8 | 38.0 | ok |
| Balanced | full | multi-buffer-x8 | BalancedMapped | 24 | 7060 | 704.2 | 33.98 | 35.26 | 47.35 | 75.05 | 5,626.3 | 0.0 | 62.3 | 111.2 | 18.7 | 38.2 | ok |
| Speed | latency | multi-buffer-x4-parallel | BalancedMapped | 1 | 2027 | 202.7 | 4.93 | 4.90 | 5.75 | 6.46 | 298.8 | 0.0 | 64.3 | 168.7 | 19.2 | 39.1 | ok |
| Speed | full | multi-buffer-x4-parallel | BalancedMapped | 24 | 5685 | 567.4 | 42.17 | 40.77 | 73.04 | 96.01 | 5,588.4 | 0.0 | 67.6 | 497.2 | 22.4 | 39.2 | ok |

### Checks per profile, memory cap: 64 MiB (67.1 MB)

Cap: cgroup v2 through systemd-run --user --scope: MemoryMax=64M, MemorySwapMax=0

| Profile | Mode | Chains | Store | Workers | Checks | Checks/s | Mean ms | p50 ms | p99 ms | Max ms | Peak working set MB | Peak commit MB | Working set MB | Private MB | RssAnon MB | RssFile MB | Result |
|---|---|---|---|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|---|
| idle | - | - | - | - | - | - | - | - | - | - | 37.7 | 0.0 | 37.7 | 67.8 | 3.4 | 30.4 | ok |
| Baseline | latency | baseline-sequential | Baseline | 1 | 122 | 12.1 | 82.16 | 81.03 | 90.85 | 91.87 | 272.5 | 0.0 | 54.8 | 83.3 | 11.1 | 38.2 | ok, 0.99× uncapped checks/s |
| Baseline | full | baseline-sequential | Baseline | 24 | 263 | 25.6 | 861.20 | 857.08 | 950.08 | 990.55 | 2,940.7 | 0.0 | 66.5 | 123.2 | 22.6 | 38.3 | ok, 0.80× uncapped checks/s |
| Memory | latency | multi-buffer-x8 | MemoryRandomAccess | 1 | 893 | 89.2 | 11.20 | 11.12 | 12.42 | 14.56 | 54.0 | 0.0 | 54.0 | 83.2 | 10.9 | 37.9 | ok, 1.00× uncapped checks/s |
| Memory | full | multi-buffer-x8 | MemoryRandomAccess | 24 | 7079 | 706.2 | 33.88 | 35.19 | 46.99 | 63.35 | 71.5 | 0.0 | 71.5 | 129.0 | 28.3 | 37.9 | ok, 1.00× uncapped checks/s |
| Balanced | latency | multi-buffer-x8 | BalancedMapped | 1 | 897 | 89.6 | 11.14 | 11.09 | 12.38 | 15.65 | 286.9 | 0.0 | 53.2 | 82.4 | 10.2 | 37.8 | ok, 1.00× uncapped checks/s |
| Balanced | full | multi-buffer-x8 | BalancedMapped | 24 | 7121 | 710.4 | 33.68 | 34.99 | 45.00 | 86.81 | 5,621.7 | 0.0 | 54.5 | 103.0 | 11.0 | 38.2 | ok, 1.01× uncapped checks/s |
| Speed | latency | multi-buffer-x4-parallel | BalancedMapped | 1 | 2047 | 204.6 | 4.89 | 4.85 | 5.82 | 7.11 | 290.9 | 0.0 | 56.9 | 152.1 | 11.7 | 39.2 | ok, 1.01× uncapped checks/s |
| Speed | full | multi-buffer-x4-parallel | BalancedMapped | 24 | 5694 | 568.2 | 42.12 | 40.01 | 79.24 | 107.54 | 5,584.1 | 0.0 | 59.8 | 488.8 | 14.5 | 39.3 | ok, 1.00× uncapped checks/s |

### Checks per profile, memory cap: 128 MiB (134.2 MB)

Cap: cgroup v2 through systemd-run --user --scope: MemoryMax=128M, MemorySwapMax=0

| Profile | Mode | Chains | Store | Workers | Checks | Checks/s | Mean ms | p50 ms | p99 ms | Max ms | Peak working set MB | Peak commit MB | Working set MB | Private MB | RssAnon MB | RssFile MB | Result |
|---|---|---|---|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|---|
| idle | - | - | - | - | - | - | - | - | - | - | 37.6 | 0.0 | 37.6 | 68.1 | 3.4 | 30.4 | ok |
| Baseline | latency | baseline-sequential | Baseline | 1 | 123 | 12.3 | 81.16 | 80.63 | 90.24 | 98.22 | 279.7 | 0.0 | 62.0 | 90.6 | 18.4 | 38.0 | ok, 1.00× uncapped checks/s |
| Baseline | full | baseline-sequential | Baseline | 24 | 311 | 30.3 | 745.58 | 743.82 | 820.78 | 830.82 | 3,042.6 | 0.0 | 71.0 | 127.9 | 27.1 | 38.4 | ok, 0.94× uncapped checks/s |
| Memory | latency | multi-buffer-x8 | MemoryRandomAccess | 1 | 893 | 89.2 | 11.20 | 11.14 | 12.49 | 13.86 | 61.6 | 0.0 | 61.6 | 90.8 | 18.3 | 38.1 | ok, 1.00× uncapped checks/s |
| Memory | full | multi-buffer-x8 | MemoryRandomAccess | 24 | 7058 | 704.1 | 34.00 | 35.36 | 47.28 | 76.23 | 78.9 | 0.0 | 78.9 | 136.4 | 35.7 | 38.0 | ok, 0.99× uncapped checks/s |
| Balanced | latency | multi-buffer-x8 | BalancedMapped | 1 | 896 | 89.6 | 11.16 | 11.09 | 12.81 | 16.90 | 294.1 | 0.0 | 60.7 | 90.0 | 17.5 | 37.9 | ok, 1.00× uncapped checks/s |
| Balanced | full | multi-buffer-x8 | BalancedMapped | 24 | 7165 | 714.7 | 33.48 | 34.93 | 44.88 | 60.48 | 5,625.0 | 0.0 | 62.2 | 110.6 | 18.5 | 38.4 | ok, 1.01× uncapped checks/s |
| Speed | latency | multi-buffer-x4-parallel | BalancedMapped | 1 | 2038 | 203.8 | 4.91 | 4.87 | 5.78 | 20.58 | 298.1 | 0.0 | 64.2 | 168.3 | 19.0 | 39.2 | ok, 1.01× uncapped checks/s |
| Speed | full | multi-buffer-x4-parallel | BalancedMapped | 24 | 5678 | 566.4 | 42.23 | 40.03 | 76.64 | 110.45 | 5,595.7 | 0.0 | 67.4 | 496.7 | 22.1 | 39.3 | ok, 1.00× uncapped checks/s |

### Checks per profile, memory cap: 256 MiB (268.4 MB)

Cap: cgroup v2 through systemd-run --user --scope: MemoryMax=256M, MemorySwapMax=0

| Profile | Mode | Chains | Store | Workers | Checks | Checks/s | Mean ms | p50 ms | p99 ms | Max ms | Peak working set MB | Peak commit MB | Working set MB | Private MB | RssAnon MB | RssFile MB | Result |
|---|---|---|---|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|---|
| idle | - | - | - | - | - | - | - | - | - | - | 37.5 | 0.0 | 37.5 | 68.4 | 3.4 | 30.3 | ok |
| Baseline | latency | baseline-sequential | Baseline | 1 | 120 | 12.0 | 83.00 | 82.13 | 91.05 | 91.80 | 279.6 | 0.0 | 62.1 | 90.6 | 18.4 | 38.2 | ok, 0.98× uncapped checks/s |
| Baseline | full | baseline-sequential | Baseline | 24 | 334 | 32.7 | 700.17 | 694.93 | 773.20 | 787.94 | 3,085.5 | 0.0 | 71.0 | 128.2 | 27.1 | 38.3 | ok, 1.02× uncapped checks/s |
| Memory | latency | multi-buffer-x8 | MemoryRandomAccess | 1 | 892 | 89.2 | 11.21 | 11.16 | 12.21 | 13.86 | 61.6 | 0.0 | 61.6 | 91.0 | 18.3 | 38.1 | ok, 1.00× uncapped checks/s |
| Memory | full | multi-buffer-x8 | MemoryRandomAccess | 24 | 7099 | 708.1 | 33.80 | 35.06 | 45.99 | 135.69 | 79.0 | 0.0 | 79.0 | 136.4 | 35.7 | 38.0 | ok, 1.00× uncapped checks/s |
| Balanced | latency | multi-buffer-x8 | BalancedMapped | 1 | 896 | 89.5 | 11.16 | 11.11 | 12.41 | 13.28 | 294.4 | 0.0 | 60.7 | 90.3 | 17.5 | 38.0 | ok, 1.00× uncapped checks/s |
| Balanced | full | multi-buffer-x8 | BalancedMapped | 24 | 7088 | 707.1 | 33.84 | 35.13 | 46.73 | 73.69 | 5,625.6 | 0.0 | 62.0 | 110.9 | 18.5 | 38.2 | ok, 1.00× uncapped checks/s |
| Speed | latency | multi-buffer-x4-parallel | BalancedMapped | 1 | 2046 | 204.6 | 4.88 | 4.86 | 5.69 | 12.09 | 298.4 | 0.0 | 64.2 | 160.1 | 19.1 | 39.1 | ok, 1.01× uncapped checks/s |
| Speed | full | multi-buffer-x4-parallel | BalancedMapped | 24 | 5679 | 566.7 | 42.23 | 40.52 | 77.06 | 120.01 | 5,594.6 | 0.0 | 66.9 | 454.2 | 21.6 | 39.3 | ok, 1.00× uncapped checks/s |

A check: the chains of the exact account and of its bank's mask candidates, then one FindFirst of their hashes in the profile's
store (a miss, so every hash is looked up). Latency: one worker. Full-core: every worker runs checks in a loop with its own store;
Speed's checks are parallel themselves, so its workers share the cores. Peak working set: Process.PeakWorkingSet64 (Linux VmHWM).
Peak commit: Process.PeakPagedMemorySize64 (Windows), or under a Job Object its PeakProcessMemoryUsed when the child was killed.
The other memory columns are sampled at the child's end. Under a cap, the result compares checks/s with the uncapped run.

