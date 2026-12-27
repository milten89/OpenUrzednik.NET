```

BenchmarkDotNet v0.15.8, Windows 11 (10.0.26300.10253)
AMD Ryzen AI 9 HX 370 w/ Radeon 890M 2.00GHz, 1 CPU, 24 logical and 12 physical cores
.NET SDK 11.0.101
  [Host]               : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4
  .NET 10.0            : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4
  .NET Framework 4.7.2 : .NET Framework 4.8 (4.8.10011.0), X64 RyuJIT VectorSize=256

IterationCount=15  LaunchCount=2  WarmupCount=10  

```
| Method                 | Job                  | Runtime              | Mean       | Error     | StdDev     | P95        | Ratio | RatioSD | Gen0       | Allocated   | Alloc Ratio |
|----------------------- |--------------------- |--------------------- |-----------:|----------:|-----------:|-----------:|------:|--------:|-----------:|------------:|------------:|
| Baseline               | .NET 10.0            | .NET 10.0            |  68.203 ms | 0.2597 ms |  0.3724 ms |  68.780 ms |  1.00 |    0.01 | 11375.0000 |  95989056 B |       1.000 |
| SequentialTryHashData  | .NET 10.0            | .NET 10.0            |  55.138 ms | 0.3324 ms |  0.4872 ms |  55.724 ms |  0.81 |    0.01 |          - |           - |       0.000 |
| SequentialFusedScalar  | .NET 10.0            | .NET 10.0            |  50.073 ms | 0.6838 ms |  0.9806 ms |  52.091 ms |  0.73 |    0.01 |          - |           - |       0.000 |
| ParallelTryHashData    | .NET 10.0            | .NET 10.0            |  14.988 ms | 0.2514 ms |  0.3762 ms |  15.527 ms |  0.22 |    0.01 |          - |      7023 B |       0.000 |
| ParallelFusedScalar    | .NET 10.0            | .NET 10.0            |   7.146 ms | 0.3030 ms |  0.4441 ms |   7.831 ms |  0.10 |    0.01 |          - |      6896 B |       0.000 |
| MultiBuffer256         | .NET 10.0            | .NET 10.0            |  17.406 ms | 0.1268 ms |  0.1777 ms |  17.681 ms |  0.26 |    0.00 |          - |           - |       0.000 |
| MultiBuffer512         | .NET 10.0            | .NET 10.0            |  11.658 ms | 0.2036 ms |  0.2920 ms |  12.171 ms |  0.17 |    0.00 |          - |           - |       0.000 |
| MultiBuffer256Parallel | .NET 10.0            | .NET 10.0            |   4.274 ms | 0.1741 ms |  0.2606 ms |   4.727 ms |  0.06 |    0.00 |          - |      2902 B |       0.000 |
| MultiBuffer512Parallel | .NET 10.0            | .NET 10.0            |   5.455 ms | 0.1109 ms |  0.1625 ms |   5.800 ms |  0.08 |    0.00 |          - |      2242 B |       0.000 |
| ExactThenCandidates512 | .NET 10.0            | .NET 10.0            |  13.734 ms | 0.1935 ms |  0.2836 ms |  14.253 ms |  0.20 |    0.00 |          - |           - |       0.000 |
| Baseline               | .NET Framework 4.7.2 | .NET Framework 4.7.2 | 317.107 ms | 7.5028 ms | 10.7602 ms | 340.706 ms |  4.65 |    0.16 | 39000.0000 | 245521652 B |       2.558 |
| SequentialFusedScalar  | .NET Framework 4.7.2 | .NET Framework 4.7.2 |  60.075 ms | 0.5218 ms |  0.6965 ms |  61.068 ms |  0.88 |    0.01 |          - |           - |       0.000 |
| ParallelFusedScalar    | .NET Framework 4.7.2 | .NET Framework 4.7.2 |   9.518 ms | 0.3424 ms |  0.5126 ms |  10.338 ms |  0.14 |    0.01 |          - |      4992 B |       0.000 |
