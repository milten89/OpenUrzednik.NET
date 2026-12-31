- **night-1-all**: volume: C:\ NTFS, 136.2 GB free of 498.8 GB; disk: CT500P3PSSD8, NVMe, 500.1 GB; defender: real-time protection on; folder excluded: unknown (Windows shows Defender's exclusions to administrators only)
- **night-2-excluded**: volume: C:\ NTFS, 136.2 GB free of 498.8 GB; disk: CT500P3PSSD8, NVMe, 500.1 GB; defender: real-time protection on; folder excluded: unknown (Windows shows Defender's exclusions to administrators only)
- **night-3-again**: volume: C:\ NTFS, 136.3 GB free of 498.8 GB; disk: CT500P3PSSD8, NVMe, 500.1 GB; defender: real-time protection on; folder excluded: unknown (Windows shows Defender's exclusions to administrators only)

| Case | Iterations | Stalls | Typical (ms) | Median (ms) | Worst (ms) | Time in stalls |
|---|---:|---:|---:|---:|---:|---:|
| night-1-all / BinaryRestore-Cooldown30s-net10 | 82 | 0 | 284 | 293 | 474 | 0 % |
| night-1-all / BinaryRestore-Cooldown5s-net10 | 82 | 4 | 288 | 298 | 4,325 | 21 % |
| night-1-all / BinaryRestore-KeepFiles-net10 | 82 | 36 | 295 | 357 | 6,517 | 81 % |
| night-1-all / BinaryRestore-LazyWrite-net10 | 82 | 4 | 171 | 251 | 506 | 8 % |
| night-1-all / BinaryRestore-NoDiskFlush-net10 | 82 | 4 | 155 | 161 | 1,214 | 14 % |
| night-1-all / BinaryRestore-Package-net10 | 82 | 26 | 304 | 356 | 5,359 | 62 % |
| night-1-all / BinaryRestore-WriteThrough-net10 | 82 | 0 | 268 | 279 | 459 | 0 % |
| night-1-all / JsonDecode-Cooldown30s-net10 | 82 | 5 | 326 | 332 | 5,713 | 38 % |
| night-1-all / JsonDecode-Cooldown5s-net10 | 82 | 16 | 336 | 368 | 5,174 | 58 % |
| night-1-all / JsonDecode-KeepFiles-net10 | 82 | 32 | 337 | 375 | 7,277 | 82 % |
| night-1-all / JsonDecode-Package-net10 | 82 | 25 | 357 | 687 | 5,457 | 47 % |
| night-2-excluded / BinaryRestore-Cooldown5s-StallDir-net10 | 82 | 16 | 291 | 310 | 5,432 | 65 % |
| night-2-excluded / BinaryRestore-KeepFiles-StallDir-net10 | 82 | 2 | 623 | 667 | 4,511 | 15 % |
| night-2-excluded / BinaryRestore-Package-StallDir-net10 | 82 | 23 | 359 | 666 | 4,303 | 45 % |
| night-2-excluded / JsonDecode-Cooldown5s-StallDir-net10 | 82 | 5 | 328 | 335 | 2,560 | 17 % |
| night-2-excluded / JsonDecode-KeepFiles-StallDir-net10 | 82 | 21 | 333 | 349 | 4,073 | 50 % |
| night-2-excluded / JsonDecode-Package-StallDir-net10 | 82 | 0 | 329 | 337 | 441 | 0 % |
| night-3-again / BinaryRestore-Cooldown5s-net10 | 82 | 6 | 290 | 300 | 5,484 | 33 % |
| night-3-again / BinaryRestore-KeepFiles-net10 | 82 | 30 | 296 | 344 | 6,081 | 82 % |
| night-3-again / BinaryRestore-Package-net10 | 82 | 45 | 303 | 650 | 7,880 | 87 % |
| night-3-again / JsonDecode-Cooldown5s-net10 | 82 | 11 | 332 | 338 | 2,875 | 33 % |
| night-3-again / JsonDecode-KeepFiles-net10 | 82 | 46 | 335 | 681 | 6,090 | 85 % |
| night-3-again / JsonDecode-Package-net10 | 82 | 36 | 328 | 375 | 6,491 | 77 % |

### night-1-all / BinaryRestore-Cooldown30s-net10

Medians over 82 normal and 0 stalled iterations.

| Column | Normal | Stalled |
|---|---:|---:|
| total (ms) | 293 | - |
| writes (ms) | 119 | - |
| flush to disk (ms) | 126 | - |
| check before close (ms) | 45.77 | - |
| close (ms) | 0.15 | - |
| after close (ms) | 0.01 | - |
| delete, untimed (ms) | 16.37 | - |
| free space (GB) | 136 | - |
| disk writes (MB) | 237 | - |
| disk write latency (ms) | 0.24 | - |
| disk queue | 0.40 | - |
| dirty cache at start (MB) | 0.14 | - |
| dirty cache at end (MB) | 0.23 | - |
| Defender CPU (s) | 0.00 | - |
| Defender CPU before (s) | 3.14 | - |
| disk writes before (MB) | 3.74 | - |
| CPU busy (%) | 4.60 | - |
| CPU clock (% of nominal) | 219 | - |

### night-1-all / BinaryRestore-Cooldown5s-net10

Medians over 78 normal and 4 stalled iterations.

| Column | Normal | Stalled |
|---|---:|---:|
| total (ms) | 297 | 690 |
| writes (ms) | 117 | 176 |
| flush to disk (ms) | 131 | 453 |
| check before close (ms) | 45.56 | 73.23 |
| close (ms) | 0.15 | 0.14 |
| after close (ms) | 0.01 | 0.02 |
| delete, untimed (ms) | 16.26 | 17.40 |
| free space (GB) | 136 | 136 |
| disk writes (MB) | 236 | 237 |
| disk write latency (ms) | 0.25 | 2.07 |
| disk queue | 0.41 | 1.19 |
| dirty cache at start (MB) | 0.27 | 0.16 |
| dirty cache at end (MB) | 0.32 | 0.24 |
| Defender CPU (s) | 0.00 | 0.08 |
| Defender CPU before (s) | 0.59 | 0.66 |
| disk writes before (MB) | 0.54 | 0.63 |
| CPU busy (%) | 2.19 | 1.34 |
| CPU clock (% of nominal) | 219 | 172 |

### night-1-all / BinaryRestore-KeepFiles-net10

Medians over 46 normal and 36 stalled iterations.

| Column | Normal | Stalled |
|---|---:|---:|
| total (ms) | 296 | 693 |
| writes (ms) | 117 | 116 |
| flush to disk (ms) | 129 | 522 |
| check before close (ms) | 46.66 | 47.41 |
| close (ms) | 0.15 | 0.15 |
| after close (ms) | 0.03 | 0.03 |
| delete, untimed (ms) | 0.00 | 0.00 |
| free space (GB) | 133 | 129 |
| disk writes (MB) | 238 | 238 |
| disk write latency (ms) | 0.25 | 1.33 |
| disk queue | 0.42 | 1.03 |
| dirty cache at start (MB) | 1.11 | 1.75 |
| dirty cache at end (MB) | 1.17 | 1.74 |
| Defender CPU (s) | 0.00 | 0.05 |
| Defender CPU before (s) | 0.00 | 0.00 |
| disk writes before (MB) | 0.00 | 0.00 |
| CPU busy (%) | 11.40 | 6.01 |
| CPU clock (% of nominal) | 219 | 173 |

### night-1-all / BinaryRestore-LazyWrite-net10

Medians over 78 normal and 4 stalled iterations.

| Column | Normal | Stalled |
|---|---:|---:|
| total (ms) | 249 | 398 |
| writes (ms) | 171 | 185 |
| flush to disk (ms) | 0.34 | 0.41 |
| check before close (ms) | 69.91 | 188 |
| close (ms) | 0.18 | 0.23 |
| after close (ms) | 0.04 | 0.06 |
| delete, untimed (ms) | 0.00 | 0.00 |
| free space (GB) | 131 | 136 |
| disk writes (MB) | 237 | 78.19 |
| disk write latency (ms) | 0.31 | 0.31 |
| disk queue | 0.60 | 0.15 |
| dirty cache at start (MB) | 1,650 | 691 |
| dirty cache at end (MB) | 1,665 | 814 |
| Defender CPU (s) | 0.00 | 0.00 |
| Defender CPU before (s) | 0.00 | 0.00 |
| disk writes before (MB) | 0.00 | 0.00 |
| CPU busy (%) | 14.87 | 15.49 |
| CPU clock (% of nominal) | 223 | 238 |

### night-1-all / BinaryRestore-NoDiskFlush-net10

Medians over 78 normal and 4 stalled iterations.

| Column | Normal | Stalled |
|---|---:|---:|
| total (ms) | 160 | 348 |
| writes (ms) | 116 | 153 |
| flush to disk (ms) | 0.23 | 0.28 |
| check before close (ms) | 41.68 | 203 |
| close (ms) | 0.14 | 0.14 |
| after close (ms) | 0.03 | 0.04 |
| delete, untimed (ms) | 14.42 | 16.42 |
| free space (GB) | 136 | 136 |
| disk writes (MB) | 0.00 | 0.02 |
| disk write latency (ms) | 0.05 | 0.03 |
| disk queue | 0.00 | 0.00 |
| dirty cache at start (MB) | 1,705 | 322 |
| dirty cache at end (MB) | 1,705 | 560 |
| Defender CPU (s) | 0.00 | 0.12 |
| Defender CPU before (s) | 0.00 | 0.01 |
| disk writes before (MB) | 0.00 | 0.00 |
| CPU busy (%) | 12.03 | 15.98 |
| CPU clock (% of nominal) | 229 | 202 |

### night-1-all / BinaryRestore-Package-net10

Medians over 56 normal and 26 stalled iterations.

| Column | Normal | Stalled |
|---|---:|---:|
| total (ms) | 318 | 691 |
| writes (ms) | 121 | 115 |
| flush to disk (ms) | 132 | 519 |
| check before close (ms) | 52.81 | 51.24 |
| close (ms) | 0.14 | 0.15 |
| after close (ms) | 0.03 | 0.03 |
| delete, untimed (ms) | 16.55 | 16.61 |
| free space (GB) | 136 | 136 |
| disk writes (MB) | 238 | 238 |
| disk write latency (ms) | 0.25 | 1.35 |
| disk queue | 0.41 | 1.00 |
| dirty cache at start (MB) | 1.28 | 1.46 |
| dirty cache at end (MB) | 1.31 | 1.44 |
| Defender CPU (s) | 0.01 | 0.04 |
| Defender CPU before (s) | 0.00 | 0.00 |
| disk writes before (MB) | 0.00 | 0.00 |
| CPU busy (%) | 8.44 | 5.68 |
| CPU clock (% of nominal) | 214 | 176 |

### night-1-all / BinaryRestore-WriteThrough-net10

Medians over 82 normal and 0 stalled iterations.

| Column | Normal | Stalled |
|---|---:|---:|
| total (ms) | 279 | - |
| writes (ms) | 224 | - |
| flush to disk (ms) | 2.85 | - |
| check before close (ms) | 46.88 | - |
| close (ms) | 0.76 | - |
| after close (ms) | 0.04 | - |
| delete, untimed (ms) | 16.54 | - |
| free space (GB) | 136 | - |
| disk writes (MB) | 239 | - |
| disk write latency (ms) | 0.12 | - |
| disk queue | 0.31 | - |
| dirty cache at start (MB) | 32.87 | - |
| dirty cache at end (MB) | 32.87 | - |
| Defender CPU (s) | 0.00 | - |
| Defender CPU before (s) | 0.00 | - |
| disk writes before (MB) | 0.00 | - |
| CPU busy (%) | 7.99 | - |
| CPU clock (% of nominal) | 220 | - |

### night-1-all / JsonDecode-Cooldown30s-net10

Medians over 77 normal and 5 stalled iterations.

| Column | Normal | Stalled |
|---|---:|---:|
| total (ms) | 332 | 2,326 |
| writes (ms) | 203 | 202 |
| flush to disk (ms) | 126 | 2,118 |
| check before close (ms) | 0.00 | 0.00 |
| close (ms) | 0.17 | 0.31 |
| after close (ms) | 0.02 | 0.03 |
| delete, untimed (ms) | 16.78 | 16.93 |
| free space (GB) | 136 | 136 |
| disk writes (MB) | 236 | 238 |
| disk write latency (ms) | 0.24 | 7.35 |
| disk queue | 0.36 | 1.52 |
| dirty cache at start (MB) | 0.17 | 0.20 |
| dirty cache at end (MB) | 0.26 | 0.27 |
| Defender CPU (s) | 0.01 | 0.31 |
| Defender CPU before (s) | 3.19 | 3.02 |
| disk writes before (MB) | 4.86 | 5.04 |
| CPU busy (%) | 0.00 | 2.71 |
| CPU clock (% of nominal) | 220 | 156 |

### night-1-all / JsonDecode-Cooldown5s-net10

Medians over 66 normal and 16 stalled iterations.

| Column | Normal | Stalled |
|---|---:|---:|
| total (ms) | 351 | 775 |
| writes (ms) | 219 | 255 |
| flush to disk (ms) | 132 | 500 |
| check before close (ms) | 0.00 | 0.00 |
| close (ms) | 0.18 | 0.19 |
| after close (ms) | 0.02 | 0.02 |
| delete, untimed (ms) | 17.00 | 20.64 |
| free space (GB) | 136 | 136 |
| disk writes (MB) | 238 | 245 |
| disk write latency (ms) | 0.25 | 1.36 |
| disk queue | 0.35 | 1.03 |
| dirty cache at start (MB) | 0.47 | 61.26 |
| dirty cache at end (MB) | 0.54 | 23.46 |
| Defender CPU (s) | 0.02 | 0.43 |
| Defender CPU before (s) | 0.80 | 1.33 |
| disk writes before (MB) | 1.37 | 39.36 |
| CPU busy (%) | 9.12 | 10.25 |
| CPU clock (% of nominal) | 217 | 195 |

### night-1-all / JsonDecode-KeepFiles-net10

Medians over 50 normal and 32 stalled iterations.

| Column | Normal | Stalled |
|---|---:|---:|
| total (ms) | 341 | 1,106 |
| writes (ms) | 204 | 205 |
| flush to disk (ms) | 130 | 896 |
| check before close (ms) | 0.00 | 0.00 |
| close (ms) | 0.19 | 0.32 |
| after close (ms) | 0.04 | 0.06 |
| delete, untimed (ms) | 0.00 | 0.00 |
| free space (GB) | 132 | 131 |
| disk writes (MB) | 238 | 239 |
| disk write latency (ms) | 0.26 | 2.81 |
| disk queue | 0.39 | 1.24 |
| dirty cache at start (MB) | 1.31 | 1.12 |
| dirty cache at end (MB) | 1.38 | 1.09 |
| Defender CPU (s) | 0.01 | 0.25 |
| Defender CPU before (s) | 0.00 | 0.00 |
| disk writes before (MB) | 0.00 | 0.00 |
| CPU busy (%) | 6.83 | 5.25 |
| CPU clock (% of nominal) | 218 | 175 |

### night-1-all / JsonDecode-Package-net10

Medians over 57 normal and 25 stalled iterations.

| Column | Normal | Stalled |
|---|---:|---:|
| total (ms) | 375 | 734 |
| writes (ms) | 211 | 206 |
| flush to disk (ms) | 148 | 525 |
| check before close (ms) | 0.00 | 0.00 |
| close (ms) | 0.19 | 0.23 |
| after close (ms) | 0.04 | 0.05 |
| delete, untimed (ms) | 17.18 | 17.09 |
| free space (GB) | 136 | 136 |
| disk writes (MB) | 238 | 238 |
| disk write latency (ms) | 0.30 | 1.34 |
| disk queue | 0.47 | 0.94 |
| dirty cache at start (MB) | 1.29 | 1.36 |
| dirty cache at end (MB) | 1.29 | 1.36 |
| Defender CPU (s) | 0.02 | 0.02 |
| Defender CPU before (s) | 0.00 | 0.00 |
| disk writes before (MB) | 0.00 | 0.00 |
| CPU busy (%) | 5.91 | 4.03 |
| CPU clock (% of nominal) | 199 | 178 |

### night-2-excluded / BinaryRestore-Cooldown5s-StallDir-net10

Medians over 66 normal and 16 stalled iterations.

| Column | Normal | Stalled |
|---|---:|---:|
| total (ms) | 305 | 1,701 |
| writes (ms) | 119 | 121 |
| flush to disk (ms) | 131 | 1,526 |
| check before close (ms) | 48.02 | 48.66 |
| close (ms) | 0.14 | 0.14 |
| after close (ms) | 0.01 | 0.01 |
| delete, untimed (ms) | 16.47 | 16.53 |
| free space (GB) | 136 | 136 |
| disk writes (MB) | 236 | 238 |
| disk write latency (ms) | 0.25 | 4.61 |
| disk queue | 0.41 | 1.19 |
| dirty cache at start (MB) | 0.33 | 0.24 |
| dirty cache at end (MB) | 0.36 | 0.34 |
| Defender CPU (s) | 0.00 | 0.16 |
| Defender CPU before (s) | 0.58 | 0.66 |
| disk writes before (MB) | 0.62 | 0.52 |
| CPU busy (%) | 4.40 | 3.26 |
| CPU clock (% of nominal) | 215 | 175 |

### night-2-excluded / BinaryRestore-KeepFiles-StallDir-net10

Medians over 80 normal and 2 stalled iterations.

| Column | Normal | Stalled |
|---|---:|---:|
| total (ms) | 665 | 4,330 |
| writes (ms) | 119 | 117 |
| flush to disk (ms) | 490 | 4,166 |
| check before close (ms) | 48.04 | 46.90 |
| close (ms) | 0.15 | 0.18 |
| after close (ms) | 0.03 | 0.04 |
| delete, untimed (ms) | 0.00 | 0.01 |
| free space (GB) | 131 | 134 |
| disk writes (MB) | 238 | 239 |
| disk write latency (ms) | 1.22 | 12.13 |
| disk queue | 0.96 | 1.58 |
| dirty cache at start (MB) | 1.39 | 0.72 |
| dirty cache at end (MB) | 1.44 | 0.57 |
| Defender CPU (s) | 0.02 | 0.56 |
| Defender CPU before (s) | 0.00 | 0.00 |
| disk writes before (MB) | 0.00 | 0.00 |
| CPU busy (%) | 7.59 | 3.76 |
| CPU clock (% of nominal) | 181 | 156 |

### night-2-excluded / BinaryRestore-Package-StallDir-net10

Medians over 59 normal and 23 stalled iterations.

| Column | Normal | Stalled |
|---|---:|---:|
| total (ms) | 639 | 895 |
| writes (ms) | 118 | 120 |
| flush to disk (ms) | 469 | 708 |
| check before close (ms) | 47.93 | 53.55 |
| close (ms) | 0.14 | 0.14 |
| after close (ms) | 0.03 | 0.03 |
| delete, untimed (ms) | 16.79 | 16.70 |
| free space (GB) | 136 | 136 |
| disk writes (MB) | 238 | 238 |
| disk write latency (ms) | 1.19 | 2.47 |
| disk queue | 0.91 | 1.33 |
| dirty cache at start (MB) | 1.28 | 1.05 |
| dirty cache at end (MB) | 1.27 | 1.06 |
| Defender CPU (s) | 0.02 | 0.06 |
| Defender CPU before (s) | 0.00 | 0.00 |
| disk writes before (MB) | 0.00 | 0.00 |
| CPU busy (%) | 6.08 | 4.84 |
| CPU clock (% of nominal) | 188 | 172 |

### night-2-excluded / JsonDecode-Cooldown5s-StallDir-net10

Medians over 77 normal and 5 stalled iterations.

| Column | Normal | Stalled |
|---|---:|---:|
| total (ms) | 333 | 715 |
| writes (ms) | 203 | 201 |
| flush to disk (ms) | 131 | 511 |
| check before close (ms) | 0.00 | 0.00 |
| close (ms) | 0.16 | 0.21 |
| after close (ms) | 0.02 | 0.02 |
| delete, untimed (ms) | 16.65 | 16.65 |
| free space (GB) | 136 | 136 |
| disk writes (MB) | 236 | 237 |
| disk write latency (ms) | 0.25 | 1.27 |
| disk queue | 0.36 | 0.88 |
| dirty cache at start (MB) | 0.34 | 0.23 |
| dirty cache at end (MB) | 0.35 | 0.31 |
| Defender CPU (s) | 0.00 | 0.00 |
| Defender CPU before (s) | 0.59 | 0.69 |
| disk writes before (MB) | 0.55 | 0.77 |
| CPU busy (%) | 0.00 | 3.85 |
| CPU clock (% of nominal) | 221 | 180 |

### night-2-excluded / JsonDecode-KeepFiles-StallDir-net10

Medians over 61 normal and 21 stalled iterations.

| Column | Normal | Stalled |
|---|---:|---:|
| total (ms) | 341 | 711 |
| writes (ms) | 207 | 205 |
| flush to disk (ms) | 131 | 499 |
| check before close (ms) | 0.00 | 0.00 |
| close (ms) | 0.18 | 0.22 |
| after close (ms) | 0.04 | 0.05 |
| delete, untimed (ms) | 0.00 | 0.00 |
| free space (GB) | 132 | 129 |
| disk writes (MB) | 238 | 239 |
| disk write latency (ms) | 0.26 | 1.27 |
| disk queue | 0.38 | 0.95 |
| dirty cache at start (MB) | 1.86 | 2.09 |
| dirty cache at end (MB) | 1.88 | 2.08 |
| Defender CPU (s) | 0.00 | 0.02 |
| Defender CPU before (s) | 0.00 | 0.00 |
| disk writes before (MB) | 0.00 | 0.00 |
| CPU busy (%) | 6.35 | 4.94 |
| CPU clock (% of nominal) | 220 | 176 |

### night-2-excluded / JsonDecode-Package-StallDir-net10

Medians over 82 normal and 0 stalled iterations.

| Column | Normal | Stalled |
|---|---:|---:|
| total (ms) | 337 | - |
| writes (ms) | 204 | - |
| flush to disk (ms) | 132 | - |
| check before close (ms) | 0.00 | - |
| close (ms) | 0.17 | - |
| after close (ms) | 0.04 | - |
| delete, untimed (ms) | 16.70 | - |
| free space (GB) | 136 | - |
| disk writes (MB) | 238 | - |
| disk write latency (ms) | 0.26 | - |
| disk queue | 0.39 | - |
| dirty cache at start (MB) | 1.75 | - |
| dirty cache at end (MB) | 1.78 | - |
| Defender CPU (s) | 0.00 | - |
| Defender CPU before (s) | 0.00 | - |
| disk writes before (MB) | 0.00 | - |
| CPU busy (%) | 4.56 | - |
| CPU clock (% of nominal) | 220 | - |

### night-3-again / BinaryRestore-Cooldown5s-net10

Medians over 76 normal and 6 stalled iterations.

| Column | Normal | Stalled |
|---|---:|---:|
| total (ms) | 297 | 699 |
| writes (ms) | 117 | 115 |
| flush to disk (ms) | 130 | 504 |
| check before close (ms) | 45.61 | 55.93 |
| close (ms) | 0.14 | 0.15 |
| after close (ms) | 0.01 | 0.01 |
| delete, untimed (ms) | 16.74 | 16.96 |
| free space (GB) | 136 | 136 |
| disk writes (MB) | 237 | 238 |
| disk write latency (ms) | 0.25 | 2.20 |
| disk queue | 0.41 | 1.38 |
| dirty cache at start (MB) | 0.26 | 0.30 |
| dirty cache at end (MB) | 0.30 | 0.32 |
| Defender CPU (s) | 0.01 | 0.23 |
| Defender CPU before (s) | 0.61 | 0.44 |
| disk writes before (MB) | 0.61 | 0.79 |
| CPU busy (%) | 5.99 | 3.14 |
| CPU clock (% of nominal) | 218 | 176 |

### night-3-again / BinaryRestore-KeepFiles-net10

Medians over 52 normal and 30 stalled iterations.

| Column | Normal | Stalled |
|---|---:|---:|
| total (ms) | 298 | 1,677 |
| writes (ms) | 118 | 120 |
| flush to disk (ms) | 130 | 1,514 |
| check before close (ms) | 46.30 | 48.16 |
| close (ms) | 0.15 | 0.16 |
| after close (ms) | 0.03 | 0.03 |
| delete, untimed (ms) | 0.00 | 0.00 |
| free space (GB) | 132 | 131 |
| disk writes (MB) | 238 | 238 |
| disk write latency (ms) | 0.26 | 5.56 |
| disk queue | 0.44 | 1.53 |
| dirty cache at start (MB) | 1.08 | 1.44 |
| dirty cache at end (MB) | 1.14 | 1.13 |
| Defender CPU (s) | 0.01 | 0.15 |
| Defender CPU before (s) | 0.00 | 0.00 |
| disk writes before (MB) | 0.00 | 0.00 |
| CPU busy (%) | 9.76 | 5.69 |
| CPU clock (% of nominal) | 220 | 171 |

### night-3-again / BinaryRestore-Package-net10

Medians over 37 normal and 45 stalled iterations.

| Column | Normal | Stalled |
|---|---:|---:|
| total (ms) | 300 | 695 |
| writes (ms) | 117 | 122 |
| flush to disk (ms) | 129 | 514 |
| check before close (ms) | 48.50 | 48.52 |
| close (ms) | 0.15 | 0.14 |
| after close (ms) | 0.03 | 0.03 |
| delete, untimed (ms) | 16.83 | 16.87 |
| free space (GB) | 136 | 136 |
| disk writes (MB) | 237 | 238 |
| disk write latency (ms) | 0.25 | 1.33 |
| disk queue | 0.41 | 1.00 |
| dirty cache at start (MB) | 0.77 | 1.33 |
| dirty cache at end (MB) | 0.85 | 1.31 |
| Defender CPU (s) | 0.02 | 0.03 |
| Defender CPU before (s) | 0.00 | 0.00 |
| disk writes before (MB) | 0.00 | 0.00 |
| CPU busy (%) | 7.73 | 5.00 |
| CPU clock (% of nominal) | 219 | 175 |

### night-3-again / JsonDecode-Cooldown5s-net10

Medians over 71 normal and 11 stalled iterations.

| Column | Normal | Stalled |
|---|---:|---:|
| total (ms) | 336 | 924 |
| writes (ms) | 205 | 213 |
| flush to disk (ms) | 131 | 599 |
| check before close (ms) | 0.00 | 0.00 |
| close (ms) | 0.16 | 0.23 |
| after close (ms) | 0.02 | 0.02 |
| delete, untimed (ms) | 16.89 | 16.81 |
| free space (GB) | 136 | 136 |
| disk writes (MB) | 236 | 238 |
| disk write latency (ms) | 0.25 | 2.06 |
| disk queue | 0.36 | 1.09 |
| dirty cache at start (MB) | 0.58 | 0.29 |
| dirty cache at end (MB) | 0.59 | 0.37 |
| Defender CPU (s) | 0.00 | 0.00 |
| Defender CPU before (s) | 0.66 | 0.69 |
| disk writes before (MB) | 0.58 | 1.25 |
| CPU busy (%) | 0.45 | 1.00 |
| CPU clock (% of nominal) | 220 | 179 |

### night-3-again / JsonDecode-KeepFiles-net10

Medians over 36 normal and 46 stalled iterations.

| Column | Normal | Stalled |
|---|---:|---:|
| total (ms) | 332 | 721 |
| writes (ms) | 201 | 198 |
| flush to disk (ms) | 132 | 515 |
| check before close (ms) | 0.00 | 0.00 |
| close (ms) | 0.15 | 0.24 |
| after close (ms) | 0.04 | 0.05 |
| delete, untimed (ms) | 0.00 | 0.00 |
| free space (GB) | 133 | 131 |
| disk writes (MB) | 238 | 239 |
| disk write latency (ms) | 0.27 | 1.35 |
| disk queue | 0.41 | 1.03 |
| dirty cache at start (MB) | 2.00 | 1.81 |
| dirty cache at end (MB) | 2.12 | 1.82 |
| Defender CPU (s) | 0.00 | 0.05 |
| Defender CPU before (s) | 0.00 | 0.00 |
| disk writes before (MB) | 0.00 | 0.00 |
| CPU busy (%) | 7.60 | 4.43 |
| CPU clock (% of nominal) | 219 | 175 |

### night-3-again / JsonDecode-Package-net10

Medians over 46 normal and 36 stalled iterations.

| Column | Normal | Stalled |
|---|---:|---:|
| total (ms) | 331 | 1,005 |
| writes (ms) | 202 | 204 |
| flush to disk (ms) | 130 | 804 |
| check before close (ms) | 0.00 | 0.00 |
| close (ms) | 0.18 | 0.25 |
| after close (ms) | 0.04 | 0.06 |
| delete, untimed (ms) | 16.78 | 16.96 |
| free space (GB) | 136 | 136 |
| disk writes (MB) | 237 | 238 |
| disk write latency (ms) | 0.26 | 2.67 |
| disk queue | 0.39 | 1.36 |
| dirty cache at start (MB) | 1.03 | 0.98 |
| dirty cache at end (MB) | 1.07 | 0.97 |
| Defender CPU (s) | 0.00 | 0.04 |
| Defender CPU before (s) | 0.00 | 0.00 |
| disk writes before (MB) | 0.00 | 0.00 |
| CPU busy (%) | 3.81 | 4.07 |
| CPU clock (% of nominal) | 220 | 173 |
