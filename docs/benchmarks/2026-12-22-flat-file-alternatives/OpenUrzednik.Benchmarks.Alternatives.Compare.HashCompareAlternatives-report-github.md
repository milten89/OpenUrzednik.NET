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
| Method                 | Job                  | Runtime              | Categories | Mean               | Error           | StdDev          | P95                | Ratio | RatioSD | MB/s   | Mhash/s | Allocated | Alloc Ratio |
|----------------------- |--------------------- |--------------------- |----------- |-------------------:|----------------:|----------------:|-------------------:|------:|--------:|-------:|--------:|----------:|------------:|
| StructEquals           | .NET 10.0            | .NET 10.0            | Equality   |          1.0541 ns |       0.0075 ns |       0.0105 ns |          1.0779 ns |  1.00 |    0.01 |      - |       - |         - |          NA |
| SequenceEqual          | .NET 10.0            | .NET 10.0            | Equality   |          0.9356 ns |       0.0054 ns |       0.0074 ns |          0.9531 ns |  0.89 |    0.01 |      - |       - |         - |          NA |
| VectorEquals           | .NET 10.0            | .NET 10.0            | Equality   |          1.0049 ns |       0.0019 ns |       0.0026 ns |          1.0072 ns |  0.95 |    0.01 |      - |       - |         - |          NA |
| StructEquals           | .NET 8.0             | .NET 8.0             | Equality   |          1.0788 ns |       0.0029 ns |       0.0040 ns |          1.0861 ns |  1.02 |    0.01 |      - |       - |         - |          NA |
| SequenceEqual          | .NET 8.0             | .NET 8.0             | Equality   |          1.1296 ns |       0.0039 ns |       0.0055 ns |          1.1382 ns |  1.07 |    0.01 |      - |       - |         - |          NA |
| VectorEquals           | .NET 8.0             | .NET 8.0             | Equality   |          1.0248 ns |       0.0033 ns |       0.0046 ns |          1.0323 ns |  0.97 |    0.01 |      - |       - |         - |          NA |
| StructEquals           | .NET Framework 4.7.2 | .NET Framework 4.7.2 | Equality   |          1.9077 ns |       0.0066 ns |       0.0094 ns |          1.9208 ns |  1.81 |    0.02 |      - |       - |         - |          NA |
| SequenceEqual          | .NET Framework 4.7.2 | .NET Framework 4.7.2 | Equality   |          3.1104 ns |       0.0885 ns |       0.1298 ns |          3.4307 ns |  2.95 |    0.12 |      - |       - |         - |          NA |
| StructEquals           | .NET11.0             | .NET 11.0            | Equality   |          1.0423 ns |       0.0037 ns |       0.0053 ns |          1.0510 ns |  0.99 |    0.01 |      - |       - |         - |          NA |
| SequenceEqual          | .NET11.0             | .NET 11.0            | Equality   |          0.9322 ns |       0.0036 ns |       0.0052 ns |          0.9430 ns |  0.88 |    0.01 |      - |       - |         - |          NA |
| VectorEquals           | .NET11.0             | .NET 11.0            | Equality   |          0.9993 ns |       0.0032 ns |       0.0046 ns |          1.0053 ns |  0.95 |    0.01 |      - |       - |         - |          NA |
|                        |                      |                      |            |                    |                 |                 |                    |       |         |        |         |           |             |
| StructCompareTo        | .NET 10.0            | .NET 10.0            | Order      |          0.6561 ns |       0.0053 ns |       0.0073 ns |          0.6620 ns |  1.00 |    0.02 |      - |       - |         - |          NA |
| SequenceCompareTo      | .NET 10.0            | .NET 10.0            | Order      |          1.9684 ns |       0.0312 ns |       0.0427 ns |          2.0539 ns |  3.00 |    0.07 |      - |       - |         - |          NA |
| UlongCompare           | .NET 10.0            | .NET 10.0            | Order      |          1.0926 ns |       0.0390 ns |       0.0559 ns |          1.2289 ns |  1.67 |    0.09 |      - |       - |         - |          NA |
| VectorCompare          | .NET 10.0            | .NET 10.0            | Order      |          1.0890 ns |       0.0697 ns |       0.1043 ns |          1.2740 ns |  1.66 |    0.16 |      - |       - |         - |          NA |
| StructCompareTo        | .NET 8.0             | .NET 8.0             | Order      |          0.8166 ns |       0.0587 ns |       0.0879 ns |          0.9751 ns |  1.24 |    0.13 |      - |       - |         - |          NA |
| SequenceCompareTo      | .NET 8.0             | .NET 8.0             | Order      |          2.0548 ns |       0.0169 ns |       0.0220 ns |          2.0811 ns |  3.13 |    0.05 |      - |       - |         - |          NA |
| UlongCompare           | .NET 8.0             | .NET 8.0             | Order      |          1.0982 ns |       0.0144 ns |       0.0192 ns |          1.1276 ns |  1.67 |    0.03 |      - |       - |         - |          NA |
| VectorCompare          | .NET 8.0             | .NET 8.0             | Order      |          1.0001 ns |       0.0211 ns |       0.0302 ns |          1.0515 ns |  1.52 |    0.05 |      - |       - |         - |          NA |
| StructCompareTo        | .NET Framework 4.7.2 | .NET Framework 4.7.2 | Order      |          1.2658 ns |       0.0288 ns |       0.0394 ns |          1.3416 ns |  1.93 |    0.06 |      - |       - |         - |          NA |
| SequenceCompareTo      | .NET Framework 4.7.2 | .NET Framework 4.7.2 | Order      |          4.9095 ns |       0.1746 ns |       0.2448 ns |          5.4828 ns |  7.48 |    0.37 |      - |       - |         - |          NA |
| UlongCompare           | .NET Framework 4.7.2 | .NET Framework 4.7.2 | Order      |          3.5220 ns |       0.1125 ns |       0.1614 ns |          3.8910 ns |  5.37 |    0.25 |      - |       - |         - |          NA |
| StructCompareTo        | .NET11.0             | .NET 11.0            | Order      |          0.8292 ns |       0.0183 ns |       0.0268 ns |          0.8800 ns |  1.26 |    0.04 |      - |       - |         - |          NA |
| SequenceCompareTo      | .NET11.0             | .NET 11.0            | Order      |          2.0560 ns |       0.0366 ns |       0.0475 ns |          2.1285 ns |  3.13 |    0.08 |      - |       - |         - |          NA |
| UlongCompare           | .NET11.0             | .NET 11.0            | Order      |          1.0321 ns |       0.0261 ns |       0.0365 ns |          1.1123 ns |  1.57 |    0.06 |      - |       - |         - |          NA |
| VectorCompare          | .NET11.0             | .NET 11.0            | Order      |          0.9116 ns |       0.0190 ns |       0.0267 ns |          0.9679 ns |  1.39 |    0.04 |      - |       - |         - |          NA |
|                        |                      |                      |            |                    |                 |                 |                    |       |         |        |         |           |             |
| StructCompareToEqual   | .NET 10.0            | .NET 10.0            | OrderEqual |          1.0463 ns |       0.0210 ns |       0.0295 ns |          1.1163 ns |  1.00 |    0.04 |      - |       - |         - |          NA |
| SequenceCompareToEqual | .NET 10.0            | .NET 10.0            | OrderEqual |          1.6606 ns |       0.0261 ns |       0.0358 ns |          1.7335 ns |  1.59 |    0.05 |      - |       - |         - |          NA |
| UlongCompareEqual      | .NET 10.0            | .NET 10.0            | OrderEqual |          4.5097 ns |       0.0319 ns |       0.0415 ns |          4.5650 ns |  4.31 |    0.12 |      - |       - |         - |          NA |
| VectorCompareEqual     | .NET 10.0            | .NET 10.0            | OrderEqual |          0.7438 ns |       0.0141 ns |       0.0198 ns |          0.7757 ns |  0.71 |    0.03 |      - |       - |         - |          NA |
| StructCompareToEqual   | .NET 8.0             | .NET 8.0             | OrderEqual |          1.1158 ns |       0.0140 ns |       0.0192 ns |          1.1483 ns |  1.07 |    0.03 |      - |       - |         - |          NA |
| SequenceCompareToEqual | .NET 8.0             | .NET 8.0             | OrderEqual |          1.8782 ns |       0.0549 ns |       0.0770 ns |          2.0435 ns |  1.80 |    0.09 |      - |       - |         - |          NA |
| UlongCompareEqual      | .NET 8.0             | .NET 8.0             | OrderEqual |          4.3026 ns |       0.0651 ns |       0.0891 ns |          4.4574 ns |  4.12 |    0.14 |      - |       - |         - |          NA |
| VectorCompareEqual     | .NET 8.0             | .NET 8.0             | OrderEqual |          0.8269 ns |       0.0082 ns |       0.0109 ns |          0.8428 ns |  0.79 |    0.02 |      - |       - |         - |          NA |
| StructCompareToEqual   | .NET Framework 4.7.2 | .NET Framework 4.7.2 | OrderEqual |          2.3251 ns |       0.0760 ns |       0.1089 ns |          2.5650 ns |  2.22 |    0.12 |      - |       - |         - |          NA |
| SequenceCompareToEqual | .NET Framework 4.7.2 | .NET Framework 4.7.2 | OrderEqual |         10.7546 ns |       0.2154 ns |       0.2876 ns |         11.1575 ns | 10.29 |    0.38 |      - |       - |         - |          NA |
| UlongCompareEqual      | .NET Framework 4.7.2 | .NET Framework 4.7.2 | OrderEqual |         20.8328 ns |       0.5683 ns |       0.8150 ns |         22.8310 ns | 19.93 |    0.93 |      - |       - |         - |          NA |
| StructCompareToEqual   | .NET11.0             | .NET 11.0            | OrderEqual |          1.0319 ns |       0.0131 ns |       0.0184 ns |          1.0676 ns |  0.99 |    0.03 |      - |       - |         - |          NA |
| SequenceCompareToEqual | .NET11.0             | .NET 11.0            | OrderEqual |          1.6455 ns |       0.0266 ns |       0.0356 ns |          1.7039 ns |  1.57 |    0.05 |      - |       - |         - |          NA |
| UlongCompareEqual      | .NET11.0             | .NET 11.0            | OrderEqual |          4.0290 ns |       0.0866 ns |       0.1214 ns |          4.3192 ns |  3.85 |    0.15 |      - |       - |         - |          NA |
| VectorCompareEqual     | .NET11.0             | .NET 11.0            | OrderEqual |          0.7390 ns |       0.0072 ns |       0.0099 ns |          0.7554 ns |  0.71 |    0.02 |      - |       - |         - |          NA |
|                        |                      |                      |            |                    |                 |                 |                    |       |         |        |         |           |             |
| SortCheckScanner       | .NET 10.0            | .NET 10.0            | SortCheck  |  8,985,795.8534 ns | 218,247.6769 ns | 298,739.9088 ns |  9,652,539.4531 ns |  1.00 |    0.04 | 23,855 |     373 |  262256 B |        1.00 |
| SortCheckSequence      | .NET 10.0            | .NET 10.0            | SortCheck  |  8,589,203.6458 ns | 370,206.4482 ns | 518,977.7799 ns |  9,882,252.0312 ns |  0.96 |    0.06 | 24,956 |     390 |  262216 B |        1.00 |
| SortCheckUlong         | .NET 10.0            | .NET 10.0            | SortCheck  |  5,313,969.4219 ns |  79,221.5596 ns | 105,758.5156 ns |  5,525,422.5781 ns |  0.59 |    0.02 | 40,338 |     630 |  262216 B |        1.00 |
| SortCheckVector        | .NET 10.0            | .NET 10.0            | SortCheck  |  5,497,113.6268 ns |  90,478.6911 ns | 123,848.2641 ns |  5,789,590.9180 ns |  0.61 |    0.02 | 38,994 |     609 |  262216 B |        1.00 |
| SortCheckScanner       | .NET 8.0             | .NET 8.0             | SortCheck  | 11,660,952.2656 ns | 373,648.0080 ns | 559,258.7909 ns | 12,666,377.0703 ns |  1.30 |    0.07 | 18,382 |     287 |  262312 B |        1.00 |
| SortCheckSequence      | .NET 8.0             | .NET 8.0             | SortCheck  |  8,359,196.0648 ns | 199,449.7559 ns | 279,600.7255 ns |  8,823,266.2500 ns |  0.93 |    0.04 | 25,643 |     401 |  262216 B |        1.00 |
| SortCheckUlong         | .NET 8.0             | .NET 8.0             | SortCheck  |  5,377,940.7812 ns |  41,015.1554 ns |  54,754.0591 ns |  5,486,063.4375 ns |  0.60 |    0.02 | 39,858 |     623 |  262216 B |        1.00 |
| SortCheckVector        | .NET 8.0             | .NET 8.0             | SortCheck  |  5,452,198.9219 ns |  52,492.3947 ns |  70,075.8452 ns |  5,599,573.3594 ns |  0.61 |    0.02 | 39,315 |     614 |  262216 B |        1.00 |
| SortCheckScanner       | .NET Framework 4.7.2 | .NET Framework 4.7.2 | SortCheck  | 34,898,515.4667 ns | 405,250.3444 ns | 540,997.6157 ns | 35,779,117.3333 ns |  3.89 |    0.13 |  6,142 |   95.97 |  262168 B |        1.00 |
| SortCheckSequence      | .NET Framework 4.7.2 | .NET Framework 4.7.2 | SortCheck  | 18,666,576.2019 ns | 311,682.8624 ns | 426,635.0561 ns | 19,394,788.2812 ns |  2.08 |    0.08 | 11,483 |     179 |  262168 B |        1.00 |
| SortCheckUlong         | .NET Framework 4.7.2 | .NET Framework 4.7.2 | SortCheck  | 15,128,825.6611 ns | 166,575.7075 ns | 228,010.7278 ns | 15,542,736.7188 ns |  1.69 |    0.06 | 14,169 |     221 |  262168 B |        1.00 |
| SortCheckScanner       | .NET11.0             | .NET 11.0            | SortCheck  |  9,648,986.3147 ns | 443,307.6703 ns | 649,794.6887 ns | 11,066,044.6875 ns |  1.07 |    0.08 | 22,215 |     347 |  262256 B |        1.00 |
| SortCheckSequence      | .NET11.0             | .NET 11.0            | SortCheck  |  8,346,738.3438 ns |  99,609.5366 ns | 132,975.8815 ns |  8,581,202.8125 ns |  0.93 |    0.03 | 25,681 |     401 |  262216 B |        1.00 |
| SortCheckUlong         | .NET11.0             | .NET 11.0            | SortCheck  |  5,297,509.6540 ns | 149,231.0231 ns | 214,022.6919 ns |  5,822,458.3203 ns |  0.59 |    0.03 | 40,463 |     632 |  262216 B |        1.00 |
| SortCheckVector        | .NET11.0             | .NET 11.0            | SortCheck  |  5,321,818.1490 ns | 138,976.9841 ns | 190,233.2806 ns |  5,565,018.5547 ns |  0.59 |    0.03 | 40,278 |     629 |  262216 B |        1.00 |
