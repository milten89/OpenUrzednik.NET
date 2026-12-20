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
| Method   | Job                  | Runtime              | Method           | Mean     | Error       | StdDev    | P95      | Ratio | RatioSD | MB/s  | Size MB | Gen0       | Gen1      | Allocated    | Alloc Ratio |
|--------- |--------------------- |--------------------- |----------------- |---------:|------------:|----------:|---------:|------:|--------:|------:|--------:|-----------:|----------:|-------------:|------------:|
| **Download** | **.NET 10.0**            | **.NET 10.0**            | **Executor**         | **205.1 ms** |   **131.42 ms** |   **7.20 ms** | **212.1 ms** |  **1.00** |    **0.04** | **1,218** |   **249.7** |          **-** |         **-** |    **160.42 KB** |        **1.00** |
| Download | .NET Framework 4.7.2 | .NET Framework 4.7.2 | Executor         | 304.7 ms |   300.63 ms |  16.48 ms | 320.9 ms |  1.49 |    0.08 |   820 |   249.7 |          - |         - |   4542.62 KB |       28.32 |
| Download | .NET11.0             | .NET 11.0            | Executor         | 304.3 ms |   427.79 ms |  23.45 ms | 325.4 ms |  1.49 |    0.11 |   821 |   249.7 |          - |         - |    160.93 KB |        1.00 |
|          |                      |                      |                  |          |             |           |          |       |         |       |         |            |           |              |             |
| **Download** | **.NET 10.0**            | **.NET 10.0**            | **HttpClient16KiB**  | **214.4 ms** |   **425.09 ms** |  **23.30 ms** | **237.3 ms** |  **1.01** |    **0.13** | **1,165** |   **249.7** |          **-** |         **-** |    **159.06 KB** |        **1.00** |
| Download | .NET Framework 4.7.2 | .NET Framework 4.7.2 | HttpClient16KiB  | 837.6 ms | 2,178.41 ms | 119.41 ms | 950.4 ms |  3.94 |    0.60 |   298 |   249.7 | 36000.0000 | 8000.0000 | 226670.75 KB |    1,425.04 |
| Download | .NET11.0             | .NET 11.0            | HttpClient16KiB  | 225.3 ms |    96.61 ms |   5.30 ms | 230.2 ms |  1.06 |    0.10 | 1,108 |   249.7 |          - |         - |    159.18 KB |        1.00 |
|          |                      |                      |                  |          |             |           |          |       |         |       |         |            |           |              |             |
| **Download** | **.NET 10.0**            | **.NET 10.0**            | **HttpClient80KiB**  | **183.9 ms** |    **98.39 ms** |   **5.39 ms** | **187.5 ms** |  **1.00** |    **0.04** | **1,358** |   **249.7** |          **-** |         **-** |    **158.72 KB** |        **1.00** |
| Download | .NET Framework 4.7.2 | .NET Framework 4.7.2 | HttpClient80KiB  | 401.1 ms |   135.20 ms |   7.41 ms | 407.4 ms |  2.18 |    0.07 |   623 |   249.7 | 21000.0000 | 5000.0000 | 134120.99 KB |      845.00 |
| Download | .NET11.0             | .NET 11.0            | HttpClient80KiB  | 170.2 ms |   125.19 ms |   6.86 ms | 174.5 ms |  0.93 |    0.04 | 1,468 |   249.7 |          - |         - |    158.78 KB |        1.00 |
|          |                      |                      |                  |          |             |           |          |       |         |       |         |            |           |              |             |
| **Download** | **.NET 10.0**            | **.NET 10.0**            | **HttpClient256KiB** | **250.3 ms** |   **701.12 ms** |  **38.43 ms** | **281.3 ms** |  **1.02** |    **0.20** |   **998** |   **249.7** |          **-** |         **-** |    **243.12 KB** |        **1.00** |
| Download | .NET Framework 4.7.2 | .NET Framework 4.7.2 | HttpClient256KiB | 287.6 ms | 1,951.03 ms | 106.94 ms | 392.1 ms |  1.17 |    0.41 |   868 |   249.7 |          - |         - |   1782.51 KB |        7.33 |
| Download | .NET11.0             | .NET 11.0            | HttpClient256KiB | 186.3 ms |   140.58 ms |   7.71 ms | 193.8 ms |  0.76 |    0.11 | 1,341 |   249.7 |          - |         - |    158.87 KB |        0.65 |
