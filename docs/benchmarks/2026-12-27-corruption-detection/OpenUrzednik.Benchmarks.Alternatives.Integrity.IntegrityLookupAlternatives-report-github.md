```

BenchmarkDotNet v0.15.8, Windows 11 (10.0.26300.10253)
AMD Ryzen AI 9 HX 370 w/ Radeon 890M 2.00GHz, 1 CPU, 24 logical and 12 physical cores
.NET SDK 11.0.101
  [Host]               : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4
  .NET 10.0            : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4
  .NET Framework 4.7.2 : .NET Framework 4.8 (4.8.10011.0), X64 RyuJIT VectorSize=256

IterationCount=15  LaunchCount=2  WarmupCount=10  

```
| Method        | Job                  | Runtime              | Query        | Mean         | Error        | StdDev       | Median       | P95          | Ratio | RatioSD | Allocated | Alloc Ratio |
|-------------- |--------------------- |--------------------- |------------- |-------------:|-------------:|-------------:|-------------:|-------------:|------:|--------:|----------:|------------:|
| **Baseline**      | **.NET 10.0**            | **.NET 10.0**            | **ActiveHit**    |     **247.2 ns** |     **11.34 ns** |     **15.90 ns** |     **242.1 ns** |     **285.9 ns** |  **1.00** |    **0.09** |         **-** |          **NA** |
| Lazy4K        | .NET 10.0            | .NET 10.0            | ActiveHit    |     283.8 ns |      9.27 ns |     12.69 ns |     281.3 ns |     306.2 ns |  1.15 |    0.08 |         - |          NA |
| Lazy16K       | .NET 10.0            | .NET 10.0            | ActiveHit    |     286.4 ns |     15.10 ns |     21.65 ns |     281.0 ns |     327.4 ns |  1.16 |    0.11 |         - |          NA |
| Lazy64K       | .NET 10.0            | .NET 10.0            | ActiveHit    |     290.2 ns |     12.47 ns |     18.28 ns |     282.1 ns |     325.3 ns |  1.18 |    0.10 |         - |          NA |
| Every4K       | .NET 10.0            | .NET 10.0            | ActiveHit    |     677.3 ns |      8.36 ns |     11.44 ns |     674.6 ns |     692.1 ns |  2.75 |    0.16 |         - |          NA |
| Every16K      | .NET 10.0            | .NET 10.0            | ActiveHit    |   1,576.9 ns |     45.54 ns |     68.16 ns |   1,540.4 ns |   1,702.9 ns |  6.40 |    0.45 |         - |          NA |
| Every64K      | .NET 10.0            | .NET 10.0            | ActiveHit    |   3,676.9 ns |    137.77 ns |    197.59 ns |   3,621.6 ns |   3,999.6 ns | 14.93 |    1.16 |         - |          NA |
| Every4KCrc32C | .NET 10.0            | .NET 10.0            | ActiveHit    |   1,348.9 ns |     20.64 ns |     30.25 ns |   1,340.0 ns |   1,408.7 ns |  5.48 |    0.33 |         - |          NA |
| Baseline      | .NET Framework 4.7.2 | .NET Framework 4.7.2 | ActiveHit    |     374.8 ns |     17.38 ns |     25.47 ns |     366.2 ns |     424.0 ns |  1.52 |    0.13 |         - |          NA |
| Lazy4K        | .NET Framework 4.7.2 | .NET Framework 4.7.2 | ActiveHit    |     377.1 ns |     17.32 ns |     25.92 ns |     367.1 ns |     430.8 ns |  1.53 |    0.14 |         - |          NA |
| Lazy16K       | .NET Framework 4.7.2 | .NET Framework 4.7.2 | ActiveHit    |     381.6 ns |     19.00 ns |     28.44 ns |     371.7 ns |     432.2 ns |  1.55 |    0.14 |         - |          NA |
| Lazy64K       | .NET Framework 4.7.2 | .NET Framework 4.7.2 | ActiveHit    |     379.7 ns |     19.87 ns |     29.74 ns |     365.2 ns |     438.5 ns |  1.54 |    0.15 |         - |          NA |
| Every4K       | .NET Framework 4.7.2 | .NET Framework 4.7.2 | ActiveHit    |   2,104.2 ns |     15.40 ns |     20.55 ns |   2,103.9 ns |   2,137.3 ns |  8.54 |    0.49 |         - |          NA |
| Every16K      | .NET Framework 4.7.2 | .NET Framework 4.7.2 | ActiveHit    |   5,627.1 ns |     54.33 ns |     74.36 ns |   5,603.0 ns |   5,795.2 ns | 22.85 |    1.33 |         - |          NA |
| Every64K      | .NET Framework 4.7.2 | .NET Framework 4.7.2 | ActiveHit    |  18,951.6 ns |    397.95 ns |    595.63 ns |  18,645.9 ns |  20,007.0 ns | 76.94 |    4.97 |         - |          NA |
|               |                      |                      |              |              |              |              |              |              |       |         |           |             |
| **Baseline**      | **.NET 10.0**            | **.NET 10.0**            | **Miss**         |     **406.4 ns** |     **18.56 ns** |     **27.78 ns** |     **403.4 ns** |     **449.5 ns** |  **1.00** |    **0.09** |         **-** |          **NA** |
| Lazy4K        | .NET 10.0            | .NET 10.0            | Miss         |     413.3 ns |     11.84 ns |     15.81 ns |     410.1 ns |     437.6 ns |  1.02 |    0.08 |         - |          NA |
| Lazy16K       | .NET 10.0            | .NET 10.0            | Miss         |     460.9 ns |     19.98 ns |     29.91 ns |     451.7 ns |     517.0 ns |  1.14 |    0.10 |         - |          NA |
| Lazy64K       | .NET 10.0            | .NET 10.0            | Miss         |     450.9 ns |     15.18 ns |     21.76 ns |     447.8 ns |     493.9 ns |  1.11 |    0.09 |         - |          NA |
| Every4K       | .NET 10.0            | .NET 10.0            | Miss         |   1,153.1 ns |     43.00 ns |     64.36 ns |   1,119.6 ns |   1,278.6 ns |  2.85 |    0.25 |         - |          NA |
| Every16K      | .NET 10.0            | .NET 10.0            | Miss         |   2,770.4 ns |     67.84 ns |     95.11 ns |   2,740.7 ns |   2,994.8 ns |  6.85 |    0.51 |         - |          NA |
| Every64K      | .NET 10.0            | .NET 10.0            | Miss         |   6,630.7 ns |     92.09 ns |    129.10 ns |   6,582.1 ns |   6,839.7 ns | 16.39 |    1.13 |         - |          NA |
| Every4KCrc32C | .NET 10.0            | .NET 10.0            | Miss         |   2,281.5 ns |     19.86 ns |     25.83 ns |   2,283.3 ns |   2,322.4 ns |  5.64 |    0.38 |         - |          NA |
| Baseline      | .NET Framework 4.7.2 | .NET Framework 4.7.2 | Miss         |     629.6 ns |     14.72 ns |     21.11 ns |     621.5 ns |     664.4 ns |  1.56 |    0.12 |         - |          NA |
| Lazy4K        | .NET Framework 4.7.2 | .NET Framework 4.7.2 | Miss         |     616.4 ns |     13.82 ns |     19.37 ns |     612.5 ns |     658.2 ns |  1.52 |    0.11 |         - |          NA |
| Lazy16K       | .NET Framework 4.7.2 | .NET Framework 4.7.2 | Miss         |     619.9 ns |     11.90 ns |     15.89 ns |     618.7 ns |     642.2 ns |  1.53 |    0.11 |         - |          NA |
| Lazy64K       | .NET Framework 4.7.2 | .NET Framework 4.7.2 | Miss         |     631.0 ns |     17.46 ns |     23.89 ns |     625.0 ns |     675.9 ns |  1.56 |    0.12 |         - |          NA |
| Every4K       | .NET Framework 4.7.2 | .NET Framework 4.7.2 | Miss         |   3,644.7 ns |     80.18 ns |    120.01 ns |   3,588.3 ns |   3,865.9 ns |  9.01 |    0.66 |         - |          NA |
| Every16K      | .NET Framework 4.7.2 | .NET Framework 4.7.2 | Miss         |  10,657.5 ns |    140.51 ns |    196.97 ns |  10,568.4 ns |  11,082.4 ns | 26.34 |    1.81 |         - |          NA |
| Every64K      | .NET Framework 4.7.2 | .NET Framework 4.7.2 | Miss         |  36,831.2 ns |    605.96 ns |    869.05 ns |  36,452.3 ns |  38,175.6 ns | 91.02 |    6.39 |         - |          NA |
|               |                      |                      |              |              |              |              |              |              |       |         |           |             |
| **Baseline**      | **.NET 10.0**            | **.NET 10.0**            | **Candidates24** |   **9,485.8 ns** |    **329.87 ns** |    **462.43 ns** |   **9,519.2 ns** |  **10,171.3 ns** |  **1.00** |    **0.07** |         **-** |          **NA** |
| Lazy4K        | .NET 10.0            | .NET 10.0            | Candidates24 |  10,609.4 ns |    291.89 ns |    409.19 ns |  10,447.1 ns |  11,317.5 ns |  1.12 |    0.07 |         - |          NA |
| Lazy16K       | .NET 10.0            | .NET 10.0            | Candidates24 |  10,733.0 ns |    410.95 ns |    562.51 ns |  10,634.1 ns |  12,007.8 ns |  1.13 |    0.08 |         - |          NA |
| Lazy64K       | .NET 10.0            | .NET 10.0            | Candidates24 |  10,897.3 ns |    483.47 ns |    708.67 ns |  10,645.8 ns |  12,338.1 ns |  1.15 |    0.09 |         - |          NA |
| Every4K       | .NET 10.0            | .NET 10.0            | Candidates24 |  27,224.4 ns |    620.41 ns |    869.73 ns |  26,890.4 ns |  28,541.7 ns |  2.88 |    0.16 |         - |          NA |
| Every16K      | .NET 10.0            | .NET 10.0            | Candidates24 |  67,580.6 ns |  2,273.92 ns |  3,261.18 ns |  66,043.9 ns |  73,694.9 ns |  7.14 |    0.48 |         - |          NA |
| Every64K      | .NET 10.0            | .NET 10.0            | Candidates24 | 160,239.3 ns |  3,136.68 ns |  4,397.19 ns | 159,401.1 ns | 169,307.9 ns | 16.93 |    0.92 |         - |          NA |
| Every4KCrc32C | .NET 10.0            | .NET 10.0            | Candidates24 |  54,830.3 ns |    627.80 ns |    880.08 ns |  54,563.5 ns |  56,532.0 ns |  5.79 |    0.29 |         - |          NA |
| Baseline      | .NET Framework 4.7.2 | .NET Framework 4.7.2 | Candidates24 |  15,368.7 ns |    478.82 ns |    701.85 ns |  14,967.3 ns |  16,791.9 ns |  1.62 |    0.11 |         - |          NA |
| Lazy4K        | .NET Framework 4.7.2 | .NET Framework 4.7.2 | Candidates24 |  14,917.5 ns |    565.45 ns |    810.96 ns |  14,591.2 ns |  16,723.1 ns |  1.58 |    0.11 |         - |          NA |
| Lazy16K       | .NET Framework 4.7.2 | .NET Framework 4.7.2 | Candidates24 |  15,261.8 ns |    558.68 ns |    818.90 ns |  15,101.6 ns |  16,749.9 ns |  1.61 |    0.11 |         - |          NA |
| Lazy64K       | .NET Framework 4.7.2 | .NET Framework 4.7.2 | Candidates24 |  15,415.6 ns |    577.60 ns |    828.37 ns |  15,111.4 ns |  17,098.5 ns |  1.63 |    0.12 |         - |          NA |
| Every4K       | .NET Framework 4.7.2 | .NET Framework 4.7.2 | Candidates24 |  87,026.7 ns |  1,624.83 ns |  2,277.78 ns |  86,473.1 ns |  92,064.1 ns |  9.20 |    0.50 |         - |          NA |
| Every16K      | .NET Framework 4.7.2 | .NET Framework 4.7.2 | Candidates24 | 256,931.3 ns |  3,851.82 ns |  5,765.22 ns | 255,453.7 ns | 267,397.7 ns | 27.15 |    1.42 |         - |          NA |
| Every64K      | .NET Framework 4.7.2 | .NET Framework 4.7.2 | Candidates24 | 890,013.5 ns | 16,911.53 ns | 25,312.38 ns | 878,315.0 ns | 938,180.2 ns | 94.04 |    5.17 |         - |          NA |
