```

BenchmarkDotNet v0.15.8, Windows 11 (10.0.26300.10253)
AMD Ryzen AI 9 HX 370 w/ Radeon 890M 2.00GHz, 1 CPU, 24 logical and 12 physical cores
.NET SDK 11.0.101
  [Host]               : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4
  .NET 10.0            : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4
  .NET Framework 4.7.2 : .NET Framework 4.8 (4.8.10011.0), X64 RyuJIT VectorSize=256

IterationCount=15  LaunchCount=2  WarmupCount=10  

```
| Method  | Job                  | Runtime              | Mean       | Error     | StdDev    | P95        | Ratio | RatioSD | Allocated | Alloc Ratio |
|-------- |--------------------- |--------------------- |-----------:|----------:|----------:|-----------:|------:|--------:|----------:|------------:|
| Library | .NET 10.0            | .NET 10.0            |   9.198 ns | 0.1753 ns | 0.2457 ns |   9.638 ns |  1.00 |    0.04 |         - |          NA |
| Scalar  | .NET 10.0            | .NET 10.0            |  50.949 ns | 1.0968 ns | 1.5729 ns |  53.986 ns |  5.54 |    0.22 |         - |          NA |
| Library | .NET Framework 4.7.2 | .NET Framework 4.7.2 | 116.437 ns | 1.4223 ns | 1.8988 ns | 120.735 ns | 12.67 |    0.38 |         - |          NA |
| Scalar  | .NET Framework 4.7.2 | .NET Framework 4.7.2 | 181.528 ns | 3.0843 ns | 4.2218 ns | 190.774 ns | 19.75 |    0.67 |         - |          NA |
