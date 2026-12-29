## Scenario: end-to-end

- Date: 2026-12-28 22:49 +01:00
- OS: Microsoft Windows 10.0.26300 (X64)
- Runtime: .NET 10.0.16, X64
- Logical processors: 24
- Data set: real day 2026-12-14: 3,349,272 active, 349,067 exempt, 1,510 masks, 5,000 rounds (https://wykazpodatnikowvat.mf.gov.pl/plikplaski/20261214.7z)
- Data folder: ~\AppData\Local\Temp\claude\s\654825417835\scratchpad\cache\real

### End to end: a kept file to a checked day file (each run in a fresh process)

| Source | Run | Wall ms | Peak working set MB | Managed heap peak MB | Allocated MB | Work folder peak MB | Free-space drop MB | Day file MB |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| .7z (OpenArchiveAsync) | 1 | 13,480 | 117.9 | 76.8 | 76.5 | 487.5 | 504.0 | 237.7 |
| .7z (OpenArchiveAsync) | 2 | 13,373 | 118.1 | 76.8 | 76.5 | 487.5 | 494.9 | 237.7 |
| .7z (OpenArchiveAsync) | 3 | 13,333 | 117.9 | 76.7 | 76.5 | 487.5 | 495.8 | 237.7 |
| .7z (OpenArchiveAsync) | 4 | 13,281 | 118.0 | 76.7 | 76.5 | 487.5 | 495.8 | 237.7 |
| .7z (OpenArchiveAsync) | 5 | 13,195 | 117.9 | 76.7 | 76.5 | 487.5 | 495.6 | 237.7 |
| binary (OpenBinaryAsync) | 1 | 549 | 40.7 | 4.2 | 3.8 | 237.7 | 239.6 | 237.7 |
| binary (OpenBinaryAsync) | 2 | 578 | 40.6 | 4.2 | 3.8 | 237.7 | 246.7 | 237.7 |
| binary (OpenBinaryAsync) | 3 | 510 | 40.2 | 4.2 | 3.8 | 237.7 | 245.5 | 237.7 |
| binary (OpenBinaryAsync) | 4 | 495 | 40.0 | 4.2 | 3.8 | 237.7 | 250.6 | 237.7 |
| binary (OpenBinaryAsync) | 5 | 518 | 40.1 | 4.2 | 3.8 | 237.7 | 250.0 | 237.7 |

Peak working set: the child process's Process.PeakWorkingSet64 (its whole life, runtime start-up included). Allocated:
GC.GetTotalAllocatedBytes on .NET (n/a on .NET Framework). The free-space drop is the volume's, so other processes' writes count too.

