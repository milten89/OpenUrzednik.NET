```

BenchmarkDotNet v0.15.8, Windows 11 (10.0.26300.10253)
AMD Ryzen AI 9 HX 370 w/ Radeon 890M 2.00GHz, 1 CPU, 24 logical and 12 physical cores
.NET SDK 11.0.101
  [Host]    : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4
  MediumRun : .NET 10.0.16 (10.0.16, 10.0.1626.57010), X64 RyuJIT x86-64-v4

Job=MediumRun  IterationCount=15  LaunchCount=2  
WarmupCount=10  

```
| Method               | Store         | Mean           | Error        | StdDev       | P95            | Size MB | Gen0   | Allocated |
|--------------------- |-------------- |---------------:|-------------:|-------------:|---------------:|--------:|-------:|----------:|
| **ExactHitActive**       | **RandomAccess**  |     **3,800.4 ns** |    **112.10 ns** |    **160.77 ns** |     **4,118.6 ns** |   **237.3** |      **-** |         **-** |
| ExactHitExempt       | RandomAccess  |     6,852.2 ns |    153.12 ns |    204.42 ns |     7,240.2 ns |   237.3 |      - |         - |
| ExactMiss            | RandomAccess  |     6,875.0 ns |    143.90 ns |    196.97 ns |     7,186.5 ns |   237.3 |      - |         - |
| Candidates24OneByOne | RandomAccess  |   168,067.4 ns |  5,722.71 ns |  8,207.34 ns |   186,512.0 ns |   237.3 |      - |         - |
| Candidates24Batch    | RandomAccess  |   165,478.1 ns |  5,424.52 ns |  7,779.68 ns |   178,785.3 ns |   237.3 |      - |         - |
| **ExactHitActive**       | **MemoryMapped**  |       **255.8 ns** |     **12.13 ns** |     **18.16 ns** |       **288.9 ns** |   **237.3** |      **-** |         **-** |
| ExactHitExempt       | MemoryMapped  |       363.1 ns |     14.37 ns |     21.51 ns |       403.3 ns |   237.3 |      - |         - |
| ExactMiss            | MemoryMapped  |       389.2 ns |     13.93 ns |     19.97 ns |       429.9 ns |   237.3 |      - |         - |
| Candidates24OneByOne | MemoryMapped  |     9,381.7 ns |    428.61 ns |    628.24 ns |    10,643.9 ns |   237.3 |      - |         - |
| Candidates24Batch    | MemoryMapped  |     9,487.0 ns |    450.28 ns |    660.01 ns |    10,742.8 ns |   237.3 |      - |         - |
| **ExactHitActive**       | **ManagedArray**  |       **209.5 ns** |      **7.90 ns** |     **11.82 ns** |       **229.6 ns** |   **237.2** |      **-** |         **-** |
| ExactHitExempt       | ManagedArray  |       255.6 ns |      6.84 ns |      9.59 ns |       272.6 ns |   237.2 |      - |         - |
| ExactMiss            | ManagedArray  |       259.3 ns |     13.02 ns |     18.26 ns |       299.3 ns |   237.2 |      - |         - |
| Candidates24OneByOne | ManagedArray  |     6,218.8 ns |    165.95 ns |    238.01 ns |     6,702.5 ns |   237.2 |      - |         - |
| Candidates24Batch    | ManagedArray  |     6,199.7 ns |    130.94 ns |    183.55 ns |     6,513.2 ns |   237.2 |      - |         - |
| **ExactHitActive**       | **Sqlite**        |    **25,300.3 ns** |    **616.72 ns** |    **823.30 ns** |    **27,337.1 ns** |   **297.3** | **0.0305** |     **480 B** |
| ExactHitExempt       | Sqlite        |    49,927.2 ns |  1,571.43 ns |  2,097.81 ns |    54,556.0 ns |   297.3 |      - |     960 B |
| ExactMiss            | Sqlite        |    50,973.4 ns |  2,127.42 ns |  3,118.35 ns |    56,818.3 ns |   297.3 | 0.0610 |     960 B |
| Candidates24OneByOne | Sqlite        | 1,179,512.7 ns | 17,347.31 ns | 23,158.16 ns | 1,219,215.1 ns |   297.3 | 1.9531 |   23040 B |
| Candidates24Batch    | Sqlite        |   324,070.4 ns | 14,363.76 ns | 20,600.08 ns |   371,626.7 ns |   297.3 | 0.4883 |    5376 B |
| **ExactHitActive**       | **LibraryDisk**   |       **276.0 ns** |      **9.58 ns** |     **14.04 ns** |       **302.7 ns** |   **237.3** | **0.0095** |      **80 B** |
| ExactHitExempt       | LibraryDisk   |       312.1 ns |      5.17 ns |      7.41 ns |       327.9 ns |   237.3 | 0.0095 |      80 B |
| ExactMiss            | LibraryDisk   |       320.6 ns |      8.69 ns |     12.74 ns |       346.4 ns |   237.3 | 0.0095 |      80 B |
| Candidates24OneByOne | LibraryDisk   |     7,466.3 ns |    109.11 ns |    149.36 ns |     7,788.5 ns |   237.3 | 0.2289 |    1920 B |
| Candidates24Batch    | LibraryDisk   |     7,261.2 ns |    161.19 ns |    231.17 ns |     7,630.9 ns |   237.3 | 0.1907 |    1640 B |
| **ExactHitActive**       | **LibraryMemory** |       **336.0 ns** |     **15.12 ns** |     **21.68 ns** |       **378.0 ns** |   **236.7** | **0.0095** |      **80 B** |
| ExactHitExempt       | LibraryMemory |       570.8 ns |     15.83 ns |     22.20 ns |       616.1 ns |   236.7 | 0.0095 |      80 B |
| ExactMiss            | LibraryMemory |       533.7 ns |     17.84 ns |     26.15 ns |       585.8 ns |   236.7 | 0.0095 |      80 B |
| Candidates24OneByOne | LibraryMemory |    12,316.1 ns |    210.22 ns |    287.75 ns |    12,814.2 ns |   236.7 | 0.2289 |    1920 B |
| Candidates24Batch    | LibraryMemory |    10,764.1 ns |    327.07 ns |    469.07 ns |    11,714.6 ns |   236.7 | 0.1831 |    1640 B |
