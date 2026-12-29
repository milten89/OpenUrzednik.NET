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
| SortCheckScanner  | .NET 10.0            | .NET 10.0            |  5.742 ms | 0.1271 ms | 0.1823 ms |  6.129 ms |  1.00 |    0.04 | 37,328 |     583 | 256.11 KB |        1.00 |
| SortCheckSequence | .NET 10.0            | .NET 10.0            |  8.701 ms | 0.2571 ms | 0.3604 ms |  9.377 ms |  1.52 |    0.08 | 24,634 |     385 | 256.07 KB |        1.00 |
| SortCheckUlong    | .NET 10.0            | .NET 10.0            |  5.370 ms | 0.1502 ms | 0.2202 ms |  5.805 ms |  0.94 |    0.05 | 39,918 |     624 | 256.07 KB |        1.00 |
| SortCheckVector   | .NET 10.0            | .NET 10.0            |  5.531 ms | 0.1462 ms | 0.2096 ms |  5.970 ms |  0.96 |    0.05 | 38,756 |     606 | 256.07 KB |        1.00 |
| SortCheckScanner  | .NET Framework 4.7.2 | .NET Framework 4.7.2 | 27.253 ms | 0.6428 ms | 0.9218 ms | 29.202 ms |  4.75 |    0.21 |  7,865 |     123 | 256.02 KB |        1.00 |
| SortCheckSequence | .NET Framework 4.7.2 | .NET Framework 4.7.2 | 19.590 ms | 0.3224 ms | 0.4519 ms | 20.534 ms |  3.41 |    0.13 | 10,942 |     171 | 256.02 KB |        1.00 |
| SortCheckUlong    | .NET Framework 4.7.2 | .NET Framework 4.7.2 | 15.656 ms | 0.3032 ms | 0.4539 ms | 16.522 ms |  2.73 |    0.11 | 13,692 |     214 | 256.02 KB |        1.00 |
