## Scenario: end-to-end

- Date: 2026-12-28 22:51 +01:00
- OS: Microsoft Windows 10.0.26300 (X64)
- Runtime: .NET 10.0.16, X64
- Logical processors: 24
- Data set: real day 2026-12-14: 3,349,272 active, 349,067 exempt, 1,510 masks, 5,000 rounds (https://wykazpodatnikowvat.mf.gov.pl/plikplaski/20261214.7z)
- Data folder: ~\AppData\Local\Temp\claude\s\654825417835\scratchpad\cache\real

### End to end: a kept file to a checked day file (each run in a fresh process)

| Source | Run | Wall ms | Peak working set MB | Managed heap peak MB | Allocated MB | Work folder peak MB | Free-space drop MB | Day file MB |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| .7z (OpenArchiveAsync, speed) | 1 | 13,218 | 118.0 | 76.7 | 76.5 | 487.5 | 496.1 | 237.7 |
| .7z (OpenArchiveAsync, speed) | 2 | 13,297 | 118.1 | 76.7 | 76.5 | 487.5 | 497.3 | 237.7 |
| .7z (OpenArchiveAsync, speed) | 3 | 13,232 | 118.2 | 76.7 | 76.5 | 487.5 | 498.1 | 237.7 |
| .7z (OpenArchiveAsync, speed) | 4 | 13,409 | 118.0 | 76.8 | 76.5 | 487.5 | 487.8 | 237.7 |
| .7z (OpenArchiveAsync, speed) | 5 | 13,279 | 118.0 | 76.7 | 76.5 | 487.5 | 498.1 | 237.7 |
| binary (OpenBinaryAsync, speed) | 1 | 480 | 39.7 | 4.2 | 3.8 | 237.7 | 249.8 | 237.7 |
| binary (OpenBinaryAsync, speed) | 2 | 507 | 39.9 | 4.2 | 3.8 | 237.7 | 241.3 | 237.7 |
| binary (OpenBinaryAsync, speed) | 3 | 536 | 40.1 | 4.2 | 3.8 | 237.7 | 238.0 | 237.7 |
| binary (OpenBinaryAsync, speed) | 4 | 495 | 39.9 | 4.2 | 3.8 | 237.7 | 238.9 | 237.7 |
| binary (OpenBinaryAsync, speed) | 5 | 522 | 40.1 | 4.2 | 3.8 | 237.7 | 238.8 | 237.7 |

Peak working set: the child process's Process.PeakWorkingSet64 (its whole life, runtime start-up included). Allocated:
GC.GetTotalAllocatedBytes on .NET (n/a on .NET Framework). The free-space drop is the volume's, so other processes' writes count too.

