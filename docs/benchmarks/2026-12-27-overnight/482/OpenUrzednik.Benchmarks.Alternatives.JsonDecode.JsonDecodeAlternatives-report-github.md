```

BenchmarkDotNet v0.15.8, Windows 11 (10.0.26300.10253)
AMD Ryzen AI 9 HX 370 w/ Radeon 890M 2.00GHz, 1 CPU, 24 logical and 12 physical cores
.NET SDK 11.0.101
  [Host]               : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4
  .NET 10.0            : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4
  .NET Framework 4.7.2 : .NET Framework 4.8 (4.8.10011.0), X64 RyuJIT VectorSize=256

IterationCount=15  LaunchCount=2  WarmupCount=10  
Categories=Hex  

```
| Method     | Job                  | Runtime              | Mean       | Error     | StdDev    | P95        | Ratio | RatioSD | Allocated | Alloc Ratio |
|----------- |--------------------- |--------------------- |-----------:|----------:|----------:|-----------:|------:|--------:|----------:|------------:|
| HexLibrary | .NET 10.0            | .NET 10.0            |   9.314 ns | 0.2724 ns | 0.3992 ns |   9.989 ns |  1.00 |    0.06 |         - |          NA |
| HexScalar  | .NET 10.0            | .NET 10.0            |  52.247 ns | 1.3124 ns | 1.9238 ns |  56.234 ns |  5.62 |    0.30 |         - |          NA |
| HexTable   | .NET 10.0            | .NET 10.0            |  59.247 ns | 0.5390 ns | 0.7901 ns |  60.799 ns |  6.37 |    0.27 |         - |          NA |
| HexSimd    | .NET 10.0            | .NET 10.0            |   5.970 ns | 0.0487 ns | 0.0651 ns |   6.092 ns |  0.64 |    0.03 |         - |          NA |
| HexLibrary | .NET Framework 4.7.2 | .NET Framework 4.7.2 | 122.796 ns | 1.3890 ns | 1.9472 ns | 127.074 ns | 13.21 |    0.57 |         - |          NA |
| HexScalar  | .NET Framework 4.7.2 | .NET Framework 4.7.2 | 176.415 ns | 2.5797 ns | 3.4439 ns | 181.820 ns | 18.97 |    0.85 |         - |          NA |
| HexTable   | .NET Framework 4.7.2 | .NET Framework 4.7.2 | 109.751 ns | 2.0657 ns | 2.9626 ns | 116.106 ns | 11.80 |    0.57 |         - |          NA |
