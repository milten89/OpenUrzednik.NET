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
| Method   | Job                  | Runtime              | FileBuffer | Mean     | Error     | StdDev   | P95      | Ratio | RatioSD | MB/s | Mhash/s | Size MB | Allocated | Alloc Ratio |
|--------- |--------------------- |--------------------- |----------- |---------:|----------:|---------:|---------:|------:|--------:|-----:|--------:|--------:|----------:|------------:|
| **Validate** | **.NET 10.0**            | **.NET 10.0**            | **1**          | **256.2 ms** |  **77.18 ms** |  **4.23 ms** | **260.3 ms** |  **1.00** |    **0.02** |  **926** |   **14.44** |   **237.3** |   **1.13 MB** |        **1.00** |
| Validate | .NET Framework 4.7.2 | .NET Framework 4.7.2 | 1          | 312.2 ms |  39.26 ms |  2.15 ms | 313.9 ms |  1.22 |    0.02 |  760 |   11.85 |   237.3 |   1.73 MB |        1.53 |
| Validate | .NET11.0             | .NET 11.0            | 1          | 258.4 ms |  73.06 ms |  4.00 ms | 262.0 ms |  1.01 |    0.02 |  918 |   14.32 |   237.3 |   1.13 MB |        1.00 |
|          |                      |                      |            |          |           |          |          |       |         |      |         |         |           |             |
| **Validate** | **.NET 10.0**            | **.NET 10.0**            | **81920**      | **275.6 ms** | **153.39 ms** |  **8.41 ms** | **283.3 ms** |  **1.00** |    **0.04** |  **861** |   **13.42** |   **237.3** |   **1.21 MB** |        **1.00** |
| Validate | .NET Framework 4.7.2 | .NET Framework 4.7.2 | 81920      | 353.3 ms | 520.43 ms | 28.53 ms | 370.9 ms |  1.28 |    0.10 |  672 |   10.47 |   237.3 |   1.82 MB |        1.50 |
| Validate | .NET11.0             | .NET 11.0            | 81920      | 250.7 ms |  82.11 ms |  4.50 ms | 255.1 ms |  0.91 |    0.03 |  946 |   14.75 |   237.3 |   1.21 MB |        1.00 |
