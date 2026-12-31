```

BenchmarkDotNet v0.15.8, Windows 11 (10.0.26300.10253)
AMD Ryzen AI 9 HX 370 w/ Radeon 890M 2.00GHz, 1 CPU, 24 logical and 12 physical cores
.NET SDK 11.0.101
  [Host]    : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4
  .NET 10.0 : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4

Job=.NET 10.0  Runtime=.NET 10.0  Toolchain=net10.0  
IterationCount=15  LaunchCount=2  WarmupCount=10  

```
| Method                | Mean      | Error     | StdDev    | P95       | Allocated |
|---------------------- |----------:|----------:|----------:|----------:|----------:|
| CheckListed           |  3.888 ms | 0.1252 ms | 0.1836 ms |  4.238 ms |   1.09 KB |
| CheckMissAtMaskedBank | 92.858 ms | 1.2857 ms | 1.8439 ms | 96.157 ms |   15.1 KB |
| CheckVirtualHit       |  7.814 ms | 0.2493 ms | 0.3575 ms |  8.618 ms |    1.7 KB |
| CheckMany             |  2.268 ms | 0.0880 ms | 0.1290 ms |  2.413 ms |   2.56 KB |
