## Scenario: end-to-end

- Date: 2026-12-27 03:42 +01:00
- OS: Microsoft Windows 10.0.26300 (X64)
- Runtime: .NET 10.0.16, X64
- Logical processors: 24
- Data set: real day 2026-12-14: 3,349,272 active, 349,067 exempt, 1,510 masks, 5,000 rounds (https://wykazpodatnikowvat.mf.gov.pl/plikplaski/20261214.7z)
- Data folder: ~\AppData\Local\OpenUrzednik\benchmarks\real

### End to end: a kept file to a checked day file (each run in a fresh process)

| Source | Run | Wall ms | Peak working set MB | Managed heap peak MB | Allocated MB | Work folder peak MB | Free-space drop MB | Day file MB |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| .7z (OpenArchiveAsync) | 1 | 15,289 | 116.1 | 73.8 | 73.6 | 487.0 | 491.5 | 237.3 |
| .7z (OpenArchiveAsync) | 2 | 14,889 | 116.3 | 73.8 | 73.6 | 487.0 | 498.0 | 237.3 |
| .7z (OpenArchiveAsync) | 3 | 14,928 | 116.1 | 73.8 | 73.6 | 487.0 | 491.5 | 237.3 |
| binary (OpenBinaryAsync) | 1 | 546 | 40.4 | 2.8 | 2.4 | 237.3 | 242.4 | 237.3 |
| binary (OpenBinaryAsync) | 2 | 586 | 39.9 | 2.8 | 2.4 | 237.3 | 244.8 | 237.3 |
| binary (OpenBinaryAsync) | 3 | 564 | 39.9 | 2.8 | 2.4 | 237.3 | 237.6 | 237.3 |

Peak working set: the child process's Process.PeakWorkingSet64 (its whole life, runtime start-up included). Allocated:
GC.GetTotalAllocatedBytes on .NET (n/a on .NET Framework). The free-space drop is the volume's, so other processes' writes count too.

