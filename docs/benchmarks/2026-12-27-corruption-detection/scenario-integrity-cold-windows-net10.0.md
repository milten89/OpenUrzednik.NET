## Scenario: integrity

- Date: 2026-12-27 06:50 +01:00
- OS: Microsoft Windows 10.0.26300 (X64)
- Runtime: .NET 10.0.16, X64
- Logical processors: 24
- Data set: real day 2026-12-14: 3,349,272 active, 349,067 exempt, 1,510 masks, 5,000 rounds (https://wykazpodatnikowvat.mf.gov.pl/plikplaski/20261214.7z)
- Data folder: ~\AppData\Local\OpenUrzednik\benchmarks\real

Cache: cold (a fresh uncached copy per child)

### Integrity: a day's first lookup in a fresh process, median of 3 runs

| Variant | First lookup ms | Min ms | Process ms | Then µs/lookup | Blocks checked | WS before MB | WS after 1st MB | WS after 1000 MB | Private MB | RssFile after 1st MB | RssFile after all MB | Outcome |
|---|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|--:|---|
| Library | 438.98 | 418.86 | 659 | 2.06 | -1 | 56.1 | 298.6 | 298.7 | 37.9 | n/a | n/a | right |
| FullXxh128 | 282.74 | 281.27 | 437 | 1.47 | 0 | 56.1 | 295.4 | 295.4 | 36.1 | n/a | n/a | right |
| Unchecked | 6.14 | 5.32 | 422 | 280.12 | 0 | 56.1 | 56.5 | 65.2 | 35.9 | n/a | n/a | right |
| InFile-4k-xxh3-Lazy | 13.70 | 12.65 | 422 | 271.47 | 2425 | 56.2 | 57.5 | 69.5 | 37.1 | n/a | n/a | right |
| InFile-16k-xxh3-Lazy | 12.28 | 11.76 | 480 | 318.37 | 1585 | 56.2 | 57.0 | 84.1 | 36.1 | n/a | n/a | right |
| InFile-64k-xxh3-Lazy | 11.62 | 10.39 | 474 | 325.56 | 1164 | 56.3 | 57.1 | 134.4 | 36.2 | n/a | n/a | right |
| TwoLevel-4k-xxh3-Lazy | 11.54 | 11.02 | 420 | 275.73 | 2425 | 56.2 | 56.9 | 69.4 | 37.1 | n/a | n/a | right |
| Sidecar-4k-xxh3-Lazy | 12.54 | 12.07 | 432 | 289.01 | 2425 | 56.2 | 57.3 | 69.3 | 37.0 | n/a | n/a | right |
| Sidecar-16k-xxh3-Lazy | 10.71 | 10.30 | 437 | 281.69 | 1585 | 56.3 | 57.1 | 84.2 | 36.2 | n/a | n/a | right |
| Sidecar-64k-xxh3-Lazy | 11.88 | 10.76 | 476 | 323.87 | 1164 | 56.2 | 57.0 | 134.3 | 36.1 | n/a | n/a | right |
| InFile-64k-xxh3-FullBlocks | 248.69 | 248.54 | 407 | 1.45 | 3621 | 56.3 | 294.5 | 294.5 | 35.3 | n/a | n/a | right |

First lookup: the opening (mapping, header, the variant's check) and one active hit, timed in the child; Process: the
child's start to its exit, timed by the parent (the runtime's start, loading the 65,536 known answers, the JIT included).
WS: the working set (mapped pages count while resident); RssFile: Linux's file-backed resident pages (n/a elsewhere).

### Integrity: one damaged byte (XOR 0x10) in a copy, one lookup of an active hit

| Variant | bucket: outcome | ms | slot: outcome | ms | untouched: outcome | ms |
|---|---|--:|---|--:|---|--:|
| Library | detected-lookup | 469.26 | detected-lookup | 491.01 | detected-lookup | 442.70 |
| FullXxh128 | detected-open | 307.70 | detected-open | 309.35 | detected-open | 301.22 |
| Unchecked | WRONG | 6.48 | right | 5.56 | right | 6.58 |
| InFile-4k-xxh3-Lazy | detected-lookup | 18.99 | detected-lookup | 15.19 | right | 13.96 |
| InFile-16k-xxh3-Lazy | detected-lookup | 11.32 | detected-lookup | 12.71 | right | 12.04 |
| InFile-64k-xxh3-Lazy | detected-lookup | 12.28 | detected-lookup | 12.14 | right | 14.42 |
| TwoLevel-4k-xxh3-Lazy | detected-lookup | 13.06 | detected-lookup | 13.64 | right | 24.02 |
| Sidecar-4k-xxh3-Lazy | detected-lookup | 27.91 | detected-lookup | 14.88 | right | 24.06 |
| Sidecar-16k-xxh3-Lazy | detected-lookup | 17.31 | detected-lookup | 10.22 | right | 11.12 |
| Sidecar-64k-xxh3-Lazy | detected-lookup | 19.66 | detected-lookup | 22.48 | right | 21.95 |
| InFile-64k-xxh3-FullBlocks | detected-open | 727.81 | detected-open | 1,016.57 | detected-open | 431.11 |

bucket: a byte of the hash the lookup looks for; slot: a byte of the lookup's index slot; untouched: a byte of the
active list in a block no lookup of the run touches. right: the right answer (the damage wasn't read, or not detected);
WRONG: a wrong answer, silently; detected-open / detected-lookup: refused at the opening or by the lookup. ms: the child's
opening and lookup until that outcome.
