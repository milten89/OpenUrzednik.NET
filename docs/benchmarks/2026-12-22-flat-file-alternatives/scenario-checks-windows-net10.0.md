## Scenario: checks

- Date: 2026-12-22 01:08 +01:00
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
| idle | - | - | - | - | - | - | - | - | - | - | 30.7 | 8.6 | 30.4 | 8.5 | n/a | n/a | ok |
| Baseline | latency | baseline-sequential | Baseline | 1 | 152 | 15.2 | 65.59 | 63.43 | 81.83 | 92.63 | 51.7 | 23.5 | 49.3 | 23.0 | n/a | n/a | ok |
| Baseline | full | baseline-sequential | Baseline | 24 | 600 | 58.4 | 396.41 | 385.42 | 468.03 | 482.21 | 87.7 | 45.5 | 54.6 | 29.1 | n/a | n/a | ok |
| Memory | latency | multi-buffer-x8 | MemoryRandomAccess | 1 | 984 | 98.3 | 10.16 | 9.97 | 13.39 | 15.80 | 49.7 | 24.3 | 49.5 | 24.0 | n/a | n/a | ok |
| Memory | full | multi-buffer-x8 | MemoryRandomAccess | 24 | 8622 | 860.4 | 27.83 | 28.91 | 37.56 | 53.69 | 67.3 | 41.9 | 67.0 | 41.5 | n/a | n/a | ok |
| Balanced | latency | multi-buffer-x8 | BalancedMapped | 1 | 964 | 96.3 | 10.38 | 10.25 | 13.48 | 15.97 | 63.6 | 22.9 | 47.9 | 22.5 | n/a | n/a | ok |
| Balanced | full | multi-buffer-x8 | BalancedMapped | 24 | 8550 | 852.9 | 28.07 | 29.21 | 37.91 | 53.30 | 224.3 | 36.0 | 50.1 | 24.4 | n/a | n/a | ok |
| Speed | latency | multi-buffer-x4-parallel | BalancedMapped | 1 | 2621 | 262.1 | 3.81 | 3.53 | 5.18 | 5.72 | 86.1 | 23.4 | 49.0 | 22.7 | n/a | n/a | ok |
| Speed | full | multi-buffer-x4-parallel | BalancedMapped | 24 | 6675 | 666.8 | 35.90 | 35.33 | 60.60 | 93.86 | 191.0 | 39.7 | 52.5 | 26.8 | n/a | n/a | ok |

A check: the chains of the exact account and of its bank's mask candidates, then one FindFirst of their hashes in the profile's
store (a miss, so every hash is looked up). Latency: one worker. Full-core: every worker runs checks in a loop with its own store;
Speed's checks are parallel themselves, so its workers share the cores. Peak working set: Process.PeakWorkingSet64 (Linux VmHWM).
Peak commit: Process.PeakPagedMemorySize64 (Windows), or under a Job Object its PeakProcessMemoryUsed when the child was killed.
The other memory columns are sampled at the child's end. Under a cap, the result compares checks/s with the uncapped run.

