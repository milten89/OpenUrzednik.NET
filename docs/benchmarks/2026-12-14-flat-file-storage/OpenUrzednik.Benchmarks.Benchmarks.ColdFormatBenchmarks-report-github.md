```

BenchmarkDotNet v0.15.8, Windows 11 (10.0.26300.10251)
AMD Ryzen AI 9 HX 370 w/ Radeon 890M 2.00GHz, 1 CPU, 24 logical and 12 physical cores
.NET SDK 11.0.101
  [Host]               : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4
  .NET 10.0            : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4
  .NET Framework 4.7.2 : .NET Framework 4.8 (4.8.10011.0), X64 RyuJIT VectorSize=256
  .NET11.0             : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

InvocationCount=1  IterationCount=3  LaunchCount=1  
UnrollFactor=1  WarmupCount=3  

```
| Method  | Job                  | Runtime              | Format   | Mean        | Error      | StdDev    | P95         | Ratio | RatioSD | MB/s  | Mhash/s | Size MB | Gen0       | Gen1      | Gen2      | Allocated | Alloc Ratio |
|-------- |--------------------- |--------------------- |--------- |------------:|-----------:|----------:|------------:|------:|--------:|------:|--------:|--------:|-----------:|----------:|----------:|----------:|------------:|
| **Restore** | **.NET 10.0**            | **.NET 10.0**            | **SevenZip** | **22,430.7 ms** | **4,614.1 ms** | **252.92 ms** | **22,632.1 ms** |  **1.00** |    **0.01** | **11.13** |    **0.16** |   **249.7** |          **-** |         **-** |         **-** |  **20.65 MB** |        **1.00** |
| Restore | .NET Framework 4.7.2 | .NET Framework 4.7.2 | SevenZip | 35,217.6 ms | 6,966.8 ms | 381.87 ms | 35,568.4 ms |  1.57 |    0.02 |  7.09 |    0.11 |   249.7 |  3000.0000 | 2000.0000 | 1000.0000 |  75.06 MB |        3.63 |
| Restore | .NET11.0             | .NET 11.0            | SevenZip | 23,362.0 ms | 3,599.2 ms | 197.28 ms | 23,532.2 ms |  1.04 |    0.01 | 10.69 |    0.16 |   249.7 |          - |         - |         - |   4.46 MB |        0.22 |
|         |                      |                      |          |             |            |           |             |       |         |       |         |         |            |           |           |           |             |
| **Restore** | **.NET 10.0**            | **.NET 10.0**            | **Binary**   |    **548.3 ms** |   **607.3 ms** |  **33.29 ms** |    **579.3 ms** |  **1.00** |    **0.07** |   **433** |    **6.74** |   **237.3** |          **-** |         **-** |         **-** |   **1.21 MB** |        **1.00** |
| Restore | .NET Framework 4.7.2 | .NET Framework 4.7.2 | Binary   |    839.5 ms | 1,295.5 ms |  71.01 ms |    895.0 ms |  1.53 |    0.14 |   283 |    4.41 |   237.3 |          - |         - |         - |   3.18 MB |        2.62 |
| Restore | .NET11.0             | .NET 11.0            | Binary   |    547.7 ms |   960.7 ms |  52.66 ms |    589.7 ms |  1.00 |    0.10 |   433 |    6.75 |   237.3 |          - |         - |         - |   1.21 MB |        1.00 |
|         |                      |                      |          |             |            |           |             |       |         |       |         |         |            |           |           |           |             |
| **Restore** | **.NET 10.0**            | **.NET 10.0**            | **Gzip**     |  **1,325.1 ms** |   **769.9 ms** |  **42.20 ms** |  **1,357.5 ms** |  **1.00** |    **0.04** |   **179** |    **2.79** |   **236.9** |          **-** |         **-** |         **-** |   **1.69 MB** |        **1.00** |
| Restore | .NET Framework 4.7.2 | .NET Framework 4.7.2 | Gzip     |  3,097.9 ms | 7,090.7 ms | 388.66 ms |  3,480.0 ms |  2.34 |    0.26 | 76.49 |    1.19 |   236.9 | 42000.0000 | 1000.0000 |         - | 254.13 MB |      150.23 |
| Restore | .NET11.0             | .NET 11.0            | Gzip     |  1,322.4 ms |   751.7 ms |  41.21 ms |  1,357.7 ms |  1.00 |    0.04 |   179 |    2.80 |   236.9 |          - |         - |         - |   2.02 MB |        1.20 |
|         |                      |                      |          |             |            |           |             |       |         |       |         |         |            |           |           |           |             |
| **Restore** | **.NET 10.0**            | **.NET 10.0**            | **Brotli**   |    **570.5 ms** |   **106.4 ms** |   **5.83 ms** |    **576.2 ms** |  **1.00** |    **0.01** |   **415** |    **6.48** |   **237.0** |          **-** |         **-** |         **-** |   **1.82 MB** |        **1.00** |
| Restore | .NET Framework 4.7.2 | .NET Framework 4.7.2 | Brotli   |          NA |         NA |        NA |          NA |     ? |       ? |     - |       - |   237.0 |         NA |        NA |        NA |        NA |           ? |
| Restore | .NET11.0             | .NET 11.0            | Brotli   |    619.2 ms |   647.2 ms |  35.48 ms |    640.3 ms |  1.09 |    0.05 |   383 |    5.97 |   237.0 |          - |         - |         - |   2.64 MB |        1.45 |

Benchmarks with issues:
  ColdFormatBenchmarks.Restore: .NET Framework 4.7.2(Runtime=.NET Framework 4.7.2, Toolchain=net472, InvocationCount=1, IterationCount=3, LaunchCount=1, UnrollFactor=1, WarmupCount=3) [Format=Brotli]
