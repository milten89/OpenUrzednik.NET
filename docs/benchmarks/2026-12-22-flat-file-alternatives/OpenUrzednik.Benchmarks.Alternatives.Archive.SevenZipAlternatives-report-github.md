```

BenchmarkDotNet v0.15.8, Windows 11 (10.0.26300.10253)
AMD Ryzen AI 9 HX 370 w/ Radeon 890M 2.00GHz, 1 CPU, 24 logical and 12 physical cores
.NET SDK 11.0.101
  [Host]               : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4
  .NET 10.0            : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4
  .NET 8.0             : .NET 8.0.34 (8.0.34, 8.0.3426.52217), X64 RyuJIT x86-64-v4
  .NET Framework 4.7.2 : .NET Framework 4.8 (4.8.10011.0), X64 RyuJIT VectorSize=256
  .NET11.0             : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

InvocationCount=1  IterationCount=15  LaunchCount=2  
UnrollFactor=1  WarmupCount=10  

```
| Method                         | Job                  | Runtime              | Categories | Mean      | Error    | StdDev   | P95       | Ratio | RatioSD | MB/s  | Mhash/s | Size MB | Gen0      | Gen1      | Gen2      | Allocated | Alloc Ratio |
|------------------------------- |--------------------- |--------------------- |----------- |----------:|---------:|---------:|----------:|------:|--------:|------:|--------:|--------:|----------:|----------:|----------:|----------:|------------:|
| DecodeArchiveApi               | .NET 10.0            | .NET 10.0            | LzmaOnly   |  10.942 s | 0.0642 s | 0.0961 s |  11.065 s |  1.00 |    0.01 | 22.82 |       - |   249.7 |         - |         - |         - |   1.29 MB |        1.00 |
| DecodeRawLzma2                 | .NET 10.0            | .NET 10.0            | LzmaOnly   |  10.988 s | 0.0870 s | 0.1302 s |  11.185 s |  1.00 |    0.01 | 22.73 |       - |   249.7 |         - |         - |         - |   1.24 MB |        0.96 |
| DecodeArchiveApiAsync          | .NET 10.0            | .NET 10.0            | LzmaOnly   |  37.236 s | 0.1382 s | 0.2069 s |  37.541 s |  3.40 |    0.03 |  6.71 |       - |   249.7 |         - |         - |         - |   52.1 MB |       40.38 |
| DecodeRawLzma2Async            | .NET 10.0            | .NET 10.0            | LzmaOnly   |  40.788 s | 0.5284 s | 0.7909 s |  41.741 s |  3.73 |    0.08 |  6.12 |       - |   249.7 |         - |         - |         - |  59.92 MB |       46.44 |
| DecodeNative                   | .NET 10.0            | .NET 10.0            | LzmaOnly   |   2.835 s | 0.0367 s | 0.0549 s |   2.927 s |  0.26 |    0.01 | 88.10 |       - |   249.7 |         - |         - |         - |   1.19 MB |        0.92 |
| DecodeArchiveApi               | .NET 8.0             | .NET 8.0             | LzmaOnly   |  11.242 s | 0.1110 s | 0.1662 s |  11.501 s |  1.03 |    0.02 | 22.22 |       - |   249.7 |         - |         - |         - |   1.29 MB |        1.00 |
| DecodeRawLzma2                 | .NET 8.0             | .NET 8.0             | LzmaOnly   |  11.711 s | 0.0661 s | 0.0989 s |  11.857 s |  1.07 |    0.01 | 21.32 |       - |   249.7 |         - |         - |         - |   1.24 MB |        0.96 |
| DecodeArchiveApiAsync          | .NET 8.0             | .NET 8.0             | LzmaOnly   |  47.487 s | 0.0768 s | 0.1150 s |  47.614 s |  4.34 |    0.04 |  5.26 |       - |   249.7 |         - |         - |         - |  14.11 MB |       10.94 |
| DecodeRawLzma2Async            | .NET 8.0             | .NET 8.0             | LzmaOnly   |  51.583 s | 0.1363 s | 0.1998 s |  51.921 s |  4.71 |    0.04 |  4.84 |       - |   249.7 |         - |         - |         - |  47.66 MB |       36.94 |
| DecodeNative                   | .NET 8.0             | .NET 8.0             | LzmaOnly   |   2.842 s | 0.0427 s | 0.0599 s |   2.943 s |  0.26 |    0.01 | 87.86 |       - |   249.7 |         - |         - |         - |   1.19 MB |        0.92 |
| DecodeArchiveApi               | .NET Framework 4.7.2 | .NET Framework 4.7.2 | LzmaOnly   |  14.513 s | 0.0491 s | 0.0704 s |  14.638 s |  1.33 |    0.01 | 17.21 |       - |   249.7 | 1000.0000 | 1000.0000 | 1000.0000 |   63.3 MB |       49.06 |
| DecodeRawLzma2                 | .NET Framework 4.7.2 | .NET Framework 4.7.2 | LzmaOnly   |  14.400 s | 0.0647 s | 0.0968 s |  14.556 s |  1.32 |    0.01 | 17.34 |       - |   249.7 | 1000.0000 | 1000.0000 | 1000.0000 |  63.25 MB |       49.02 |
| DecodeArchiveApiAsync          | .NET Framework 4.7.2 | .NET Framework 4.7.2 | LzmaOnly   | 212.540 s | 0.2305 s | 0.3231 s | 212.997 s | 19.43 |    0.17 |  1.18 |       - |   249.7 | 2000.0000 | 1000.0000 | 1000.0000 |  70.48 MB |       54.62 |
| DecodeNative                   | .NET Framework 4.7.2 | .NET Framework 4.7.2 | LzmaOnly   |   2.854 s | 0.0380 s | 0.0545 s |   2.939 s |  0.26 |    0.01 | 87.52 |       - |   249.7 |         - |         - |         - |    1.2 MB |        0.93 |
| DecodeArchiveApi               | .NET11.0             | .NET 11.0            | LzmaOnly   |  10.921 s | 0.0754 s | 0.1105 s |  11.073 s |  1.00 |    0.01 | 22.87 |       - |   249.7 |         - |         - |         - |   1.29 MB |        1.00 |
| DecodeRawLzma2                 | .NET11.0             | .NET 11.0            | LzmaOnly   |  10.980 s | 0.0801 s | 0.1199 s |  11.132 s |  1.00 |    0.01 | 22.75 |       - |   249.7 |         - |         - |         - |   1.24 MB |        0.96 |
| DecodeArchiveApiAsync          | .NET11.0             | .NET 11.0            | LzmaOnly   |  36.989 s | 0.1478 s | 0.2213 s |  37.351 s |  3.38 |    0.04 |  6.75 |       - |   249.7 |         - |         - |         - |   20.1 MB |       15.58 |
| DecodeRawLzma2Async            | .NET11.0             | .NET 11.0            | LzmaOnly   |  41.263 s | 0.0647 s | 0.0969 s |  41.455 s |  3.77 |    0.03 |  6.05 |       - |   249.7 |         - |         - |         - |  16.92 MB |       13.11 |
| DecodeNative                   | .NET11.0             | .NET 11.0            | LzmaOnly   |   2.872 s | 0.0475 s | 0.0696 s |   2.975 s |  0.26 |    0.01 | 86.97 |       - |   249.7 |         - |         - |         - |   1.19 MB |        0.92 |
|                                |                      |                      |            |           |          |          |           |       |         |       |         |         |           |           |           |           |             |
| Baseline                       | .NET 10.0            | .NET 10.0            | Refresh    |  12.188 s | 0.0712 s | 0.1065 s |  12.333 s |  1.00 |    0.01 | 20.49 |    0.30 |   249.7 |         - |         - |         - |  64.64 MB |        1.00 |
| RawLzma2                       | .NET 10.0            | .NET 10.0            | Refresh    |  12.316 s | 0.2586 s | 0.3790 s |  13.086 s |  1.01 |    0.03 | 20.28 |    0.30 |   249.7 |         - |         - |         - |  28.51 MB |        0.44 |
| NativeSevenZip                 | .NET 10.0            | .NET 10.0            | Refresh    |   3.823 s | 0.0768 s | 0.1076 s |   4.008 s |  0.31 |    0.01 | 65.33 |    0.97 |   249.7 |         - |         - |         - |   7.55 MB |        0.12 |
| PipelinedArchive               | .NET 10.0            | .NET 10.0            | Refresh    |  11.198 s | 0.0599 s | 0.0896 s |  11.330 s |  0.92 |    0.01 | 22.30 |    0.33 |   249.7 |         - |         - |         - |  44.95 MB |        0.70 |
| PipelinedRaw                   | .NET 10.0            | .NET 10.0            | Refresh    |  11.389 s | 0.0708 s | 0.1037 s |  11.531 s |  0.93 |    0.01 | 21.93 |    0.32 |   249.7 |         - |         - |         - |   76.9 MB |        1.19 |
| PipelinedRawScannerWriteBehind | .NET 10.0            | .NET 10.0            | Refresh    |  11.417 s | 0.0645 s | 0.0965 s |  11.571 s |  0.94 |    0.01 | 21.88 |    0.32 |   249.7 |         - |         - |         - |  57.99 MB |        0.90 |
| Baseline                       | .NET 8.0             | .NET 8.0             | Refresh    |  14.036 s | 0.0761 s | 0.1139 s |  14.181 s |  1.15 |    0.01 | 17.79 |    0.26 |   249.7 |         - |         - |         - |   52.9 MB |        0.82 |
| RawLzma2                       | .NET 8.0             | .NET 8.0             | Refresh    |  14.464 s | 0.3701 s | 0.5539 s |  15.252 s |  1.19 |    0.05 | 17.27 |    0.26 |   249.7 |         - |         - |         - |  16.39 MB |        0.25 |
| NativeSevenZip                 | .NET 8.0             | .NET 8.0             | Refresh    |   4.662 s | 0.1607 s | 0.2405 s |   5.152 s |  0.38 |    0.02 | 53.56 |    0.79 |   249.7 |         - |         - |         - |   7.55 MB |        0.12 |
| PipelinedArchive               | .NET 8.0             | .NET 8.0             | Refresh    |  11.787 s | 0.0584 s | 0.0874 s |  11.917 s |  0.97 |    0.01 | 21.19 |    0.31 |   249.7 |         - |         - |         - |  44.95 MB |        0.70 |
| PipelinedRaw                   | .NET 8.0             | .NET 8.0             | Refresh    |  12.149 s | 0.0737 s | 0.1103 s |  12.296 s |  1.00 |    0.01 | 20.56 |    0.30 |   249.7 |         - |         - |         - |   76.9 MB |        1.19 |
| PipelinedRawScannerWriteBehind | .NET 8.0             | .NET 8.0             | Refresh    |  11.902 s | 0.0643 s | 0.0962 s |  12.029 s |  0.98 |    0.01 | 20.98 |    0.31 |   249.7 |         - |         - |         - |  57.98 MB |        0.90 |
| Baseline                       | .NET Framework 4.7.2 | .NET Framework 4.7.2 | Refresh    |  18.990 s | 0.0842 s | 0.1261 s |  19.140 s |  1.56 |    0.02 | 13.15 |    0.19 |   249.7 | 2000.0000 | 1000.0000 | 1000.0000 |  73.44 MB |        1.14 |
| RawLzma2                       | .NET Framework 4.7.2 | .NET Framework 4.7.2 | Refresh    |  18.922 s | 0.0597 s | 0.0857 s |  19.060 s |  1.55 |    0.02 | 13.20 |    0.20 |   249.7 | 2000.0000 | 1000.0000 | 1000.0000 |  73.03 MB |        1.13 |
| NativeSevenZip                 | .NET Framework 4.7.2 | .NET Framework 4.7.2 | Refresh    |   6.794 s | 0.0524 s | 0.0769 s |   6.915 s |  0.56 |    0.01 | 36.76 |    0.54 |   249.7 | 3000.0000 | 1000.0000 |         - |  20.62 MB |        0.32 |
| PipelinedArchive               | .NET Framework 4.7.2 | .NET Framework 4.7.2 | Refresh    |  15.338 s | 0.0499 s | 0.0746 s |  15.437 s |  1.26 |    0.01 | 16.28 |    0.24 |   249.7 | 4000.0000 | 3000.0000 | 2000.0000 |     83 MB |        1.28 |
| PipelinedRaw                   | .NET Framework 4.7.2 | .NET Framework 4.7.2 | Refresh    |  15.427 s | 0.0620 s | 0.0908 s |  15.594 s |  1.27 |    0.01 | 16.19 |    0.24 |   249.7 | 4000.0000 | 3000.0000 | 2000.0000 |  82.91 MB |        1.28 |
| PipelinedRawScannerWriteBehind | .NET Framework 4.7.2 | .NET Framework 4.7.2 | Refresh    |  15.052 s | 0.0626 s | 0.0937 s |  15.240 s |  1.24 |    0.01 | 16.59 |    0.25 |   249.7 | 2000.0000 | 2000.0000 | 2000.0000 |  88.81 MB |        1.37 |
| Baseline                       | .NET11.0             | .NET 11.0            | Refresh    |  12.129 s | 0.0921 s | 0.1378 s |  12.338 s |  1.00 |    0.01 | 20.59 |    0.30 |   249.7 |         - |         - |         - |  32.45 MB |        0.50 |
| RawLzma2                       | .NET11.0             | .NET 11.0            | Refresh    |  12.295 s | 0.0845 s | 0.1239 s |  12.482 s |  1.01 |    0.01 | 20.31 |    0.30 |   249.7 |         - |         - |         - |   4.45 MB |        0.07 |
| NativeSevenZip                 | .NET11.0             | .NET 11.0            | Refresh    |   3.857 s | 0.0740 s | 0.1037 s |   4.051 s |  0.32 |    0.01 | 64.76 |    0.96 |   249.7 |         - |         - |         - |   7.55 MB |        0.12 |
| PipelinedArchive               | .NET11.0             | .NET 11.0            | Refresh    |  11.443 s | 0.0679 s | 0.1016 s |  11.572 s |  0.94 |    0.01 | 21.82 |    0.32 |   249.7 |         - |         - |         - |  44.95 MB |        0.70 |
| PipelinedRaw                   | .NET11.0             | .NET 11.0            | Refresh    |  11.464 s | 0.0754 s | 0.1128 s |  11.623 s |  0.94 |    0.01 | 21.78 |    0.32 |   249.7 |         - |         - |         - |   44.9 MB |        0.69 |
| PipelinedRawScannerWriteBehind | .NET11.0             | .NET 11.0            | Refresh    |  11.347 s | 0.0572 s | 0.0855 s |  11.463 s |  0.93 |    0.01 | 22.01 |    0.33 |   249.7 |         - |         - |         - |  57.95 MB |        0.90 |
