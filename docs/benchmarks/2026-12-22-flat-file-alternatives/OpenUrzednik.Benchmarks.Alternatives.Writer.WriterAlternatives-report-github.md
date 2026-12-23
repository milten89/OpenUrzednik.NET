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
| Method         | Job                  | Runtime              | Mean       | Error       | StdDev      | Median   | P95        | Ratio | RatioSD | MB/s  | Mhash/s | Allocated | Alloc Ratio |
|--------------- |--------------------- |--------------------- |-----------:|------------:|------------:|---------:|-----------:|------:|--------:|------:|--------:|----------:|------------:|
| Baseline       | .NET 10.0            | .NET 10.0            |   227.1 ms |     3.23 ms |     4.42 ms | 227.7 ms |   234.2 ms |  1.00 |    0.03 | 1,045 |   16.29 |   1.23 MB |        1.00 |
| Coalesced1M    | .NET 10.0            | .NET 10.0            |   176.1 ms |     2.11 ms |     2.89 ms | 176.1 ms |   180.1 ms |  0.78 |    0.02 | 1,347 |   21.00 |    1.9 MB |        1.55 |
| Coalesced4M    | .NET 10.0            | .NET 10.0            |   190.2 ms |     8.21 ms |    12.29 ms | 186.7 ms |   212.2 ms |  0.84 |    0.06 | 1,247 |   19.44 |   4.82 MB |        3.94 |
| Preallocated1M | .NET 10.0            | .NET 10.0            |   178.1 ms |     3.85 ms |     5.64 ms | 178.8 ms |   187.7 ms |  0.78 |    0.03 | 1,332 |   20.77 |    1.9 MB |        1.55 |
| WriteThrough1M | .NET 10.0            | .NET 10.0            | 1,160.6 ms | 1,321.86 ms | 1,853.06 ms | 289.7 ms | 5,602.7 ms |  5.11 |    8.02 |   204 |    3.19 |    1.9 MB |        1.55 |
| WriteThrough4M | .NET 10.0            | .NET 10.0            | 1,391.3 ms | 1,225.55 ms | 1,757.65 ms | 316.5 ms | 4,915.3 ms |  6.13 |    7.61 |   171 |    2.66 |   4.82 MB |        3.94 |
| Baseline       | .NET 8.0             | .NET 8.0             |   253.2 ms |    11.90 ms |    17.44 ms | 261.0 ms |   274.0 ms |  1.12 |    0.08 |   937 |   14.61 |   1.22 MB |        1.00 |
| Coalesced1M    | .NET 8.0             | .NET 8.0             |   182.7 ms |     7.95 ms |    11.40 ms | 178.4 ms |   207.0 ms |  0.80 |    0.05 | 1,298 |   20.24 |    1.9 MB |        1.55 |
| Coalesced4M    | .NET 8.0             | .NET 8.0             |   190.8 ms |     6.50 ms |     9.72 ms | 187.9 ms |   208.4 ms |  0.84 |    0.05 | 1,244 |   19.39 |   4.82 MB |        3.93 |
| Preallocated1M | .NET 8.0             | .NET 8.0             |   184.7 ms |     7.37 ms |    11.03 ms | 183.4 ms |   205.1 ms |  0.81 |    0.05 | 1,285 |   20.02 |    1.9 MB |        1.55 |
| WriteThrough1M | .NET 8.0             | .NET 8.0             |   525.3 ms |   335.45 ms |   436.18 ms | 347.8 ms |   749.5 ms |  2.31 |    1.88 |   452 |    7.04 |    1.9 MB |        1.55 |
| WriteThrough4M | .NET 8.0             | .NET 8.0             |   303.6 ms |    14.77 ms |    19.20 ms | 299.8 ms |   345.8 ms |  1.34 |    0.09 |   781 |   12.18 |   4.82 MB |        3.93 |
| Baseline       | .NET Framework 4.7.2 | .NET Framework 4.7.2 |   443.1 ms |    39.90 ms |    57.22 ms | 423.0 ms |   538.8 ms |  1.95 |    0.25 |   535 |    8.35 |   3.08 MB |        2.51 |
| Coalesced1M    | .NET Framework 4.7.2 | .NET Framework 4.7.2 |   242.3 ms |    11.01 ms |    16.14 ms | 241.5 ms |   266.5 ms |  1.07 |    0.07 |   979 |   15.26 |   2.13 MB |        1.74 |
| Coalesced4M    | .NET Framework 4.7.2 | .NET Framework 4.7.2 |   235.3 ms |     6.54 ms |     8.74 ms | 234.2 ms |   251.4 ms |  1.04 |    0.04 | 1,008 |   15.72 |   4.89 MB |        3.99 |
| WriteThrough1M | .NET Framework 4.7.2 | .NET Framework 4.7.2 |   424.2 ms |    64.66 ms |    84.08 ms | 390.1 ms |   586.9 ms |  1.87 |    0.36 |   559 |    8.72 |   2.11 MB |        1.72 |
| WriteThrough4M | .NET Framework 4.7.2 | .NET Framework 4.7.2 | 1,417.8 ms | 1,209.24 ms | 1,734.25 ms | 731.0 ms | 5,643.2 ms |  6.25 |    7.51 |   167 |    2.61 |   4.87 MB |        3.98 |
| Baseline       | .NET11.0             | .NET 11.0            |   231.6 ms |     9.40 ms |    13.48 ms | 228.7 ms |   265.1 ms |  1.02 |    0.06 | 1,024 |   15.97 |   1.23 MB |        1.00 |
| Coalesced1M    | .NET11.0             | .NET 11.0            |   176.7 ms |     5.06 ms |     7.42 ms | 174.8 ms |   192.0 ms |  0.78 |    0.04 | 1,343 |   20.93 |    1.9 MB |        1.55 |
| Coalesced4M    | .NET11.0             | .NET 11.0            |   176.4 ms |     2.45 ms |     3.67 ms | 174.8 ms |   182.1 ms |  0.78 |    0.02 | 1,345 |   20.96 |   4.82 MB |        3.94 |
| Preallocated1M | .NET11.0             | .NET 11.0            |   172.6 ms |     1.74 ms |     2.55 ms | 172.4 ms |   176.0 ms |  0.76 |    0.02 | 1,375 |   21.43 |    1.9 MB |        1.55 |
| WriteThrough1M | .NET11.0             | .NET 11.0            |   480.5 ms |   154.44 ms |   200.82 ms | 468.6 ms |   711.2 ms |  2.12 |    0.87 |   494 |    7.70 |    1.9 MB |        1.55 |
| WriteThrough4M | .NET11.0             | .NET 11.0            |   290.2 ms |    12.83 ms |    17.13 ms | 285.8 ms |   303.0 ms |  1.28 |    0.08 |   818 |   12.74 |   4.82 MB |        3.94 |
