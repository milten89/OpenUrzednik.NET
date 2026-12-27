```

BenchmarkDotNet v0.15.8, Windows 11 (10.0.26300.10253)
AMD Ryzen AI 9 HX 370 w/ Radeon 890M 2.00GHz, 1 CPU, 24 logical and 12 physical cores
.NET SDK 11.0.101
  [Host]    : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4
  MediumRun : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4

Job=MediumRun  InvocationCount=1  IterationCount=15  
LaunchCount=2  UnrollFactor=1  WarmupCount=10  

```
| Method  | Format   | Mean        | Error       | StdDev      | Median      | P95         | MB/s  | Mhash/s | Size MB | Allocated |
|-------- |--------- |------------:|------------:|------------:|------------:|------------:|------:|--------:|--------:|----------:|
| **Restore** | **SevenZip** | **14,245.9 ms** |   **394.67 ms** |   **578.50 ms** | **14,011.5 ms** | **15,282.5 ms** | **17.53** |    **0.26** |   **249.7** |   **4.63 MB** |
| **Restore** | **Binary**   |    **443.5 ms** |    **21.26 ms** |    **28.38 ms** |    **435.8 ms** |    **488.0 ms** |   **535** |    **8.34** |   **237.3** |   **2.14 MB** |
| **Restore** | **Gzip**     |  **1,887.6 ms** | **1,081.24 ms** | **1,550.68 ms** |  **1,301.2 ms** |  **5,683.8 ms** |   **126** |    **1.96** |   **236.9** |   **2.61 MB** |
| **Restore** | **Brotli**   |    **489.3 ms** |    **22.34 ms** |    **32.75 ms** |    **475.3 ms** |    **545.3 ms** |   **484** |    **7.56** |   **237.0** |   **2.61 MB** |
