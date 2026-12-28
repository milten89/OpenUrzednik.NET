## Scenario: end-to-end

- Date: 2026-12-28 22:55 +01:00
- OS: Microsoft Windows 10.0.26300  (X64)
- Runtime: .NET Framework 4.8.10011.0, X64
- Logical processors: 24
- Data set: real day 2026-12-14: 3,349,272 active, 349,067 exempt, 1,510 masks, 5,000 rounds (https://wykazpodatnikowvat.mf.gov.pl/plikplaski/20261214.7z)
- Data folder: ~\AppData\Local\Temp\claude\s\654825417835\scratchpad\cache\real

### End to end: a kept file to a checked day file (each run in a fresh process)

| Source | Run | Wall ms | Peak working set MB | Managed heap peak MB | Allocated MB | Work folder peak MB | Free-space drop MB | Day file MB |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| .7z (OpenArchiveAsync, speed) | 1 | 20,302 | 110.3 | 55.7 | n/a | 487.5 | 500.1 | 237.7 |
| .7z (OpenArchiveAsync, speed) | 2 | 17,659 | 110.6 | 55.7 | n/a | 487.5 | 500.0 | 237.7 |
| .7z (OpenArchiveAsync, speed) | 3 | 17,846 | 110.1 | 55.8 | n/a | 487.5 | 500.1 | 237.7 |
| .7z (OpenArchiveAsync, speed) | 4 | 17,934 | 110.5 | 55.8 | n/a | 487.5 | 500.2 | 237.7 |
| .7z (OpenArchiveAsync, speed) | 5 | 17,866 | 110.2 | 55.8 | n/a | 487.5 | 500.0 | 237.7 |
| binary (OpenBinaryAsync, speed) | 1 | 587 | 36.5 | 4.9 | n/a | 237.7 | 247.1 | 237.7 |
| binary (OpenBinaryAsync, speed) | 2 | 516 | 36.5 | 4.9 | n/a | 237.7 | 247.1 | 237.7 |
| binary (OpenBinaryAsync, speed) | 3 | 505 | 36.5 | 5.7 | n/a | 237.7 | 247.1 | 237.7 |
| binary (OpenBinaryAsync, speed) | 4 | 524 | 36.7 | 5.7 | n/a | 237.7 | 247.1 | 237.7 |
| binary (OpenBinaryAsync, speed) | 5 | 500 | 38.1 | 4.9 | n/a | 237.7 | 247.1 | 237.7 |

Peak working set: the child process's Process.PeakWorkingSet64 (its whole life, runtime start-up included). Allocated:
GC.GetTotalAllocatedBytes on .NET (n/a on .NET Framework). The free-space drop is the volume's, so other processes' writes count too.

