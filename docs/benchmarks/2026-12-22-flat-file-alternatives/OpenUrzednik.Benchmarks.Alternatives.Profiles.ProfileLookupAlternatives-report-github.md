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
| Method              | Job                  | Runtime              | Query        | Mean         | Error       | StdDev      | Median       | P95          | Ratio | RatioSD | Size MB | Allocated | Alloc Ratio |
|-------------------- |--------------------- |--------------------- |------------- |-------------:|------------:|------------:|-------------:|-------------:|------:|--------:|--------:|----------:|------------:|
| **Baseline**            | **.NET 10.0**            | **.NET 10.0**            | **ActiveHit**    |     **232.3 ns** |    **10.77 ns** |    **15.45 ns** |     **225.8 ns** |     **261.1 ns** |  **1.00** |    **0.09** |   **237.3** |         **-** |          **NA** |
| MemoryRandomAccess  | .NET 10.0            | .NET 10.0            | ActiveHit    |   2,937.3 ns |    49.77 ns |    66.44 ns |   2,920.8 ns |   3,064.1 ns | 12.70 |    0.82 |   237.3 |         - |          NA |
| BalancedMapped      | .NET 10.0            | .NET 10.0            | ActiveHit    |     147.0 ns |    10.26 ns |    14.71 ns |     142.6 ns |     179.9 ns |  0.64 |    0.07 |   237.3 |         - |          NA |
| BalancedMappedHint  | .NET 10.0            | .NET 10.0            | ActiveHit    |     143.9 ns |     6.16 ns |     8.43 ns |     142.5 ns |     159.2 ns |  0.62 |    0.05 |   237.3 |         - |          NA |
| SpeedMappedPrefetch | .NET 10.0            | .NET 10.0            | ActiveHit    |     173.7 ns |     4.74 ns |     6.33 ns |     171.2 ns |     186.8 ns |  0.75 |    0.05 |   237.3 |         - |          NA |
| SpeedManagedArray   | .NET 10.0            | .NET 10.0            | ActiveHit    |     197.5 ns |     8.91 ns |    12.77 ns |     192.6 ns |     227.2 ns |  0.85 |    0.08 |   237.3 |         - |          NA |
| Baseline            | .NET 8.0             | .NET 8.0             | ActiveHit    |     296.9 ns |     9.23 ns |    12.93 ns |     294.2 ns |     320.0 ns |  1.28 |    0.10 |   237.3 |         - |          NA |
| MemoryRandomAccess  | .NET 8.0             | .NET 8.0             | ActiveHit    |   2,940.6 ns |    61.80 ns |    82.50 ns |   2,916.4 ns |   3,099.2 ns | 12.71 |    0.85 |   237.3 |         - |          NA |
| BalancedMapped      | .NET 8.0             | .NET 8.0             | ActiveHit    |     156.3 ns |    10.29 ns |    14.75 ns |     149.3 ns |     186.2 ns |  0.68 |    0.08 |   237.3 |         - |          NA |
| BalancedMappedHint  | .NET 8.0             | .NET 8.0             | ActiveHit    |     151.1 ns |     7.88 ns |    11.04 ns |     146.9 ns |     177.4 ns |  0.65 |    0.06 |   237.3 |         - |          NA |
| SpeedMappedPrefetch | .NET 8.0             | .NET 8.0             | ActiveHit    |     188.2 ns |    11.34 ns |    16.97 ns |     178.3 ns |     218.5 ns |  0.81 |    0.09 |   237.3 |         - |          NA |
| SpeedManagedArray   | .NET 8.0             | .NET 8.0             | ActiveHit    |     198.2 ns |     9.74 ns |    13.97 ns |     192.8 ns |     226.9 ns |  0.86 |    0.08 |   237.3 |         - |          NA |
| Baseline            | .NET Framework 4.7.2 | .NET Framework 4.7.2 | ActiveHit    |     320.1 ns |     4.86 ns |     6.66 ns |     318.3 ns |     333.3 ns |  1.38 |    0.09 |   237.3 |         - |          NA |
| MemoryRandomAccess  | .NET Framework 4.7.2 | .NET Framework 4.7.2 | ActiveHit    |   3,296.8 ns |    76.79 ns |   105.11 ns |   3,261.2 ns |   3,482.4 ns | 14.25 |    0.97 |   237.3 |         - |          NA |
| BalancedMapped      | .NET Framework 4.7.2 | .NET Framework 4.7.2 | ActiveHit    |     286.9 ns |    10.26 ns |    14.05 ns |     285.8 ns |     315.1 ns |  1.24 |    0.10 |   237.3 |         - |          NA |
| BalancedMappedHint  | .NET Framework 4.7.2 | .NET Framework 4.7.2 | ActiveHit    |     284.9 ns |    14.08 ns |    20.20 ns |     279.6 ns |     330.2 ns |  1.23 |    0.11 |   237.3 |         - |          NA |
| SpeedMappedPrefetch | .NET Framework 4.7.2 | .NET Framework 4.7.2 | ActiveHit    |     324.3 ns |    13.34 ns |    17.81 ns |     321.6 ns |     359.4 ns |  1.40 |    0.11 |   237.3 |         - |          NA |
| SpeedManagedArray   | .NET Framework 4.7.2 | .NET Framework 4.7.2 | ActiveHit    |     336.2 ns |    12.18 ns |    17.08 ns |     331.2 ns |     372.6 ns |  1.45 |    0.11 |   237.3 |         - |          NA |
| Baseline            | .NET11.0             | .NET 11.0            | ActiveHit    |     227.0 ns |     6.23 ns |     8.52 ns |     224.4 ns |     244.9 ns |  0.98 |    0.07 |   237.3 |         - |          NA |
| MemoryRandomAccess  | .NET11.0             | .NET 11.0            | ActiveHit    |   2,947.3 ns |    52.02 ns |    71.20 ns |   2,946.1 ns |   3,073.8 ns | 12.74 |    0.83 |   237.3 |         - |          NA |
| BalancedMapped      | .NET11.0             | .NET 11.0            | ActiveHit    |     145.0 ns |     5.10 ns |     7.15 ns |     143.4 ns |     158.7 ns |  0.63 |    0.05 |   237.3 |         - |          NA |
| BalancedMappedHint  | .NET11.0             | .NET 11.0            | ActiveHit    |     141.9 ns |     4.39 ns |     5.86 ns |     141.6 ns |     152.9 ns |  0.61 |    0.04 |   237.3 |         - |          NA |
| SpeedMappedPrefetch | .NET11.0             | .NET 11.0            | ActiveHit    |     173.7 ns |     5.21 ns |     6.96 ns |     171.0 ns |     187.4 ns |  0.75 |    0.05 |   237.3 |         - |          NA |
| SpeedManagedArray   | .NET11.0             | .NET 11.0            | ActiveHit    |     200.9 ns |     9.50 ns |    13.63 ns |     195.4 ns |     232.4 ns |  0.87 |    0.08 |   237.3 |         - |          NA |
|                     |                      |                      |              |              |             |             |              |              |       |         |         |           |             |
| **Baseline**            | **.NET 10.0**            | **.NET 10.0**            | **Miss**         |     **378.1 ns** |    **12.06 ns** |    **17.30 ns** |     **377.8 ns** |     **409.4 ns** |  **1.00** |    **0.06** |   **237.3** |         **-** |          **NA** |
| MemoryRandomAccess  | .NET 10.0            | .NET 10.0            | Miss         |   5,426.0 ns |    79.19 ns |   108.40 ns |   5,409.1 ns |   5,583.9 ns | 14.38 |    0.70 |   237.3 |         - |          NA |
| BalancedMapped      | .NET 10.0            | .NET 10.0            | Miss         |     185.4 ns |     6.04 ns |     8.47 ns |     182.0 ns |     204.9 ns |  0.49 |    0.03 |   237.3 |         - |          NA |
| BalancedMappedHint  | .NET 10.0            | .NET 10.0            | Miss         |     184.9 ns |     3.94 ns |     5.40 ns |     182.3 ns |     196.3 ns |  0.49 |    0.03 |   237.3 |         - |          NA |
| SpeedMappedPrefetch | .NET 10.0            | .NET 10.0            | Miss         |     234.5 ns |     9.47 ns |    13.59 ns |     229.3 ns |     264.8 ns |  0.62 |    0.04 |   237.3 |         - |          NA |
| SpeedManagedArray   | .NET 10.0            | .NET 10.0            | Miss         |     246.8 ns |    13.36 ns |    19.16 ns |     240.3 ns |     292.4 ns |  0.65 |    0.06 |   237.3 |         - |          NA |
| Baseline            | .NET 8.0             | .NET 8.0             | Miss         |     538.7 ns |    24.33 ns |    34.89 ns |     538.5 ns |     602.9 ns |  1.43 |    0.11 |   237.3 |         - |          NA |
| MemoryRandomAccess  | .NET 8.0             | .NET 8.0             | Miss         |   5,527.5 ns |   141.16 ns |   197.88 ns |   5,457.6 ns |   5,919.0 ns | 14.65 |    0.83 |   237.3 |         - |          NA |
| BalancedMapped      | .NET 8.0             | .NET 8.0             | Miss         |     182.2 ns |     4.08 ns |     5.45 ns |     180.7 ns |     193.6 ns |  0.48 |    0.03 |   237.3 |         - |          NA |
| BalancedMappedHint  | .NET 8.0             | .NET 8.0             | Miss         |     182.9 ns |     4.30 ns |     5.75 ns |     181.2 ns |     193.5 ns |  0.48 |    0.03 |   237.3 |         - |          NA |
| SpeedMappedPrefetch | .NET 8.0             | .NET 8.0             | Miss         |     237.7 ns |     9.35 ns |    13.41 ns |     231.6 ns |     264.3 ns |  0.63 |    0.04 |   237.3 |         - |          NA |
| SpeedManagedArray   | .NET 8.0             | .NET 8.0             | Miss         |     225.0 ns |     8.19 ns |    11.48 ns |     220.2 ns |     247.7 ns |  0.60 |    0.04 |   237.3 |         - |          NA |
| Baseline            | .NET Framework 4.7.2 | .NET Framework 4.7.2 | Miss         |     582.3 ns |    15.73 ns |    22.05 ns |     587.3 ns |     601.7 ns |  1.54 |    0.09 |   237.3 |         - |          NA |
| MemoryRandomAccess  | .NET Framework 4.7.2 | .NET Framework 4.7.2 | Miss         |   6,109.1 ns |   147.33 ns |   206.54 ns |   6,024.6 ns |   6,476.0 ns | 16.19 |    0.90 |   237.3 |         - |          NA |
| BalancedMapped      | .NET Framework 4.7.2 | .NET Framework 4.7.2 | Miss         |     392.9 ns |     8.88 ns |    12.15 ns |     388.4 ns |     417.4 ns |  1.04 |    0.06 |   237.3 |         - |          NA |
| BalancedMappedHint  | .NET Framework 4.7.2 | .NET Framework 4.7.2 | Miss         |     394.2 ns |     8.59 ns |    11.76 ns |     389.3 ns |     422.5 ns |  1.04 |    0.06 |   237.3 |         - |          NA |
| SpeedMappedPrefetch | .NET Framework 4.7.2 | .NET Framework 4.7.2 | Miss         |     499.8 ns |    20.91 ns |    30.65 ns |     490.6 ns |     563.3 ns |  1.32 |    0.10 |   237.3 |         - |          NA |
| SpeedManagedArray   | .NET Framework 4.7.2 | .NET Framework 4.7.2 | Miss         |     376.0 ns |     6.40 ns |     8.32 ns |     376.3 ns |     389.6 ns |  1.00 |    0.05 |   237.3 |         - |          NA |
| Baseline            | .NET11.0             | .NET 11.0            | Miss         |     364.8 ns |     8.79 ns |    12.03 ns |     365.7 ns |     379.3 ns |  0.97 |    0.05 |   237.3 |         - |          NA |
| MemoryRandomAccess  | .NET11.0             | .NET 11.0            | Miss         |   5,457.8 ns |    88.66 ns |   115.28 ns |   5,414.5 ns |   5,695.0 ns | 14.46 |    0.71 |   237.3 |         - |          NA |
| BalancedMapped      | .NET11.0             | .NET 11.0            | Miss         |     182.8 ns |     3.28 ns |     4.48 ns |     181.6 ns |     190.0 ns |  0.48 |    0.02 |   237.3 |         - |          NA |
| BalancedMappedHint  | .NET11.0             | .NET 11.0            | Miss         |     182.0 ns |     4.70 ns |     6.43 ns |     180.0 ns |     195.5 ns |  0.48 |    0.03 |   237.3 |         - |          NA |
| SpeedMappedPrefetch | .NET11.0             | .NET 11.0            | Miss         |     231.5 ns |     5.13 ns |     6.67 ns |     228.5 ns |     242.5 ns |  0.61 |    0.03 |   237.3 |         - |          NA |
| SpeedManagedArray   | .NET11.0             | .NET 11.0            | Miss         |     239.5 ns |     6.22 ns |     8.52 ns |     235.5 ns |     256.1 ns |  0.63 |    0.04 |   237.3 |         - |          NA |
|                     |                      |                      |              |              |             |             |              |              |       |         |         |           |             |
| **Baseline**            | **.NET 10.0**            | **.NET 10.0**            | **Candidates24** |   **8,728.2 ns** |   **384.02 ns** |   **550.75 ns** |   **8,664.6 ns** |   **9,592.8 ns** |  **1.00** |    **0.09** |   **237.3** |         **-** |          **NA** |
| MemoryRandomAccess  | .NET 10.0            | .NET 10.0            | Candidates24 | 130,873.3 ns | 2,312.81 ns | 3,087.53 ns | 129,842.2 ns | 134,992.8 ns | 15.05 |    0.96 |   237.3 |         - |          NA |
| BalancedMapped      | .NET 10.0            | .NET 10.0            | Candidates24 |   4,353.8 ns |   113.59 ns |   155.48 ns |   4,288.7 ns |   4,597.7 ns |  0.50 |    0.03 |   237.3 |         - |          NA |
| BalancedMappedHint  | .NET 10.0            | .NET 10.0            | Candidates24 |   4,462.9 ns |   159.00 ns |   222.90 ns |   4,390.3 ns |   4,896.1 ns |  0.51 |    0.04 |   237.3 |         - |          NA |
| SpeedMappedPrefetch | .NET 10.0            | .NET 10.0            | Candidates24 |   5,509.3 ns |   116.46 ns |   155.47 ns |   5,480.9 ns |   5,731.7 ns |  0.63 |    0.04 |   237.3 |         - |          NA |
| SpeedManagedArray   | .NET 10.0            | .NET 10.0            | Candidates24 |   5,754.4 ns |   155.51 ns |   218.00 ns |   5,667.5 ns |   6,128.9 ns |  0.66 |    0.05 |   237.3 |         - |          NA |
| Baseline            | .NET 8.0             | .NET 8.0             | Candidates24 |  12,743.0 ns |   571.74 ns |   855.75 ns |  12,682.9 ns |  14,403.1 ns |  1.47 |    0.13 |   237.3 |         - |          NA |
| MemoryRandomAccess  | .NET 8.0             | .NET 8.0             | Candidates24 | 130,624.5 ns | 2,000.17 ns | 2,737.85 ns | 129,722.9 ns | 135,384.7 ns | 15.02 |    0.95 |   237.3 |         - |          NA |
| BalancedMapped      | .NET 8.0             | .NET 8.0             | Candidates24 |   4,391.3 ns |    78.58 ns |   104.90 ns |   4,384.0 ns |   4,598.3 ns |  0.50 |    0.03 |   237.3 |         - |          NA |
| BalancedMappedHint  | .NET 8.0             | .NET 8.0             | Candidates24 |   4,405.4 ns |    96.00 ns |   128.16 ns |   4,376.4 ns |   4,621.4 ns |  0.51 |    0.03 |   237.3 |         - |          NA |
| SpeedMappedPrefetch | .NET 8.0             | .NET 8.0             | Candidates24 |   5,729.7 ns |   283.33 ns |   406.34 ns |   5,564.9 ns |   6,542.5 ns |  0.66 |    0.06 |   237.3 |         - |          NA |
| SpeedManagedArray   | .NET 8.0             | .NET 8.0             | Candidates24 |   5,269.6 ns |   219.24 ns |   314.43 ns |   5,139.9 ns |   5,979.2 ns |  0.61 |    0.05 |   237.3 |         - |          NA |
| Baseline            | .NET Framework 4.7.2 | .NET Framework 4.7.2 | Candidates24 |  14,077.7 ns |   263.45 ns |   360.62 ns |  14,109.5 ns |  14,645.6 ns |  1.62 |    0.10 |   237.3 |         - |          NA |
| MemoryRandomAccess  | .NET Framework 4.7.2 | .NET Framework 4.7.2 | Candidates24 | 146,450.9 ns | 4,114.98 ns | 5,632.63 ns | 144,400.5 ns | 155,671.0 ns | 16.84 |    1.19 |   237.3 |         - |          NA |
| BalancedMapped      | .NET Framework 4.7.2 | .NET Framework 4.7.2 | Candidates24 |   9,389.3 ns |   172.43 ns |   236.03 ns |   9,361.1 ns |   9,734.3 ns |  1.08 |    0.07 |   237.3 |         - |          NA |
| BalancedMappedHint  | .NET Framework 4.7.2 | .NET Framework 4.7.2 | Candidates24 |   9,618.0 ns |   259.86 ns |   364.29 ns |   9,557.8 ns |  10,301.7 ns |  1.11 |    0.08 |   237.3 |         - |          NA |
| SpeedMappedPrefetch | .NET Framework 4.7.2 | .NET Framework 4.7.2 | Candidates24 |  12,138.3 ns |   611.36 ns |   915.05 ns |  11,879.0 ns |  13,677.6 ns |  1.40 |    0.13 |   237.3 |         - |          NA |
| SpeedManagedArray   | .NET Framework 4.7.2 | .NET Framework 4.7.2 | Candidates24 |   9,136.1 ns |   284.42 ns |   398.72 ns |   9,002.6 ns |   9,770.0 ns |  1.05 |    0.08 |   237.3 |         - |          NA |
| Baseline            | .NET11.0             | .NET 11.0            | Candidates24 |   8,809.9 ns |   348.07 ns |   499.20 ns |   8,761.1 ns |   9,600.8 ns |  1.01 |    0.08 |   237.3 |         - |          NA |
| MemoryRandomAccess  | .NET11.0             | .NET 11.0            | Candidates24 | 130,702.8 ns | 2,230.40 ns | 2,977.53 ns | 130,302.3 ns | 135,472.1 ns | 15.03 |    0.96 |   237.3 |         - |          NA |
| BalancedMapped      | .NET11.0             | .NET 11.0            | Candidates24 |   4,430.8 ns |   181.85 ns |   260.80 ns |   4,327.2 ns |   4,980.2 ns |  0.51 |    0.04 |   237.3 |         - |          NA |
| BalancedMappedHint  | .NET11.0             | .NET 11.0            | Candidates24 |   4,380.6 ns |   103.13 ns |   141.16 ns |   4,339.3 ns |   4,672.0 ns |  0.50 |    0.03 |   237.3 |         - |          NA |
| SpeedMappedPrefetch | .NET11.0             | .NET 11.0            | Candidates24 |   5,533.4 ns |   118.95 ns |   166.75 ns |   5,480.8 ns |   5,874.5 ns |  0.64 |    0.04 |   237.3 |         - |          NA |
| SpeedManagedArray   | .NET11.0             | .NET 11.0            | Candidates24 |   5,787.3 ns |   173.80 ns |   237.90 ns |   5,741.4 ns |   6,263.9 ns |  0.67 |    0.05 |   237.3 |         - |          NA |
