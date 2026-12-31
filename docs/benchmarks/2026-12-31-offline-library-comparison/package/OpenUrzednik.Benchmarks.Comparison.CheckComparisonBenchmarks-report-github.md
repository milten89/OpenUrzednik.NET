```

BenchmarkDotNet v0.15.8, Windows 11 (10.0.26300.10253)
AMD Ryzen AI 9 HX 370 w/ Radeon 890M 2.00GHz, 1 CPU, 24 logical and 12 physical cores
.NET SDK 11.0.101
  [Host]    : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4
  .NET 10.0 : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4

Job=.NET 10.0  Runtime=.NET 10.0  Toolchain=net10.0  
IterationCount=15  LaunchCount=2  WarmupCount=10  

```
| Method                | Profile  | Mean        | Error    | StdDev   | P95         | Allocated |
|---------------------- |--------- |------------:|---------:|---------:|------------:|----------:|
| **CheckListed**           | **Balanced** |  **1,783.7 μs** |  **6.08 μs** |  **8.72 μs** |  **1,798.0 μs** |    **1.1 KB** |
| CheckMissAtMaskedBank | Balanced | 11,592.5 μs | 25.78 μs | 38.59 μs | 11,654.4 μs |   3.73 KB |
| CheckVirtualHit       | Balanced |  4,260.6 μs |  7.46 μs | 10.70 μs |  4,280.3 μs |   1.63 KB |
| CheckMany             | Balanced |    414.8 μs |  3.27 μs |  4.59 μs |    421.8 μs |   1.59 KB |
| **CheckListed**           | **Memory**   |  **1,773.0 μs** |  **4.89 μs** |  **7.17 μs** |  **1,785.3 μs** |    **1.1 KB** |
| CheckMissAtMaskedBank | Memory   | 12,093.9 μs | 41.94 μs | 58.79 μs | 12,182.9 μs |   3.73 KB |
| CheckVirtualHit       | Memory   |  4,262.4 μs |  8.49 μs | 12.18 μs |  4,281.8 μs |   1.63 KB |
| CheckMany             | Memory   |    416.4 μs |  3.21 μs |  4.80 μs |    424.3 μs |   1.71 KB |
| **CheckListed**           | **Speed**    |  **1,766.5 μs** |  **4.24 μs** |  **6.21 μs** |  **1,777.3 μs** |    **1.1 KB** |
| CheckMissAtMaskedBank | Speed    |  6,271.8 μs | 65.31 μs | 93.67 μs |  6,421.5 μs |   6.45 KB |
| CheckVirtualHit       | Speed    |  4,283.9 μs | 17.45 μs | 25.58 μs |  4,328.5 μs |   1.63 KB |
| CheckMany             | Speed    |    444.4 μs |  6.66 μs |  9.97 μs |    461.2 μs |   1.75 KB |
