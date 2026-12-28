```

BenchmarkDotNet v0.15.8, Windows 11 (10.0.26300.10253)
AMD Ryzen AI 9 HX 370 w/ Radeon 890M 2.00GHz, 1 CPU, 24 logical and 12 physical cores
.NET SDK 11.0.101
  [Host]   : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4
  ShortRun : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4

Job=ShortRun  IterationCount=3  LaunchCount=1  
WarmupCount=3  

```
| Method   | FileBuffer | Mean     | Error     | StdDev   | P95      | MB/s  | Mhash/s | Size MB | Gen0     | Gen1     | Gen2     | Allocated |
|--------- |----------- |---------:|----------:|---------:|---------:|------:|--------:|--------:|---------:|---------:|---------:|----------:|
| **Validate** | **1**          | **61.88 ms** |  **9.654 ms** | **0.529 ms** | **62.40 ms** | **3,842** |   **59.77** |   **237.7** | **500.0000** | **500.0000** | **500.0000** |   **2.14 MB** |
| **Validate** | **81920**      | **63.58 ms** | **41.134 ms** | **2.255 ms** | **64.97 ms** | **3,739** |   **58.17** |   **237.7** | **444.4444** | **444.4444** | **444.4444** |   **2.22 MB** |
