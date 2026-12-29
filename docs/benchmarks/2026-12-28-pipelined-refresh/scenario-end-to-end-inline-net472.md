## Scenario: end-to-end

- Date: 2026-12-29 00:32 +01:00
- OS: Microsoft Windows 10.0.26300  (X64)
- Runtime: .NET Framework 4.8.10011.0, X64
- Logical processors: 24
- Data set: real day 2026-12-14: 3,349,272 active, 349,067 exempt, 1,510 masks, 5,000 rounds (https://wykazpodatnikowvat.mf.gov.pl/plikplaski/20261214.7z)
- Data folder: ~\AppData\Local\Temp\claude\s\654825417835\scratchpad\cache\real

### End to end: a kept file to a checked day file (each run in a fresh process)

| Source | Run | Wall ms | Peak working set MB | Managed heap peak MB | Allocated MB | Work folder peak MB | Free-space drop MB | Day file MB |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| .7z (OpenArchiveAsync, pipelined, SHA-512 inline) | 1 | 16,542 | 120.1 | 69.6 | n/a | 487.5 | 500.2 | 237.7 |
| .7z (OpenArchiveAsync, pipelined, SHA-512 inline) | 2 | 16,289 | 120.3 | 69.5 | n/a | 487.5 | 500.1 | 237.7 |
| .7z (OpenArchiveAsync, pipelined, SHA-512 inline) | 3 | 16,190 | 120.0 | 69.6 | n/a | 487.5 | 500.1 | 237.7 |
| .7z (OpenArchiveAsync, pipelined, SHA-512 inline) | 4 | 16,123 | 119.9 | 69.4 | n/a | 487.5 | 500.1 | 237.7 |
| .7z (OpenArchiveAsync, pipelined, SHA-512 inline) | 5 | 16,285 | 120.0 | 69.5 | n/a | 487.5 | 500.1 | 237.7 |

Peak working set: the child process's Process.PeakWorkingSet64 (its whole life, runtime start-up included). Allocated:
GC.GetTotalAllocatedBytes on .NET (n/a on .NET Framework). The free-space drop is the volume's, so other processes' writes count too.

