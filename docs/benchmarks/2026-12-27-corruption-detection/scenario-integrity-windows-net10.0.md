## Scenario: integrity

- Date: 2026-12-27 06:49 +01:00
- OS: Microsoft Windows 10.0.26300 (X64)
- Runtime: .NET 10.0.16, X64
- Logical processors: 24
- Data set: real day 2026-12-14: 3,349,272 active, 349,067 exempt, 1,510 masks, 5,000 rounds (https://wykazpodatnikowvat.mf.gov.pl/plikplaski/20261214.7z)
- Data folder: ~\AppData\Local\OpenUrzednik\benchmarks\real

Cache: warm (every file read whole before each child)

### Integrity: a day's first lookup in a fresh process, median of 3 runs

| Variant | First lookup ms | Min ms | Process ms | Then µs/lookup | Blocks checked | WS before MB | WS after 1st MB | WS after 1000 MB | Private MB | RssFile after 1st MB | RssFile after all MB | Outcome |
|---|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|---|
| Library | 339.55 | 325.41 | 541 | 2.60 | -1 | 56.2 | 299.0 | 299.1 | 38.5 | n/a | n/a | right |
| FullXxh128 | 202.28 | 199.55 | 372 | 1.59 | 0 | 56.2 | 295.6 | 295.6 | 36.3 | n/a | n/a | right |
| Unchecked | 4.42 | 4.39 | 138 | 3.99 | 0 | 56.0 | 56.4 | 64.1 | 35.0 | n/a | n/a | right |
| InFile-4k-xxh3-Lazy | 8.93 | 8.93 | 155 | 12.11 | 2425 | 56.1 | 57.4 | 67.2 | 35.2 | n/a | n/a | right |
| InFile-16k-xxh3-Lazy | 8.51 | 8.46 | 171 | 29.81 | 1585 | 56.2 | 57.0 | 82.8 | 35.1 | n/a | n/a | right |
| InFile-64k-xxh3-Lazy | 8.58 | 8.46 | 224 | 76.16 | 1164 | 56.2 | 57.0 | 133.0 | 35.2 | n/a | n/a | right |
| TwoLevel-4k-xxh3-Lazy | 8.48 | 8.32 | 156 | 12.34 | 2425 | 56.3 | 57.0 | 67.2 | 35.2 | n/a | n/a | right |
| Sidecar-4k-xxh3-Lazy | 9.09 | 9.02 | 153 | 12.07 | 2425 | 56.2 | 57.3 | 67.1 | 35.1 | n/a | n/a | right |
| Sidecar-16k-xxh3-Lazy | 8.77 | 8.49 | 170 | 29.23 | 1585 | 56.2 | 57.1 | 82.9 | 35.2 | n/a | n/a | right |
| Sidecar-64k-xxh3-Lazy | 10.13 | 8.95 | 245 | 78.56 | 1164 | 56.1 | 57.0 | 133.0 | 35.2 | n/a | n/a | right |
| InFile-64k-xxh3-FullBlocks | 167.22 | 159.85 | 337 | 1.49 | 3621 | 56.3 | 294.5 | 294.5 | 35.4 | n/a | n/a | right |

First lookup: the opening (mapping, header, the variant's check) and one active hit, timed in the child; Process: the
child's start to its exit, timed by the parent (the runtime's start, loading the 65,536 known answers, the JIT included).
WS: the working set (mapped pages count while resident); RssFile: Linux's file-backed resident pages (n/a elsewhere).

### Integrity: one damaged byte (XOR 0x10) in a copy, one lookup of an active hit

| Variant | bucket: outcome | ms | slot: outcome | ms | untouched: outcome | ms |
|---|---|--:|---|--:|---|--:|
| Library | detected-lookup | 291.34 | detected-lookup | 286.32 | detected-lookup | 356.79 |
| FullXxh128 | detected-open | 219.28 | detected-open | 213.56 | detected-open | 214.44 |
| Unchecked | WRONG | 4.73 | right | 4.35 | right | 4.41 |
| InFile-4k-xxh3-Lazy | detected-lookup | 9.10 | detected-lookup | 9.79 | right | 9.03 |
| InFile-16k-xxh3-Lazy | detected-lookup | 14.19 | detected-lookup | 9.61 | right | 9.79 |
| InFile-64k-xxh3-Lazy | detected-lookup | 8.94 | detected-lookup | 8.65 | right | 8.59 |
| TwoLevel-4k-xxh3-Lazy | detected-lookup | 8.69 | detected-lookup | 8.73 | right | 8.63 |
| Sidecar-4k-xxh3-Lazy | detected-lookup | 9.22 | detected-lookup | 9.50 | right | 9.08 |
| Sidecar-16k-xxh3-Lazy | detected-lookup | 8.74 | detected-lookup | 9.16 | right | 8.79 |
| Sidecar-64k-xxh3-Lazy | detected-lookup | 9.00 | detected-lookup | 10.74 | right | 9.03 |
| InFile-64k-xxh3-FullBlocks | detected-open | 156.37 | detected-open | 191.85 | detected-open | 121.36 |

bucket: a byte of the hash the lookup looks for; slot: a byte of the lookup's index slot; untouched: a byte of the
active list in a block no lookup of the run touches. right: the right answer (the damage wasn't read, or not detected);
WRONG: a wrong answer, silently; detected-open / detected-lookup: refused at the opening or by the lookup. ms: the child's
opening and lookup until that outcome.
