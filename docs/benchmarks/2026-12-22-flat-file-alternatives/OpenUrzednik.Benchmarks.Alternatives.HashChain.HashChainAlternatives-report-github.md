```

BenchmarkDotNet v0.15.8, Windows 11 (10.0.26300.10253)
AMD Ryzen AI 9 HX 370 w/ Radeon 890M 2.00GHz, 1 CPU, 24 logical and 12 physical cores
.NET SDK 11.0.101
  [Host]               : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4
  .NET 10.0            : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4
  .NET 8.0             : .NET 8.0.34 (8.0.34, 8.0.3426.52217), X64 RyuJIT x86-64-v4
  .NET Framework 4.7.2 : .NET Framework 4.8 (4.8.10011.0), X64 RyuJIT VectorSize=256
  .NET11.0             : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

IterationCount=15  LaunchCount=2  WarmupCount=10  

```
| Method                | Job                  | Runtime              | Mean      | Error     | StdDev    | Median    | P95       | Ratio | RatioSD | Gen0      | Allocated  | Alloc Ratio |
|---------------------- |--------------------- |--------------------- |----------:|----------:|----------:|----------:|----------:|------:|--------:|----------:|-----------:|------------:|
| Baseline              | .NET 10.0            | .NET 10.0            |  2.575 ms | 0.0679 ms | 0.0974 ms |  2.537 ms |  2.769 ms |  1.00 |    0.05 |  476.5625 |  3999544 B |       1.000 |
| TryHashDataNibbleHex  | .NET 10.0            | .NET 10.0            |  2.307 ms | 0.0545 ms | 0.0746 ms |  2.282 ms |  2.480 ms |  0.90 |    0.04 |         - |          - |       0.000 |
| TryHashDataTableHex   | .NET 10.0            | .NET 10.0            |  2.103 ms | 0.0216 ms | 0.0296 ms |  2.094 ms |  2.163 ms |  0.82 |    0.03 |         - |          - |       0.000 |
| TryHashDataSimdHex    | .NET 10.0            | .NET 10.0            |  2.122 ms | 0.0522 ms | 0.0766 ms |  2.093 ms |  2.281 ms |  0.82 |    0.04 |         - |          - |       0.000 |
| TryHashDataBclHex     | .NET 10.0            | .NET 10.0            |  2.082 ms | 0.0540 ms | 0.0758 ms |  2.051 ms |  2.261 ms |  0.81 |    0.04 |         - |          - |       0.000 |
| IncrementalHashReused | .NET 10.0            | .NET 10.0            |  1.794 ms | 0.0374 ms | 0.0525 ms |  1.785 ms |  1.886 ms |  0.70 |    0.03 |         - |      136 B |       0.000 |
| Sha512CreateReused    | .NET 10.0            | .NET 10.0            |  2.030 ms | 0.0223 ms | 0.0298 ms |  2.026 ms |  2.074 ms |  0.79 |    0.03 |  101.5625 |   880384 B |       0.220 |
| FusedManagedScalar    | .NET 10.0            | .NET 10.0            |  1.815 ms | 0.0240 ms | 0.0344 ms |  1.803 ms |  1.887 ms |  0.71 |    0.03 |         - |          - |       0.000 |
| Baseline              | .NET 8.0             | .NET 8.0             |  2.652 ms | 0.0547 ms | 0.0767 ms |  2.632 ms |  2.803 ms |  1.03 |    0.05 |  476.5625 |  3999544 B |       1.000 |
| TryHashDataNibbleHex  | .NET 8.0             | .NET 8.0             |  2.222 ms | 0.0468 ms | 0.0656 ms |  2.201 ms |  2.363 ms |  0.86 |    0.04 |         - |          - |       0.000 |
| TryHashDataTableHex   | .NET 8.0             | .NET 8.0             |  2.191 ms | 0.0723 ms | 0.1013 ms |  2.151 ms |  2.396 ms |  0.85 |    0.05 |         - |          - |       0.000 |
| TryHashDataSimdHex    | .NET 8.0             | .NET 8.0             |  2.060 ms | 0.0265 ms | 0.0353 ms |  2.052 ms |  2.128 ms |  0.80 |    0.03 |         - |          - |       0.000 |
| IncrementalHashReused | .NET 8.0             | .NET 8.0             |  1.768 ms | 0.0355 ms | 0.0486 ms |  1.758 ms |  1.864 ms |  0.69 |    0.03 |         - |      128 B |       0.000 |
| Sha512CreateReused    | .NET 8.0             | .NET 8.0             |  2.012 ms | 0.0628 ms | 0.0901 ms |  1.975 ms |  2.193 ms |  0.78 |    0.04 |  101.5625 |   880374 B |       0.220 |
| FusedManagedScalar    | .NET 8.0             | .NET 8.0             |  1.859 ms | 0.0346 ms | 0.0485 ms |  1.838 ms |  1.959 ms |  0.72 |    0.03 |         - |          - |       0.000 |
| Baseline              | .NET Framework 4.7.2 | .NET Framework 4.7.2 | 11.454 ms | 0.3705 ms | 0.5545 ms | 11.128 ms | 12.384 ms |  4.45 |    0.27 | 1625.0000 | 10230019 B |       2.558 |
| IncrementalHashReused | .NET Framework 4.7.2 | .NET Framework 4.7.2 |  5.447 ms | 0.1392 ms | 0.1951 ms |  5.371 ms |  5.886 ms |  2.12 |    0.11 |  187.5000 |  1203921 B |       0.301 |
| Sha512CreateReused    | .NET Framework 4.7.2 | .NET Framework 4.7.2 |  4.941 ms | 0.0935 ms | 0.1280 ms |  4.897 ms |  5.177 ms |  1.92 |    0.08 |  390.6250 |  2488486 B |       0.622 |
| Sha512ManagedReused   | .NET Framework 4.7.2 | .NET Framework 4.7.2 |  4.993 ms | 0.1397 ms | 0.2004 ms |  4.910 ms |  5.417 ms |  1.94 |    0.10 |  390.6250 |  2487847 B |       0.622 |
| Sha512CngReused       | .NET Framework 4.7.2 | .NET Framework 4.7.2 |  4.613 ms | 0.0394 ms | 0.0526 ms |  4.605 ms |  4.701 ms |  1.79 |    0.07 |  320.3125 |  2046495 B |       0.512 |
| Sha512CspReused       | .NET Framework 4.7.2 | .NET Framework 4.7.2 |  5.321 ms | 0.0820 ms | 0.1095 ms |  5.289 ms |  5.532 ms |  2.07 |    0.09 |  171.8750 |  1083538 B |       0.271 |
| FusedManagedScalar    | .NET Framework 4.7.2 | .NET Framework 4.7.2 |  2.165 ms | 0.0148 ms | 0.0197 ms |  2.164 ms |  2.191 ms |  0.84 |    0.03 |         - |          - |       0.000 |
| Baseline              | .NET11.0             | .NET 11.0            |  2.429 ms | 0.0227 ms | 0.0303 ms |  2.423 ms |  2.476 ms |  0.94 |    0.04 |  476.5625 |  3999544 B |       1.000 |
| TryHashDataNibbleHex  | .NET11.0             | .NET 11.0            |  2.276 ms | 0.0599 ms | 0.0840 ms |  2.241 ms |  2.461 ms |  0.89 |    0.05 |         - |          - |       0.000 |
| TryHashDataTableHex   | .NET11.0             | .NET 11.0            |  2.148 ms | 0.0579 ms | 0.0830 ms |  2.120 ms |  2.347 ms |  0.84 |    0.04 |         - |          - |       0.000 |
| TryHashDataSimdHex    | .NET11.0             | .NET 11.0            |  2.054 ms | 0.0184 ms | 0.0251 ms |  2.046 ms |  2.100 ms |  0.80 |    0.03 |         - |          - |       0.000 |
| TryHashDataBclHex     | .NET11.0             | .NET 11.0            |  2.117 ms | 0.0594 ms | 0.0852 ms |  2.092 ms |  2.321 ms |  0.82 |    0.04 |         - |          - |       0.000 |
| IncrementalHashReused | .NET11.0             | .NET 11.0            |  1.792 ms | 0.0222 ms | 0.0303 ms |  1.780 ms |  1.860 ms |  0.70 |    0.03 |         - |      136 B |       0.000 |
| Sha512CreateReused    | .NET11.0             | .NET 11.0            |  1.993 ms | 0.0280 ms | 0.0393 ms |  1.982 ms |  2.060 ms |  0.77 |    0.03 |  101.5625 |   880384 B |       0.220 |
| FusedManagedScalar    | .NET11.0             | .NET 11.0            |  1.819 ms | 0.0207 ms | 0.0284 ms |  1.809 ms |  1.858 ms |  0.71 |    0.03 |         - |          - |       0.000 |
