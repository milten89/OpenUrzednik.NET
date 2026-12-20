```

BenchmarkDotNet v0.15.8, Windows 11 (10.0.26300.10251)
AMD Ryzen AI 9 HX 370 w/ Radeon 890M 2.00GHz, 1 CPU, 24 logical and 12 physical cores
.NET SDK 11.0.101
  [Host]               : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4
  .NET 10.0            : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4
  .NET Framework 4.7.2 : .NET Framework 4.8 (4.8.10011.0), X64 RyuJIT VectorSize=256
  .NET11.0             : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

IterationCount=15  LaunchCount=2  WarmupCount=10  

```
| Method  | Job                  | Runtime              | Mean      | Error     | StdDev    | P95       | Ratio | RatioSD | Allocated | Alloc Ratio |
|-------- |--------------------- |--------------------- |----------:|----------:|----------:|----------:|------:|--------:|----------:|------------:|
| Library | .NET 10.0            | .NET 10.0            |  10.36 ns |  0.889 ns |  1.247 ns |  13.12 ns |  1.01 |    0.16 |         - |          NA |
| Scalar  | .NET 10.0            | .NET 10.0            | 641.40 ns | 26.507 ns | 39.675 ns | 702.53 ns | 62.67 |    7.47 |         - |          NA |
| Library | .NET Framework 4.7.2 | .NET Framework 4.7.2 | 885.83 ns | 44.148 ns | 66.079 ns | 993.46 ns | 86.56 |   10.91 |         - |          NA |
| Scalar  | .NET Framework 4.7.2 | .NET Framework 4.7.2 | 857.42 ns | 29.197 ns | 43.701 ns | 923.36 ns | 83.78 |    9.55 |         - |          NA |
| Library | .NET11.0             | .NET 11.0            |  18.61 ns |  0.863 ns |  1.292 ns |  20.86 ns |  1.82 |    0.22 |         - |          NA |
| Scalar  | .NET11.0             | .NET 11.0            | 567.20 ns | 18.257 ns | 27.327 ns | 614.99 ns | 55.42 |    6.25 |         - |          NA |
