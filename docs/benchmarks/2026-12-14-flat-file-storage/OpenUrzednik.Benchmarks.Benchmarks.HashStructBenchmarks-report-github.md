```

BenchmarkDotNet v0.15.8, Windows 11 (10.0.26300.10251)
AMD Ryzen AI 9 HX 370 w/ Radeon 890M 2.00GHz, 1 CPU, 24 logical and 12 physical cores
.NET SDK 11.0.101
  [Host]               : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4
  .NET 10.0            : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4
  .NET Framework 4.7.2 : .NET Framework 4.8 (4.8.10011.0), X64 RyuJIT VectorSize=256
  .NET Framework 4.8   : .NET Framework 4.8 (4.8.10011.0), X64 RyuJIT VectorSize=256
  .NET Framework 4.8.1 : .NET Framework 4.8 (4.8.10011.0), X64 RyuJIT VectorSize=256
  .NET11.0             : .NET 11.0.1 (11.0.1, 11.0.126.57004), X64 RyuJIT x86-64-v4

IterationCount=15  LaunchCount=2  WarmupCount=10  

```
| Method             | Job                  | Runtime              | Mean      | Error     | StdDev    | Median    | Ratio | RatioSD | Allocated | Alloc Ratio |
|------------------- |--------------------- |--------------------- |----------:|----------:|----------:|----------:|------:|--------:|----------:|------------:|
| EqualsSame         | .NET 10.0            | .NET 10.0            |  1.561 ns | 0.1040 ns | 0.1424 ns |  1.525 ns |  1.01 |    0.12 |         - |          NA |
| EqualsSame         | .NET Framework 4.7.2 | .NET Framework 4.7.2 |  2.832 ns | 0.0984 ns | 0.1472 ns |  2.848 ns |  1.83 |    0.18 |         - |          NA |
| EqualsSame         | .NET Framework 4.8   | .NET Framework 4.8   |  3.081 ns | 0.4652 ns | 0.6963 ns |  2.694 ns |  1.99 |    0.47 |         - |          NA |
| EqualsSame         | .NET Framework 4.8.1 | .NET Framework 4.8.1 |  4.126 ns | 0.1819 ns | 0.2722 ns |  4.064 ns |  2.66 |    0.28 |         - |          NA |
| EqualsSame         | .NET11.0             | .NET 11.0            |  2.383 ns | 0.1754 ns | 0.2625 ns |  2.307 ns |  1.54 |    0.21 |         - |          NA |
|                    |                      |                      |           |           |           |           |       |         |           |             |
| CompareToSame      | .NET 10.0            | .NET 10.0            |  1.735 ns | 0.0632 ns | 0.0926 ns |  1.730 ns |  1.00 |    0.07 |         - |          NA |
| CompareToSame      | .NET Framework 4.7.2 | .NET Framework 4.7.2 |  2.973 ns | 0.1459 ns | 0.2138 ns |  2.932 ns |  1.72 |    0.15 |         - |          NA |
| CompareToSame      | .NET Framework 4.8   | .NET Framework 4.8   |  4.518 ns | 0.4334 ns | 0.6486 ns |  4.455 ns |  2.61 |    0.39 |         - |          NA |
| CompareToSame      | .NET Framework 4.8.1 | .NET Framework 4.8.1 |  4.557 ns | 0.4606 ns | 0.6752 ns |  4.427 ns |  2.63 |    0.41 |         - |          NA |
| CompareToSame      | .NET11.0             | .NET 11.0            |  2.586 ns | 0.1198 ns | 0.1757 ns |  2.526 ns |  1.49 |    0.12 |         - |          NA |
|                    |                      |                      |           |           |           |           |       |         |           |             |
| CompareToNeighbour | .NET 10.0            | .NET 10.0            |  1.065 ns | 0.0527 ns | 0.0773 ns |  1.071 ns |  1.00 |    0.10 |         - |          NA |
| CompareToNeighbour | .NET Framework 4.7.2 | .NET Framework 4.7.2 |  1.639 ns | 0.1052 ns | 0.1575 ns |  1.656 ns |  1.55 |    0.18 |         - |          NA |
| CompareToNeighbour | .NET Framework 4.8   | .NET Framework 4.8   |  2.449 ns | 0.2490 ns | 0.3727 ns |  2.342 ns |  2.31 |    0.38 |         - |          NA |
| CompareToNeighbour | .NET Framework 4.8.1 | .NET Framework 4.8.1 |  2.482 ns | 0.2410 ns | 0.3608 ns |  2.398 ns |  2.34 |    0.37 |         - |          NA |
| CompareToNeighbour | .NET11.0             | .NET 11.0            |  1.594 ns | 0.1175 ns | 0.1759 ns |  1.572 ns |  1.50 |    0.19 |         - |          NA |
|                    |                      |                      |           |           |           |           |       |         |           |             |
| Prefix             | .NET 10.0            | .NET 10.0            |  4.043 ns | 0.1750 ns | 0.2620 ns |  3.990 ns |  1.00 |    0.09 |         - |          NA |
| Prefix             | .NET Framework 4.7.2 | .NET Framework 4.7.2 | 17.892 ns | 1.0361 ns | 1.4860 ns | 17.846 ns |  4.44 |    0.45 |         - |          NA |
| Prefix             | .NET Framework 4.8   | .NET Framework 4.8   | 27.240 ns | 2.5491 ns | 3.8153 ns | 27.112 ns |  6.76 |    1.02 |         - |          NA |
| Prefix             | .NET Framework 4.8.1 | .NET Framework 4.8.1 | 25.026 ns | 2.1795 ns | 3.1947 ns | 23.739 ns |  6.21 |    0.87 |         - |          NA |
| Prefix             | .NET11.0             | .NET 11.0            |  4.964 ns | 0.3544 ns | 0.5305 ns |  4.916 ns |  1.23 |    0.15 |         - |          NA |
|                    |                      |                      |           |           |           |           |       |         |           |             |
| FromBytes          | .NET 10.0            | .NET 10.0            |  1.153 ns | 0.0445 ns | 0.0666 ns |  1.152 ns |  1.00 |    0.08 |         - |          NA |
| FromBytes          | .NET Framework 4.7.2 | .NET Framework 4.7.2 | 21.538 ns | 0.3694 ns | 0.5056 ns | 21.376 ns | 18.74 |    1.14 |         - |          NA |
| FromBytes          | .NET Framework 4.8   | .NET Framework 4.8   | 36.274 ns | 2.5653 ns | 3.8397 ns | 35.423 ns | 31.56 |    3.74 |         - |          NA |
| FromBytes          | .NET Framework 4.8.1 | .NET Framework 4.8.1 | 38.781 ns | 3.6926 ns | 5.5269 ns | 39.223 ns | 33.74 |    5.10 |         - |          NA |
| FromBytes          | .NET11.0             | .NET 11.0            |  1.663 ns | 0.0802 ns | 0.1200 ns |  1.638 ns |  1.45 |    0.13 |         - |          NA |
|                    |                      |                      |           |           |           |           |       |         |           |             |
| CopyTo             | .NET 10.0            | .NET 10.0            |  3.010 ns | 0.0682 ns | 0.1021 ns |  3.007 ns |  1.00 |    0.05 |         - |          NA |
| CopyTo             | .NET Framework 4.7.2 | .NET Framework 4.7.2 | 15.182 ns | 0.2958 ns | 0.4147 ns | 14.993 ns |  5.05 |    0.22 |         - |          NA |
| CopyTo             | .NET Framework 4.8   | .NET Framework 4.8   | 25.503 ns | 2.0697 ns | 2.9015 ns | 25.310 ns |  8.48 |    0.99 |         - |          NA |
| CopyTo             | .NET Framework 4.8.1 | .NET Framework 4.8.1 | 27.025 ns | 3.4293 ns | 5.0266 ns | 24.340 ns |  8.99 |    1.67 |         - |          NA |
| CopyTo             | .NET11.0             | .NET 11.0            |  3.193 ns | 0.1212 ns | 0.1777 ns |  3.167 ns |  1.06 |    0.07 |         - |          NA |
