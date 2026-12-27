```

BenchmarkDotNet v0.15.8, Windows 11 (10.0.26300.10253)
AMD Ryzen AI 9 HX 370 w/ Radeon 890M 2.00GHz, 1 CPU, 24 logical and 12 physical cores
.NET SDK 11.0.101
  [Host]               : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4
  .NET 10.0            : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4
  .NET Framework 4.7.2 : .NET Framework 4.8 (4.8.10011.0), X64 RyuJIT VectorSize=256

IterationCount=15  LaunchCount=2  WarmupCount=10  

```
| Method                 | Job                  | Runtime              | Mean       | Error      | StdDev     | P95        | Ratio | RatioSD | Gen0       | Allocated   | Alloc Ratio |
|----------------------- |--------------------- |--------------------- |-----------:|-----------:|-----------:|-----------:|------:|--------:|-----------:|------------:|------------:|
| Baseline               | .NET 10.0            | .NET 10.0            |  71.312 ms |  1.4232 ms |  1.9952 ms |  75.043 ms |  1.00 |    0.04 | 11375.0000 |  95989056 B |       1.000 |
| SequentialTryHashData  | .NET 10.0            | .NET 10.0            |  57.894 ms |  0.7059 ms |  0.9663 ms |  59.555 ms |  0.81 |    0.03 |          - |           - |       0.000 |
| SequentialFusedScalar  | .NET 10.0            | .NET 10.0            |  50.260 ms |  0.4896 ms |  0.6864 ms |  51.903 ms |  0.71 |    0.02 |          - |           - |       0.000 |
| ParallelTryHashData    | .NET 10.0            | .NET 10.0            |  14.160 ms |  0.5732 ms |  0.8580 ms |  15.322 ms |  0.20 |    0.01 |          - |      6989 B |       0.000 |
| ParallelFusedScalar    | .NET 10.0            | .NET 10.0            |   6.887 ms |  0.2463 ms |  0.3452 ms |   7.565 ms |  0.10 |    0.01 |          - |      6821 B |       0.000 |
| MultiBuffer256         | .NET 10.0            | .NET 10.0            |  17.549 ms |  0.1790 ms |  0.2450 ms |  17.886 ms |  0.25 |    0.01 |          - |           - |       0.000 |
| MultiBuffer512         | .NET 10.0            | .NET 10.0            |  11.838 ms |  0.0545 ms |  0.0746 ms |  11.938 ms |  0.17 |    0.00 |          - |           - |       0.000 |
| MultiBuffer256Parallel | .NET 10.0            | .NET 10.0            |   4.182 ms |  0.1879 ms |  0.2754 ms |   4.684 ms |  0.06 |    0.00 |          - |      2910 B |       0.000 |
| MultiBuffer512Parallel | .NET 10.0            | .NET 10.0            |   5.376 ms |  0.0443 ms |  0.0591 ms |   5.480 ms |  0.08 |    0.00 |          - |      2230 B |       0.000 |
| ExactThenCandidates512 | .NET 10.0            | .NET 10.0            |  13.966 ms |  0.0929 ms |  0.1362 ms |  14.171 ms |  0.20 |    0.01 |          - |           - |       0.000 |
| Package                | .NET 10.0            | .NET 10.0            |  13.438 ms |  0.1026 ms |  0.1439 ms |  13.735 ms |  0.19 |    0.01 |          - |      1496 B |       0.000 |
| Baseline               | .NET Framework 4.7.2 | .NET Framework 4.7.2 | 327.911 ms | 12.7946 ms | 17.9363 ms | 363.204 ms |  4.60 |    0.28 | 39000.0000 | 245521652 B |       2.558 |
| SequentialFusedScalar  | .NET Framework 4.7.2 | .NET Framework 4.7.2 |  59.972 ms |  0.6559 ms |  0.8979 ms |  62.213 ms |  0.84 |    0.03 |          - |           - |       0.000 |
| ParallelFusedScalar    | .NET Framework 4.7.2 | .NET Framework 4.7.2 |   9.480 ms |  0.3347 ms |  0.5010 ms |  10.229 ms |  0.13 |    0.01 |          - |      5376 B |       0.000 |
| Package                | .NET Framework 4.7.2 | .NET Framework 4.7.2 |  61.942 ms |  1.2667 ms |  1.7758 ms |  65.626 ms |  0.87 |    0.03 |          - |           - |       0.000 |
