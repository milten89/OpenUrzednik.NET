## Scenario: end-to-end

- Date: 2026-12-29 00:34 +01:00
- OS: Microsoft Windows 10.0.26300  (X64)
- Runtime: .NET Framework 4.8.10011.0, X64
- Logical processors: 24
- Data set: real day 2026-12-14: 3,349,272 active, 349,067 exempt, 1,510 masks, 5,000 rounds (https://wykazpodatnikowvat.mf.gov.pl/plikplaski/20261214.7z)
- Data folder: ~\AppData\Local\Temp\claude\s\654825417835\scratchpad\cache\real

### End to end: a kept file to a checked day file (each run in a fresh process)

| Source | Run | Wall ms | Peak working set MB | Managed heap peak MB | Allocated MB | Work folder peak MB | Free-space drop MB | Day file MB |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| .7z (OpenArchiveAsync, pipelined, SHA-512 thread) | 1 | 16,129 | 120.2 | 69.8 | n/a | 487.5 | 500.1 | 237.7 |
| .7z (OpenArchiveAsync, pipelined, SHA-512 thread) | 2 | 16,151 | 120.0 | 69.8 | n/a | 487.5 | 500.1 | 237.7 |
| .7z (OpenArchiveAsync, pipelined, SHA-512 thread) | 3 | 16,011 | 120.1 | 69.8 | n/a | 487.5 | 500.1 | 237.7 |
| .7z (OpenArchiveAsync, pipelined, SHA-512 thread) | 4 | 16,306 | 120.0 | 70.0 | n/a | 487.5 | 500.0 | 237.7 |
| .7z (OpenArchiveAsync, pipelined, SHA-512 thread) | 5 | 16,322 | 120.1 | 69.9 | n/a | 487.5 | 500.1 | 237.7 |

Peak working set: the child process's Process.PeakWorkingSet64 (its whole life, runtime start-up included). Allocated:
GC.GetTotalAllocatedBytes on .NET (n/a on .NET Framework). The free-space drop is the volume's, so other processes' writes count too.

