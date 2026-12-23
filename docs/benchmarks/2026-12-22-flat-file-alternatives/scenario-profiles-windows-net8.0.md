## Scenario: profiles

- Date: 2026-12-22 00:07 +01:00
- OS: Microsoft Windows 10.0.26300 (X64)
- Runtime: .NET 8.0.34, X64
- Logical processors: 24
- Data set: real day 2026-12-14: 3,349,272 active, 349,067 exempt, 1,510 masks, 5,000 rounds (https://wykazpodatnikowvat.mf.gov.pl/plikplaski/20261214.7z)
- Data folder: ~\AppData\Local\OpenUrzednik\benchmarks\real

### Profiles: peak memory per store and per refresh, each in its own process

| Kind | Variant | Open or run ms | Lookups/s | Peak working set MB | Peak commit MB | Working set MB | Private MB | RssAnon MB | RssFile MB | Managed allocated MB |
|---|---|--:|--:|--:|--:|--:|--:|--:|--:|--:|
| idle | - | 0.0 | - | 29.9 | 8.7 | 29.5 | 8.4 | n/a | n/a | 0.8 |
| store | Baseline | 4.9 | 1,119,497 | 303.1 | 48.9 | 70.0 | 48.5 | n/a | n/a | 38.8 |
| store | MemoryRandomAccess | 5.9 | 200,491 | 70.4 | 49.1 | 70.1 | 48.7 | n/a | n/a | 39.6 |
| store | BalancedMapped | 3.6 | 2,304,149 | 300.5 | 48.9 | 69.4 | 47.8 | n/a | n/a | 38.8 |
| store | BalancedMappedHint | 3.8 | 2,333,189 | 300.5 | 48.9 | 69.4 | 47.8 | n/a | n/a | 38.8 |
| store | SpeedMappedPrefetch | 61.9 | 2,380,199 | 305.9 | 48.9 | 70.1 | 48.5 | n/a | n/a | 39.3 |
| store | SpeedManagedArray | 332.6 | 2,069,263 | 309.3 | 289.9 | 309.0 | 289.5 | n/a | n/a | 277.3 |
| refresh | Balanced | 15,657.0 | - | 114.3 | 88.0 | 114.0 | 87.6 | n/a | n/a | 76.3 |
| refresh | Memory | 14,976.9 | - | 118.1 | 92.3 | 117.3 | 90.9 | n/a | n/a | 86.0 |
| refresh | Speed | 12,141.2 | - | 125.4 | 105.8 | 120.3 | 96.7 | n/a | n/a | 98.4 |

Peak working set: Process.PeakWorkingSet64 (Linux VmHWM). Peak commit: Process.PeakPagedMemorySize64 (Windows: the peak of the
private bytes committed). The other columns are sampled at the child's end, after its work. A store's mapped pages count in its
working set (and RssFile) but are the shared page cache; Private and RssAnon are the store's own. Subtract the idle child's row
for what a variant adds to the runtime.

