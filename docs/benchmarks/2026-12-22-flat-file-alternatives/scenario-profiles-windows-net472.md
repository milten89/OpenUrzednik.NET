## Scenario: profiles

- Date: 2026-12-22 00:08 +01:00
- OS: Microsoft Windows 10.0.26300  (X64)
- Runtime: .NET Framework 4.8.10011.0, X64
- Logical processors: 24
- Data set: real day 2026-12-14: 3,349,272 active, 349,067 exempt, 1,510 masks, 5,000 rounds (https://wykazpodatnikowvat.mf.gov.pl/plikplaski/20261214.7z)
- Data folder: ~\AppData\Local\OpenUrzednik\benchmarks\real

### Profiles: peak memory per store and per refresh, each in its own process

| Kind | Variant | Open or run ms | Lookups/s | Peak working set MB | Peak commit MB | Working set MB | Private MB | RssAnon MB | RssFile MB | Managed allocated MB |
|---|---|--:|--:|--:|--:|--:|--:|--:|--:|--:|
| idle | - | 0.0 | - | 22.2 | 17.9 | 22.2 | 17.8 | n/a | n/a | n/a |
| store | Baseline | 6.3 | 1,529,804 | 324.5 | 94.2 | 91.2 | 92.7 | n/a | n/a | n/a |
| store | MemoryRandomAccess | 8.6 | 183,686 | 92.0 | 94.2 | 91.8 | 93.5 | n/a | n/a | n/a |
| store | BalancedMapped | 6.7 | 2,169,890 | 322.4 | 94.7 | 91.3 | 92.8 | n/a | n/a | n/a |
| store | BalancedMappedHint | 7.0 | 2,192,852 | 322.5 | 94.7 | 91.3 | 92.7 | n/a | n/a | n/a |
| store | SpeedMappedPrefetch | 61.7 | 2,107,633 | 329.0 | 94.7 | 91.9 | 93.3 | n/a | n/a | n/a |
| store | SpeedManagedArray | 203.6 | 2,577,098 | 311.4 | 315.4 | 310.6 | 314.2 | n/a | n/a | n/a |
| refresh | Balanced | 32,750.2 | - | 106.2 | 98.7 | 104.6 | 96.6 | n/a | n/a | n/a |
| refresh | Memory | 39,654.3 | - | 107.4 | 99.8 | 106.0 | 97.8 | n/a | n/a | n/a |
| refresh | Speed | 19,793.0 | - | 118.7 | 114.2 | 118.5 | 112.0 | n/a | n/a | n/a |

Peak working set: Process.PeakWorkingSet64 (Linux VmHWM). Peak commit: Process.PeakPagedMemorySize64 (Windows: the peak of the
private bytes committed). The other columns are sampled at the child's end, after its work. A store's mapped pages count in its
working set (and RssFile) but are the shared page cache; Private and RssAnon are the store's own. Subtract the idle child's row
for what a variant adds to the runtime.

