```

BenchmarkDotNet v0.15.8, Windows 11 (10.0.26300.10253)
AMD Ryzen AI 9 HX 370 w/ Radeon 890M 2.00GHz, 1 CPU, 24 logical and 12 physical cores
.NET SDK 11.0.101
  [Host]   : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4
  ShortRun : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4

Job=ShortRun  IterationCount=3  LaunchCount=1  
WarmupCount=3  

```
| Method   | FileBuffer | Mean     | Error      | StdDev   | P95      | MB/s  | Mhash/s | Size MB | Allocated |
|--------- |----------- |---------:|-----------:|---------:|---------:|------:|--------:|--------:|----------:|
| **Validate** | **1**          | **232.0 ms** | **1,353.8 ms** | **74.21 ms** | **305.0 ms** | **1,023** |   **15.94** |   **237.3** |   **1.13 MB** |
| **Validate** | **81920**      | **250.3 ms** |   **468.7 ms** | **25.69 ms** | **266.5 ms** |   **948** |   **14.77** |   **237.3** |   **1.21 MB** |
