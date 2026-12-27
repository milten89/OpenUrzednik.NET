```

BenchmarkDotNet v0.15.8, Windows 11 (10.0.26300.10253)
AMD Ryzen AI 9 HX 370 w/ Radeon 890M 2.00GHz, 1 CPU, 24 logical and 12 physical cores
.NET SDK 11.0.101
  [Host]               : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4
  .NET 10.0            : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4
  .NET Framework 4.7.2 : .NET Framework 4.8 (4.8.10011.0), X64 RyuJIT VectorSize=256

IterationCount=15  LaunchCount=2  WarmupCount=10  

```
| Method  | Job                  | Runtime              | Mean       | Error     | StdDev    | Median     | P95       | Ratio | RatioSD | Allocated | Alloc Ratio |
|-------- |--------------------- |--------------------- |-----------:|----------:|----------:|-----------:|----------:|------:|--------:|----------:|------------:|
| Library | .NET 10.0            | .NET 10.0            |   9.430 ns | 0.2412 ns | 0.3459 ns |   9.309 ns |  10.23 ns |  1.00 |    0.05 |         - |          NA |
| Scalar  | .NET 10.0            | .NET 10.0            |  51.107 ns | 1.1259 ns | 1.6504 ns |  50.141 ns |  53.87 ns |  5.43 |    0.25 |         - |          NA |
| Library | .NET Framework 4.7.2 | .NET Framework 4.7.2 | 173.309 ns | 4.5405 ns | 6.5118 ns | 169.850 ns | 185.11 ns | 18.40 |    0.92 |         - |          NA |
| Scalar  | .NET Framework 4.7.2 | .NET Framework 4.7.2 | 181.552 ns | 1.9420 ns | 2.5926 ns | 181.138 ns | 185.08 ns | 19.28 |    0.71 |         - |          NA |
