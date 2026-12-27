```

BenchmarkDotNet v0.15.8, Windows 11 (10.0.26300.10253)
AMD Ryzen AI 9 HX 370 w/ Radeon 890M 2.00GHz, 1 CPU, 24 logical and 12 physical cores
.NET SDK 11.0.101
  [Host]               : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4
  .NET 10.0            : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4
  .NET Framework 4.7.2 : .NET Framework 4.8 (4.8.10011.0), X64 RyuJIT VectorSize=256

IterationCount=15  LaunchCount=2  WarmupCount=10  

```
| Method                | Job                  | Runtime              | Mean      | Error     | StdDev    | Median    | P95       | Ratio | RatioSD | Gen0      | Allocated  | Alloc Ratio |
|---------------------- |--------------------- |--------------------- |----------:|----------:|----------:|----------:|----------:|------:|--------:|----------:|-----------:|------------:|
| Baseline              | .NET 10.0            | .NET 10.0            |  2.809 ms | 0.0338 ms | 0.0506 ms |  2.822 ms |  2.873 ms |  1.00 |    0.03 |  476.5625 |  3999544 B |       1.000 |
| TryHashDataNibbleHex  | .NET 10.0            | .NET 10.0            |  3.097 ms | 0.4854 ms | 0.7265 ms |  2.490 ms |  4.176 ms |  1.10 |    0.26 |         - |          - |       0.000 |
| TryHashDataTableHex   | .NET 10.0            | .NET 10.0            |  2.379 ms | 0.0169 ms | 0.0247 ms |  2.378 ms |  2.414 ms |  0.85 |    0.02 |         - |          - |       0.000 |
| TryHashDataSimdHex    | .NET 10.0            | .NET 10.0            |  2.375 ms | 0.0044 ms | 0.0064 ms |  2.376 ms |  2.384 ms |  0.85 |    0.02 |         - |          - |       0.000 |
| TryHashDataBclHex     | .NET 10.0            | .NET 10.0            |  2.311 ms | 0.0088 ms | 0.0131 ms |  2.315 ms |  2.326 ms |  0.82 |    0.02 |         - |          - |       0.000 |
| IncrementalHashReused | .NET 10.0            | .NET 10.0            |  2.031 ms | 0.0219 ms | 0.0314 ms |  2.036 ms |  2.068 ms |  0.72 |    0.02 |         - |      137 B |       0.000 |
| Sha512CreateReused    | .NET 10.0            | .NET 10.0            |  2.265 ms | 0.0152 ms | 0.0223 ms |  2.270 ms |  2.297 ms |  0.81 |    0.02 |  101.5625 |   880384 B |       0.220 |
| FusedManagedScalar    | .NET 10.0            | .NET 10.0            |  2.064 ms | 0.0061 ms | 0.0092 ms |  2.062 ms |  2.078 ms |  0.74 |    0.01 |         - |          - |       0.000 |
| Package               | .NET 10.0            | .NET 10.0            |  2.069 ms | 0.0597 ms | 0.0817 ms |  2.067 ms |  2.156 ms |  0.74 |    0.03 |         - |          - |       0.000 |
| Baseline              | .NET Framework 4.7.2 | .NET Framework 4.7.2 | 12.870 ms | 0.0867 ms | 0.1271 ms | 12.843 ms | 13.072 ms |  4.58 |    0.09 | 1625.0000 | 10230019 B |       2.558 |
| IncrementalHashReused | .NET Framework 4.7.2 | .NET Framework 4.7.2 |  5.969 ms | 0.0132 ms | 0.0189 ms |  5.971 ms |  5.996 ms |  2.13 |    0.04 |  187.5000 |  1203921 B |       0.301 |
| Sha512CreateReused    | .NET Framework 4.7.2 | .NET Framework 4.7.2 |  5.890 ms | 0.0568 ms | 0.0832 ms |  5.926 ms |  6.020 ms |  2.10 |    0.05 |  390.6250 |  2488486 B |       0.622 |
| Sha512ManagedReused   | .NET Framework 4.7.2 | .NET Framework 4.7.2 |  5.873 ms | 0.0603 ms | 0.0903 ms |  5.862 ms |  6.009 ms |  2.09 |    0.05 |  390.6250 |  2487847 B |       0.622 |
| Sha512CngReused       | .NET Framework 4.7.2 | .NET Framework 4.7.2 |  5.514 ms | 0.0196 ms | 0.0288 ms |  5.512 ms |  5.559 ms |  1.96 |    0.04 |  320.3125 |  2046495 B |       0.512 |
| Sha512CspReused       | .NET Framework 4.7.2 | .NET Framework 4.7.2 |  5.845 ms | 0.0178 ms | 0.0255 ms |  5.840 ms |  5.885 ms |  2.08 |    0.04 |  171.8750 |  1083538 B |       0.271 |
| FusedManagedScalar    | .NET Framework 4.7.2 | .NET Framework 4.7.2 |  2.452 ms | 0.0054 ms | 0.0079 ms |  2.452 ms |  2.464 ms |  0.87 |    0.02 |         - |          - |       0.000 |
| Package               | .NET Framework 4.7.2 | .NET Framework 4.7.2 |  2.486 ms | 0.0088 ms | 0.0131 ms |  2.481 ms |  2.515 ms |  0.89 |    0.02 |         - |          - |       0.000 |
