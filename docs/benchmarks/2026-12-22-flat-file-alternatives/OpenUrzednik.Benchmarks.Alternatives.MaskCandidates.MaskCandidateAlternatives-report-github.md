```

BenchmarkDotNet v0.15.8, Windows 11 (10.0.26300.10253)
AMD Ryzen AI 9 HX 370 w/ Radeon 890M 2.00GHz, 1 CPU, 24 logical and 12 physical cores
.NET SDK 11.0.101
  [Host]               : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4
  .NET 10.0            : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4
  .NET 8.0             : .NET 8.0.34 (8.0.34, 8.0.3426.52217), X64 RyuJIT x86-64-v4
  .NET Framework 4.7.2 : .NET Framework 4.8 (4.8.10011.0), X64 RyuJIT VectorSize=256
  .NET11.0             : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

IterationCount=15  LaunchCount=2  WarmupCount=10  

```
| Method                 | Job                  | Runtime              | Mean       | Error     | StdDev    | Median     | P95        | Ratio | RatioSD | Gen0       | Allocated   | Alloc Ratio |
|----------------------- |--------------------- |--------------------- |-----------:|----------:|----------:|-----------:|-----------:|------:|--------:|-----------:|------------:|------------:|
| Baseline               | .NET 10.0            | .NET 10.0            |  60.951 ms | 1.0060 ms | 1.4103 ms |  60.977 ms |  63.729 ms |  1.00 |    0.03 | 11375.0000 |  95989056 B |       1.000 |
| SequentialTryHashData  | .NET 10.0            | .NET 10.0            |  49.750 ms | 0.5593 ms | 0.7656 ms |  49.685 ms |  51.012 ms |  0.82 |    0.02 |          - |           - |       0.000 |
| SequentialFusedScalar  | .NET 10.0            | .NET 10.0            |  43.175 ms | 0.2326 ms | 0.3106 ms |  43.120 ms |  43.636 ms |  0.71 |    0.02 |          - |           - |       0.000 |
| ParallelTryHashData    | .NET 10.0            | .NET 10.0            |  11.911 ms | 0.5067 ms | 0.7427 ms |  12.354 ms |  12.877 ms |  0.20 |    0.01 |          - |      6992 B |       0.000 |
| ParallelFusedScalar    | .NET 10.0            | .NET 10.0            |   5.617 ms | 0.1384 ms | 0.2072 ms |   5.545 ms |   5.935 ms |  0.09 |    0.00 |          - |      6765 B |       0.000 |
| MultiBuffer256         | .NET 10.0            | .NET 10.0            |  15.193 ms | 0.1267 ms | 0.1857 ms |  15.163 ms |  15.574 ms |  0.25 |    0.01 |          - |           - |       0.000 |
| MultiBuffer512         | .NET 10.0            | .NET 10.0            |  10.261 ms | 0.0545 ms | 0.0746 ms |  10.254 ms |  10.414 ms |  0.17 |    0.00 |          - |           - |       0.000 |
| MultiBuffer256Parallel | .NET 10.0            | .NET 10.0            |   3.596 ms | 0.0898 ms | 0.1259 ms |   3.573 ms |   3.820 ms |  0.06 |    0.00 |          - |      2932 B |       0.000 |
| MultiBuffer512Parallel | .NET 10.0            | .NET 10.0            |   4.915 ms | 0.1287 ms | 0.1886 ms |   4.832 ms |   5.334 ms |  0.08 |    0.00 |          - |      2232 B |       0.000 |
| ExactThenCandidates512 | .NET 10.0            | .NET 10.0            |  12.121 ms | 0.0907 ms | 0.1242 ms |  12.081 ms |  12.330 ms |  0.20 |    0.00 |          - |           - |       0.000 |
| Baseline               | .NET 8.0             | .NET 8.0             |  63.847 ms | 0.6723 ms | 0.9202 ms |  63.592 ms |  65.372 ms |  1.05 |    0.03 | 11375.0000 |  95989056 B |       1.000 |
| SequentialTryHashData  | .NET 8.0             | .NET 8.0             |  49.740 ms | 0.6613 ms | 0.8598 ms |  49.619 ms |  51.408 ms |  0.82 |    0.02 |          - |           - |       0.000 |
| SequentialFusedScalar  | .NET 8.0             | .NET 8.0             |  43.950 ms | 0.3264 ms | 0.4576 ms |  43.790 ms |  44.792 ms |  0.72 |    0.02 |          - |           - |       0.000 |
| ParallelTryHashData    | .NET 8.0             | .NET 8.0             |  11.865 ms | 0.4774 ms | 0.7145 ms |  11.858 ms |  12.809 ms |  0.19 |    0.01 |          - |      6980 B |       0.000 |
| ParallelFusedScalar    | .NET 8.0             | .NET 8.0             |   5.723 ms | 0.1509 ms | 0.2259 ms |   5.670 ms |   6.118 ms |  0.09 |    0.00 |          - |      6734 B |       0.000 |
| MultiBuffer256         | .NET 8.0             | .NET 8.0             |  16.572 ms | 0.1343 ms | 0.1839 ms |  16.493 ms |  16.934 ms |  0.27 |    0.01 |          - |           - |       0.000 |
| MultiBuffer512         | .NET 8.0             | .NET 8.0             |  10.935 ms | 0.1404 ms | 0.1969 ms |  10.997 ms |  11.202 ms |  0.18 |    0.01 |          - |         1 B |       0.000 |
| MultiBuffer256Parallel | .NET 8.0             | .NET 8.0             |   3.928 ms | 0.1249 ms | 0.1751 ms |   3.909 ms |   4.284 ms |  0.06 |    0.00 |          - |      2931 B |       0.000 |
| MultiBuffer512Parallel | .NET 8.0             | .NET 8.0             |   5.438 ms | 0.0262 ms | 0.0368 ms |   5.437 ms |   5.487 ms |  0.09 |    0.00 |          - |      2252 B |       0.000 |
| ExactThenCandidates512 | .NET 8.0             | .NET 8.0             |  12.767 ms | 0.1412 ms | 0.1979 ms |  12.797 ms |  13.041 ms |  0.21 |    0.01 |          - |           - |       0.000 |
| Baseline               | .NET Framework 4.7.2 | .NET Framework 4.7.2 | 267.300 ms | 3.2736 ms | 4.4809 ms | 265.447 ms | 276.962 ms |  4.39 |    0.12 | 39000.0000 | 245521652 B |       2.558 |
| SequentialFusedScalar  | .NET Framework 4.7.2 | .NET Framework 4.7.2 |  52.452 ms | 0.8167 ms | 1.1449 ms |  52.017 ms |  55.048 ms |  0.86 |    0.03 |          - |           - |       0.000 |
| ParallelFusedScalar    | .NET Framework 4.7.2 | .NET Framework 4.7.2 |   7.654 ms | 0.1677 ms | 0.2510 ms |   7.588 ms |   7.992 ms |  0.13 |    0.00 |          - |      4928 B |       0.000 |
| Baseline               | .NET11.0             | .NET 11.0            |  60.896 ms | 1.4442 ms | 2.1169 ms |  60.271 ms |  65.118 ms |  1.00 |    0.04 | 11444.4444 |  95989056 B |       1.000 |
| SequentialTryHashData  | .NET11.0             | .NET 11.0            |  49.899 ms | 0.8322 ms | 1.1667 ms |  49.722 ms |  52.031 ms |  0.82 |    0.03 |          - |           - |       0.000 |
| SequentialFusedScalar  | .NET11.0             | .NET 11.0            |  43.440 ms | 0.4226 ms | 0.5785 ms |  43.296 ms |  44.629 ms |  0.71 |    0.02 |          - |           - |       0.000 |
| ParallelTryHashData    | .NET11.0             | .NET 11.0            |  12.506 ms | 0.1240 ms | 0.1817 ms |  12.470 ms |  12.807 ms |  0.21 |    0.01 |          - |      7330 B |       0.000 |
| ParallelFusedScalar    | .NET11.0             | .NET 11.0            |   5.583 ms | 0.1448 ms | 0.2167 ms |   5.515 ms |   5.937 ms |  0.09 |    0.00 |          - |      7255 B |       0.000 |
| MultiBuffer256         | .NET11.0             | .NET 11.0            |  15.234 ms | 0.1374 ms | 0.1835 ms |  15.218 ms |  15.495 ms |  0.25 |    0.01 |          - |           - |       0.000 |
| MultiBuffer512         | .NET11.0             | .NET 11.0            |  10.238 ms | 0.0490 ms | 0.0655 ms |  10.228 ms |  10.331 ms |  0.17 |    0.00 |          - |           - |       0.000 |
| MultiBuffer256Parallel | .NET11.0             | .NET 11.0            |   3.462 ms | 0.0906 ms | 0.1270 ms |   3.429 ms |   3.729 ms |  0.06 |    0.00 |          - |      2973 B |       0.000 |
| MultiBuffer512Parallel | .NET11.0             | .NET 11.0            |   4.778 ms | 0.0424 ms | 0.0580 ms |   4.762 ms |   4.880 ms |  0.08 |    0.00 |          - |      2233 B |       0.000 |
| ExactThenCandidates512 | .NET11.0             | .NET 11.0            |  12.074 ms | 0.0879 ms | 0.1204 ms |  12.047 ms |  12.328 ms |  0.20 |    0.00 |          - |           - |       0.000 |
