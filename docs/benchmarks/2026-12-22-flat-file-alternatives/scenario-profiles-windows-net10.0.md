## Scenario: profiles

- Date: 2026-12-22 00:06 +01:00
- OS: Microsoft Windows 10.0.26300 (X64)
- Runtime: .NET 10.0.16, X64
- Logical processors: 24
- Data set: real day 2026-12-14: 3,349,272 active, 349,067 exempt, 1,510 masks, 5,000 rounds (https://wykazpodatnikowvat.mf.gov.pl/plikplaski/20261214.7z)
- Data folder: ~\AppData\Local\OpenUrzednik\benchmarks\real

### Profiles: peak memory per store and per refresh, each in its own process

| Kind | Variant | Open or run ms | Lookups/s | Peak working set MB | Peak commit MB | Working set MB | Private MB | RssAnon MB | RssFile MB | Managed allocated MB |
|---|---|--:|--:|--:|--:|--:|--:|--:|--:|--:|
| idle | - | 0.0 | - | 30.2 | 8.5 | 29.8 | 8.4 | n/a | n/a | 0.7 |
| store | Baseline | 6.6 | 1,288,929 | 304.7 | 49.9 | 71.5 | 49.4 | n/a | n/a | 38.6 |
| store | MemoryRandomAccess | 7.2 | 192,738 | 72.9 | 50.9 | 72.5 | 50.5 | n/a | n/a | 39.4 |
| store | BalancedMapped | 3.8 | 2,268,401 | 302.5 | 49.8 | 71.4 | 49.3 | n/a | n/a | 38.6 |
| store | BalancedMappedHint | 3.9 | 2,239,775 | 302.5 | 49.7 | 71.4 | 49.3 | n/a | n/a | 38.6 |
| store | SpeedMappedPrefetch | 61.2 | 2,388,446 | 308.0 | 50.3 | 72.0 | 49.9 | n/a | n/a | 39.2 |
| store | SpeedManagedArray | 342.8 | 1,936,115 | 312.0 | 291.8 | 311.7 | 291.4 | n/a | n/a | 277.1 |
| refresh | Balanced | 13,489.3 | - | 114.7 | 88.4 | 114.2 | 87.3 | n/a | n/a | 76.2 |
| refresh | Memory | 13,864.5 | - | 117.7 | 91.6 | 117.3 | 91.1 | n/a | n/a | 85.9 |
| refresh | Speed | 11,881.1 | - | 126.9 | 104.4 | 126.6 | 101.2 | n/a | n/a | 98.3 |

Peak working set: Process.PeakWorkingSet64 (Linux VmHWM). Peak commit: Process.PeakPagedMemorySize64 (Windows: the peak of the
private bytes committed). The other columns are sampled at the child's end, after its work. A store's mapped pages count in its
working set (and RssFile) but are the shared page cache; Private and RssAnon are the store's own. Subtract the idle child's row
for what a variant adds to the runtime.

