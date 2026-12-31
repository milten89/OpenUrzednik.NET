```

BenchmarkDotNet v0.15.8, Windows 11 (10.0.26300.10253)
AMD Ryzen AI 9 HX 370 w/ Radeon 890M 2.00GHz, 1 CPU, 24 logical and 12 physical cores
.NET SDK 11.0.101
  [Host]    : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4
  .NET 10.0 : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4

Job=.NET 10.0  Runtime=.NET 10.0  Toolchain=net10.0  
InvocationCount=1  IterationCount=15  LaunchCount=2  
UnrollFactor=1  WarmupCount=10  

```
| Method  | Profile  | Mean    | Error   | StdDev  | P95     | Allocated |
|-------- |--------- |--------:|--------:|--------:|--------:|----------:|
| **Prepare** | **Balanced** | **12.45 s** | **0.145 s** | **0.217 s** | **12.80 s** |  **40.03 MB** |
| **Prepare** | **Memory**   | **12.61 s** | **0.161 s** | **0.236 s** | **13.04 s** |  **15.53 MB** |
| **Prepare** | **Speed**    | **12.07 s** | **0.114 s** | **0.170 s** | **12.34 s** |  **79.98 MB** |
