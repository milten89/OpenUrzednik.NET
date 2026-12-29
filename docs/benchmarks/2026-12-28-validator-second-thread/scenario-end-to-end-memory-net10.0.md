## Scenario: end-to-end

- Date: 2026-12-28 22:48 +01:00
- OS: Microsoft Windows 10.0.26300 (X64)
- Runtime: .NET 10.0.16, X64
- Logical processors: 24
- Data set: real day 2026-12-14: 3,349,272 active, 349,067 exempt, 1,510 masks, 5,000 rounds (https://wykazpodatnikowvat.mf.gov.pl/plikplaski/20261214.7z)
- Data folder: ~\AppData\Local\Temp\claude\s\654825417835\scratchpad\cache\real

### End to end: a kept file to a checked day file (each run in a fresh process)

| Source | Run | Wall ms | Peak working set MB | Managed heap peak MB | Allocated MB | Work folder peak MB | Free-space drop MB | Day file MB |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| .7z (OpenArchiveAsync, memory) | 1 | 15,350 | 117.4 | 76.4 | 76.2 | 487.5 | 494.9 | 237.7 |
| .7z (OpenArchiveAsync, memory) | 2 | 13,522 | 117.6 | 76.4 | 76.1 | 487.5 | 503.1 | 237.7 |
| .7z (OpenArchiveAsync, memory) | 3 | 13,243 | 117.8 | 76.3 | 76.1 | 487.5 | 494.9 | 237.7 |
| .7z (OpenArchiveAsync, memory) | 4 | 13,233 | 117.5 | 76.4 | 76.1 | 487.5 | 498.1 | 237.7 |
| .7z (OpenArchiveAsync, memory) | 5 | 13,218 | 117.8 | 76.3 | 76.1 | 487.5 | 495.1 | 237.7 |
| binary (OpenBinaryAsync, memory) | 1 | 531 | 39.8 | 3.8 | 3.4 | 237.7 | 245.5 | 237.7 |
| binary (OpenBinaryAsync, memory) | 2 | 523 | 39.9 | 3.8 | 3.4 | 237.7 | 241.3 | 237.7 |
| binary (OpenBinaryAsync, memory) | 3 | 541 | 39.6 | 3.8 | 3.4 | 237.7 | 246.8 | 237.7 |
| binary (OpenBinaryAsync, memory) | 4 | 515 | 39.2 | 3.8 | 3.4 | 237.7 | 238.9 | 237.7 |
| binary (OpenBinaryAsync, memory) | 5 | 519 | 39.6 | 3.8 | 3.4 | 237.7 | 240.4 | 237.7 |

Peak working set: the child process's Process.PeakWorkingSet64 (its whole life, runtime start-up included). Allocated:
GC.GetTotalAllocatedBytes on .NET (n/a on .NET Framework). The free-space drop is the volume's, so other processes' writes count too.

