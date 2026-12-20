```

BenchmarkDotNet v0.15.8, Windows 11 (10.0.26300.10251)
AMD Ryzen AI 9 HX 370 w/ Radeon 890M 2.00GHz, 1 CPU, 24 logical and 12 physical cores
.NET SDK 11.0.101
  [Host]               : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4
  .NET 10.0            : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4
  .NET Framework 4.7.2 : .NET Framework 4.8 (4.8.10011.0), X64 RyuJIT VectorSize=256
  .NET11.0             : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

IterationCount=3  LaunchCount=1  WarmupCount=3  

```
| Method | Job                  | Runtime              | Input   | Mean       | Error      | StdDev   | P95        | Ratio | RatioSD | MB/s | Size MB | Allocated | Alloc Ratio |
|------- |--------------------- |--------------------- |-------- |-----------:|-----------:|---------:|-----------:|------:|--------:|-----:|--------:|----------:|------------:|
| **Sha512** | **.NET 10.0**            | **.NET 10.0**            | **Json**    | **1,157.5 ms** | **1,658.2 ms** | **90.89 ms** | **1,242.4 ms** |  **1.00** |    **0.10** |  **435** |   **503.0** |    **1096 B** |        **1.00** |
| Sha512 | .NET Framework 4.7.2 | .NET Framework 4.7.2 | Json    | 1,156.5 ms | 1,679.8 ms | 92.07 ms | 1,247.1 ms |  1.00 |    0.10 |  435 |   503.0 |         - |        0.00 |
| Sha512 | .NET11.0             | .NET 11.0            | Json    | 1,103.8 ms |   779.4 ms | 42.72 ms | 1,146.0 ms |  0.96 |    0.07 |  456 |   503.0 |    1104 B |        1.01 |
|        |                      |                      |         |            |            |          |            |       |         |      |         |           |             |
| **Sha512** | **.NET 10.0**            | **.NET 10.0**            | **Archive** |   **568.6 ms** |   **427.1 ms** | **23.41 ms** |   **587.1 ms** |  **1.00** |    **0.05** |  **439** |   **249.7** |    **1096 B** |        **1.00** |
| Sha512 | .NET Framework 4.7.2 | .NET Framework 4.7.2 | Archive |   547.0 ms |   475.0 ms | 26.04 ms |   572.6 ms |  0.96 |    0.05 |  457 |   249.7 |         - |        0.00 |
| Sha512 | .NET11.0             | .NET 11.0            | Archive |   538.3 ms |   124.4 ms |  6.82 ms |   543.9 ms |  0.95 |    0.04 |  464 |   249.7 |    1104 B |        1.01 |
