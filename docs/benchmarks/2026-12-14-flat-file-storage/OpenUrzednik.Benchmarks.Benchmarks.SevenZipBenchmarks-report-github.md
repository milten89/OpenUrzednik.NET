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
| Method                  | Job                  | Runtime              | Mean    | Error    | StdDev  | P95     | Ratio | RatioSD | MB/s  | Mhash/s | Size MB | Gen0      | Gen1      | Gen2      | Allocated | Alloc Ratio |
|------------------------ |--------------------- |--------------------- |--------:|---------:|--------:|--------:|------:|--------:|------:|--------:|--------:|----------:|----------:|----------:|----------:|------------:|
| StreamIntoDecoder       | .NET 10.0            | .NET 10.0            | 22.35 s |  4.554 s | 0.250 s | 22.57 s |  1.00 |    0.01 | 11.17 |    0.17 |   249.7 |         - |         - |         - |  20.64 MB |        1.00 |
| ExtractToDiskThenDecode | .NET 10.0            | .NET 10.0            | 20.15 s | 33.779 s | 1.852 s | 21.29 s |  0.90 |    0.07 | 12.39 |    0.18 |   249.7 |         - |         - |         - |   5.45 MB |        0.26 |
| DecompressOnly          | .NET 10.0            | .NET 10.0            | 19.61 s |  4.733 s | 0.259 s | 19.78 s |  0.88 |    0.01 | 12.74 |       - |   249.7 |         - |         - |         - |   1.25 MB |        0.06 |
| StreamIntoDecoder       | .NET Framework 4.7.2 | .NET Framework 4.7.2 | 35.20 s |  7.773 s | 0.426 s | 35.62 s |  1.58 |    0.02 |  7.09 |    0.11 |   249.7 | 2000.0000 | 1000.0000 | 1000.0000 |  73.45 MB |        3.56 |
| ExtractToDiskThenDecode | .NET Framework 4.7.2 | .NET Framework 4.7.2 | 35.46 s | 13.026 s | 0.714 s | 36.16 s |  1.59 |    0.03 |  7.04 |    0.10 |   249.7 | 3000.0000 | 2000.0000 | 1000.0000 |  76.23 MB |        3.69 |
| DecompressOnly          | .NET Framework 4.7.2 | .NET Framework 4.7.2 | 28.65 s |  7.155 s | 0.392 s | 29.02 s |  1.28 |    0.02 |  8.72 |       - |   249.7 | 1000.0000 | 1000.0000 | 1000.0000 |  63.26 MB |        3.06 |
| StreamIntoDecoder       | .NET11.0             | .NET 11.0            | 24.04 s |  7.302 s | 0.400 s | 24.43 s |  1.08 |    0.02 | 10.39 |    0.15 |   249.7 |         - |         - |         - |  40.39 MB |        1.96 |
| ExtractToDiskThenDecode | .NET11.0             | .NET 11.0            | 23.63 s |  6.599 s | 0.362 s | 23.95 s |  1.06 |    0.02 | 10.57 |    0.16 |   249.7 |         - |         - |         - |   5.45 MB |        0.26 |
| DecompressOnly          | .NET11.0             | .NET 11.0            | 18.75 s | 38.181 s | 2.093 s | 20.06 s |  0.84 |    0.08 | 13.32 |       - |   249.7 |         - |         - |         - |   1.25 MB |        0.06 |
