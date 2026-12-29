```

BenchmarkDotNet v0.15.8, Windows 11 (10.0.26300.10253)
AMD Ryzen AI 9 HX 370 w/ Radeon 890M 2.00GHz, 1 CPU, 24 logical and 12 physical cores
.NET SDK 11.0.101
  [Host]               : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4
  .NET 10.0            : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4
  .NET Framework 4.7.2 : .NET Framework 4.8 (4.8.10011.0), X64 RyuJIT VectorSize=256

IterationCount=15  LaunchCount=2  WarmupCount=10  
Categories=SortCheck  

```
| Method            | Job                  | Runtime              | Mean      | Error     | StdDev    | P95       | Ratio | RatioSD | MB/s   | Mhash/s | Allocated | Alloc Ratio |
|------------------ |--------------------- |--------------------- |----------:|----------:|----------:|----------:|------:|--------:|-------:|--------:|----------:|------------:|
| SortCheckScanner  | .NET 10.0            | .NET 10.0            |  8.810 ms | 0.0502 ms | 0.0720 ms |  8.922 ms |  1.00 |    0.01 | 24,331 |     380 | 256.11 KB |        1.00 |
| SortCheckSequence | .NET 10.0            | .NET 10.0            |  8.349 ms | 0.0411 ms | 0.0602 ms |  8.450 ms |  0.95 |    0.01 | 25,675 |     401 | 256.07 KB |        1.00 |
| SortCheckUlong    | .NET 10.0            | .NET 10.0            |  5.372 ms | 0.1295 ms | 0.1773 ms |  5.577 ms |  0.61 |    0.02 | 39,905 |     624 | 256.07 KB |        1.00 |
| SortCheckVector   | .NET 10.0            | .NET 10.0            |  5.454 ms | 0.0712 ms | 0.1044 ms |  5.617 ms |  0.62 |    0.01 | 39,305 |     614 | 256.07 KB |        1.00 |
| SortCheckScanner  | .NET Framework 4.7.2 | .NET Framework 4.7.2 | 35.260 ms | 0.0911 ms | 0.1306 ms | 35.435 ms |  4.00 |    0.04 |  6,079 |   94.99 | 256.02 KB |        1.00 |
| SortCheckSequence | .NET Framework 4.7.2 | .NET Framework 4.7.2 | 18.238 ms | 0.2534 ms | 0.3793 ms | 18.860 ms |  2.07 |    0.05 | 11,753 |     184 | 256.02 KB |        1.00 |
| SortCheckUlong    | .NET Framework 4.7.2 | .NET Framework 4.7.2 | 15.098 ms | 0.1862 ms | 0.2610 ms | 15.455 ms |  1.71 |    0.03 | 14,197 |     222 | 256.02 KB |        1.00 |
