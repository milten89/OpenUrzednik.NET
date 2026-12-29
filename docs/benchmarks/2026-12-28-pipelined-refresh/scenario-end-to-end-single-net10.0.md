## Scenario: end-to-end

- Date: 2026-12-29 00:27 +01:00
- OS: Microsoft Windows 10.0.26300 (X64)
- Runtime: .NET 10.0.16, X64
- Logical processors: 24
- Data set: real day 2026-12-14: 3,349,272 active, 349,067 exempt, 1,510 masks, 5,000 rounds (https://wykazpodatnikowvat.mf.gov.pl/plikplaski/20261214.7z)
- Data folder: ~\AppData\Local\Temp\claude\s\654825417835\scratchpad\cache\real

### End to end: a kept file to a checked day file (each run in a fresh process)

| Source | Run | Wall ms | Peak working set MB | Managed heap peak MB | Allocated MB | Work folder peak MB | Free-space drop MB | Day file MB |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| .7z (OpenArchiveAsync) | 1 | 15,891 | 118.1 | 76.9 | 76.7 | 487.5 | 494.0 | 237.7 |
| .7z (OpenArchiveAsync) | 2 | 12,959 | 117.9 | 76.6 | 76.4 | 487.5 | 489.4 | 237.7 |
| .7z (OpenArchiveAsync) | 3 | 12,865 | 118.2 | 76.7 | 76.4 | 487.5 | 493.0 | 237.7 |
| .7z (OpenArchiveAsync) | 4 | 12,615 | 118.2 | 76.6 | 76.4 | 487.5 | 497.0 | 237.7 |
| .7z (OpenArchiveAsync) | 5 | 12,779 | 117.7 | 76.6 | 76.4 | 487.5 | 496.3 | 237.7 |

Peak working set: the child process's Process.PeakWorkingSet64 (its whole life, runtime start-up included). Allocated:
GC.GetTotalAllocatedBytes on .NET (n/a on .NET Framework). The free-space drop is the volume's, so other processes' writes count too.

