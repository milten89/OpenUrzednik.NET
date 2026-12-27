```

BenchmarkDotNet v0.15.8, Windows 11 (10.0.26300.10253)
AMD Ryzen AI 9 HX 370 w/ Radeon 890M 2.00GHz, 1 CPU, 24 logical and 12 physical cores
.NET SDK 11.0.101
  [Host]               : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4
  .NET 10.0            : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4
  .NET Framework 4.7.2 : .NET Framework 4.8 (4.8.10011.0), X64 RyuJIT VectorSize=256

InvocationCount=1  IterationCount=15  LaunchCount=2  
UnrollFactor=1  WarmupCount=10  

```
| Method                  | Job                  | Runtime              | Mean    | Error   | StdDev  | P95     | Ratio | MB/s  | Mhash/s | Size MB | Gen0      | Gen1      | Gen2      | Allocated | Alloc Ratio |
|------------------------ |--------------------- |--------------------- |--------:|--------:|--------:|--------:|------:|------:|--------:|--------:|----------:|----------:|----------:|----------:|------------:|
| StreamIntoDecoder       | .NET 10.0            | .NET 10.0            | 13.57 s | 0.063 s | 0.091 s | 13.76 s |  1.00 | 18.40 |    0.27 |   249.7 |         - |         - |         - |  35.16 MB |        1.00 |
| ExtractToDiskThenDecode | .NET 10.0            | .NET 10.0            | 13.81 s | 0.117 s | 0.156 s | 14.03 s |  1.02 | 18.08 |    0.27 |   249.7 |         - |         - |         - |   3.45 MB |        0.10 |
| DecompressOnly          | .NET 10.0            | .NET 10.0            | 12.40 s | 0.096 s | 0.143 s | 12.62 s |  0.91 | 20.15 |       - |   249.7 |         - |         - |         - |   1.25 MB |        0.04 |
| StreamIntoDecoder       | .NET Framework 4.7.2 | .NET Framework 4.7.2 | 19.29 s | 0.082 s | 0.121 s | 19.51 s |  1.42 | 12.95 |    0.19 |   249.7 | 1000.0000 | 1000.0000 | 1000.0000 |  67.09 MB |        1.91 |
| ExtractToDiskThenDecode | .NET Framework 4.7.2 | .NET Framework 4.7.2 | 19.09 s | 0.118 s | 0.161 s | 19.36 s |  1.41 | 13.08 |    0.19 |   249.7 | 1000.0000 | 1000.0000 | 1000.0000 |  67.67 MB |        1.92 |
| DecompressOnly          | .NET Framework 4.7.2 | .NET Framework 4.7.2 | 16.40 s | 0.059 s | 0.086 s | 16.53 s |  1.21 | 15.23 |       - |   249.7 | 1000.0000 | 1000.0000 | 1000.0000 |  63.26 MB |        1.80 |
