```

BenchmarkDotNet v0.15.8, Windows 11 (10.0.26300.10253)
AMD Ryzen AI 9 HX 370 w/ Radeon 890M 2.00GHz, 1 CPU, 24 logical and 12 physical cores
.NET SDK 11.0.101
  [Host]    : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4
  MediumRun : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4

Job=MediumRun  IterationCount=15  LaunchCount=2  
WarmupCount=10  

```
| Method                 | Query        | Mean         | Error        | StdDev       | Median       | P95          | Ratio | RatioSD | Size MB | Allocated | Alloc Ratio |
|----------------------- |------------- |-------------:|-------------:|-------------:|-------------:|-------------:|------:|--------:|--------:|----------:|------------:|
| **Baseline**               | **ActiveHit**    |    **253.09 ns** |    **13.007 ns** |    **19.065 ns** |    **246.99 ns** |    **293.94 ns** |  **1.01** |    **0.10** |   **237.3** |         **-** |          **NA** |
| PreCompare8            | ActiveHit    |    192.99 ns |     6.925 ns |     9.931 ns |    189.72 ns |    214.95 ns |  0.77 |    0.07 |   237.3 |         - |          NA |
| Branchless             | ActiveHit    |    207.31 ns |     7.163 ns |    10.273 ns |    202.73 ns |    226.20 ns |  0.82 |    0.07 |   237.3 |         - |          NA |
| InterpolationInBucket  | ActiveHit    |    154.38 ns |     5.076 ns |     7.440 ns |    153.12 ns |    168.22 ns |  0.61 |    0.05 |   237.3 |         - |          NA |
| LibraryInterpolation   | ActiveHit    |    165.48 ns |     4.344 ns |     6.090 ns |    164.76 ns |    172.35 ns |  0.66 |    0.05 |   237.3 |         - |          NA |
| InterpolationWholeList | ActiveHit    |    301.14 ns |    10.159 ns |    14.570 ns |    298.17 ns |    329.93 ns |  1.20 |    0.10 |   237.3 |         - |          NA |
| IndexInMemory          | ActiveHit    |    191.48 ns |     6.084 ns |     8.530 ns |    190.76 ns |    204.54 ns |  0.76 |    0.06 |   237.8 |         - |          NA |
| Index20                | ActiveHit    |    111.12 ns |     4.624 ns |     6.631 ns |    108.94 ns |    123.33 ns |  0.44 |    0.04 |   245.6 |         - |          NA |
| Index24                | ActiveHit    |     48.01 ns |     1.347 ns |     1.752 ns |     47.60 ns |     51.07 ns |  0.19 |    0.01 |   371.5 |         - |          NA |
| Eytzinger              | ActiveHit    |    386.49 ns |    10.260 ns |    14.714 ns |    382.49 ns |    419.22 ns |  1.53 |    0.12 |   474.0 |         - |          NA |
|                        |              |              |              |              |              |              |       |         |         |           |             |
| **Baseline**               | **ExemptHit**    |    **354.59 ns** |     **6.273 ns** |     **8.375 ns** |    **353.45 ns** |    **369.33 ns** |  **1.00** |    **0.03** |   **237.3** |         **-** |          **NA** |
| PreCompare8            | ExemptHit    |    249.46 ns |     6.537 ns |     8.727 ns |    248.47 ns |    266.06 ns |  0.70 |    0.03 |   237.3 |         - |          NA |
| Branchless             | ExemptHit    |    256.06 ns |     9.545 ns |    13.689 ns |    249.38 ns |    283.81 ns |  0.72 |    0.04 |   237.3 |         - |          NA |
| InterpolationInBucket  | ExemptHit    |    205.57 ns |     8.102 ns |    11.358 ns |    200.83 ns |    224.69 ns |  0.58 |    0.03 |   237.3 |         - |          NA |
| LibraryInterpolation   | ExemptHit    |    232.52 ns |     3.704 ns |     4.816 ns |    233.38 ns |    240.57 ns |  0.66 |    0.02 |   237.3 |         - |          NA |
| InterpolationWholeList | ExemptHit    |    513.28 ns |    19.089 ns |    27.980 ns |    504.55 ns |    577.08 ns |  1.45 |    0.08 |   237.3 |         - |          NA |
| IndexInMemory          | ExemptHit    |    250.20 ns |     9.219 ns |    12.923 ns |    245.67 ns |    271.10 ns |  0.71 |    0.04 |   237.8 |         - |          NA |
| Index20                | ExemptHit    |    138.04 ns |     4.608 ns |     6.460 ns |    136.32 ns |    151.43 ns |  0.39 |    0.02 |   245.6 |         - |          NA |
| Index24                | ExemptHit    |    106.48 ns |     7.719 ns |    11.315 ns |    101.87 ns |    128.65 ns |  0.30 |    0.03 |   371.5 |         - |          NA |
| Eytzinger              | ExemptHit    |    658.17 ns |    16.486 ns |    23.643 ns |    648.79 ns |    702.89 ns |  1.86 |    0.08 |   474.0 |         - |          NA |
|                        |              |              |              |              |              |              |       |         |         |           |             |
| **Baseline**               | **Miss**         |    **390.06 ns** |    **11.232 ns** |    **15.745 ns** |    **388.33 ns** |    **423.15 ns** |  **1.00** |    **0.06** |   **237.3** |         **-** |          **NA** |
| PreCompare8            | Miss         |    259.51 ns |    13.001 ns |    19.056 ns |    251.85 ns |    295.94 ns |  0.67 |    0.05 |   237.3 |         - |          NA |
| Branchless             | Miss         |    247.41 ns |     5.302 ns |     6.894 ns |    245.95 ns |    260.23 ns |  0.64 |    0.03 |   237.3 |         - |          NA |
| InterpolationInBucket  | Miss         |    196.04 ns |     4.852 ns |     6.802 ns |    193.47 ns |    210.18 ns |  0.50 |    0.03 |   237.3 |         - |          NA |
| LibraryInterpolation   | Miss         |    209.51 ns |     7.550 ns |    10.829 ns |    205.06 ns |    229.01 ns |  0.54 |    0.03 |   237.3 |         - |          NA |
| InterpolationWholeList | Miss         |    498.59 ns |    19.886 ns |    29.765 ns |    487.32 ns |    549.27 ns |  1.28 |    0.09 |   237.3 |         - |          NA |
| IndexInMemory          | Miss         |    255.89 ns |    11.939 ns |    17.870 ns |    248.38 ns |    289.73 ns |  0.66 |    0.05 |   237.8 |         - |          NA |
| Index20                | Miss         |    126.81 ns |     7.938 ns |    11.128 ns |    122.02 ns |    150.00 ns |  0.33 |    0.03 |   245.6 |         - |          NA |
| Index24                | Miss         |     55.13 ns |     1.627 ns |     2.172 ns |     54.55 ns |     59.11 ns |  0.14 |    0.01 |   371.5 |         - |          NA |
| Eytzinger              | Miss         |    655.14 ns |     8.476 ns |    11.315 ns |    653.79 ns |    680.52 ns |  1.68 |    0.07 |   474.0 |         - |          NA |
|                        |              |              |              |              |              |              |       |         |         |           |             |
| **Baseline**               | **Candidates24** |  **9,409.05 ns** |   **468.023 ns** |   **671.224 ns** |  **9,233.81 ns** | **10,791.25 ns** |  **1.00** |    **0.10** |   **237.3** |         **-** |          **NA** |
| PreCompare8            | Candidates24 |  6,323.03 ns |   337.429 ns |   505.048 ns |  6,098.20 ns |  7,286.13 ns |  0.68 |    0.07 |   237.3 |         - |          NA |
| Branchless             | Candidates24 |  6,170.67 ns |   259.361 ns |   388.200 ns |  6,005.86 ns |  6,886.64 ns |  0.66 |    0.06 |   237.3 |         - |          NA |
| InterpolationInBucket  | Candidates24 |  4,802.91 ns |   178.212 ns |   255.587 ns |  4,746.01 ns |  5,187.96 ns |  0.51 |    0.04 |   237.3 |         - |          NA |
| LibraryInterpolation   | Candidates24 |  5,091.50 ns |   220.760 ns |   323.587 ns |  4,977.32 ns |  5,743.51 ns |  0.54 |    0.05 |   237.3 |         - |          NA |
| InterpolationWholeList | Candidates24 | 11,581.68 ns |   350.445 ns |   502.597 ns | 11,429.36 ns | 12,642.77 ns |  1.24 |    0.10 |   237.3 |         - |          NA |
| IndexInMemory          | Candidates24 |  5,995.61 ns |   134.261 ns |   188.215 ns |  5,975.77 ns |  6,307.54 ns |  0.64 |    0.05 |   237.8 |         - |          NA |
| Index20                | Candidates24 |  3,013.33 ns |    91.748 ns |   122.481 ns |  2,990.28 ns |  3,272.66 ns |  0.32 |    0.02 |   245.6 |         - |          NA |
| Index24                | Candidates24 |  1,315.96 ns |    83.416 ns |   116.938 ns |  1,293.34 ns |  1,554.52 ns |  0.14 |    0.02 |   371.5 |         - |          NA |
| Eytzinger              | Candidates24 | 19,565.08 ns | 2,803.315 ns | 4,195.870 ns | 16,972.91 ns | 25,158.53 ns |  2.09 |    0.46 |   474.0 |         - |          NA |
