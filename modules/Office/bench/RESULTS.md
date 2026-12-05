# Out-this-week overlap scan: scalar against Vector256

`Overlap.Scalar` and `Overlap.Vectorized` (modules/Office/Office.Core/Overlap.cs) find the leave intervals, as day
numbers, that touch the week `[weekStart, weekStart + 7)`. The vector version compares eight intervals at a time with
`Vector256<int>` and writes the hits from the mask bits; the tail runs the scalar loop. A CsCheck property in
`CoreTests` requires both to return the same indices on random inputs.

Data: random intervals within 200 days of the week, 0 to 14 days long (seed 42), so about 5 % touch the week.

Run once, short job, on a shared machine that other builds were using at the time (load average 8 to 11 on 4 cores),
so the error columns are wide; the ratios are the point.

Command: `cd modules/Office/bench/Office.Bench && dotnet run -c Release -- --filter '*' --job short`

Commit: 2803acd. CPU (`lscpu`): `Intel(R) Xeon(R) Processor @ 2.30GHz`, 4 vCPU, AVX2 and AVX-512 (F, BW, CD, DQ, VL).

```

BenchmarkDotNet v0.15.8, Linux Ubuntu 24.04.5 LTS (Noble Numbat)
Intel Xeon Processor 2.30GHz, 1 CPU, 4 logical and 4 physical cores
.NET SDK 10.0.115
  [Host]   : .NET 10.0.15 (10.0.15, 10.0.1526.53008), X64 RyuJIT x86-64-v4
  ShortRun : .NET 10.0.15 (10.0.15, 10.0.1526.53008), X64 RyuJIT x86-64-v4

Job=ShortRun  IterationCount=3  LaunchCount=1  
WarmupCount=3  

```
| Method     | Intervals | Mean           | Error         | StdDev        | Ratio | RatioSD | Allocated | Alloc Ratio |
|----------- |---------- |---------------:|--------------:|--------------:|------:|--------:|----------:|------------:|
| **Scalar**     | **10**        |       **8.210 ns** |      **4.819 ns** |     **0.2642 ns** |  **1.00** |    **0.04** |         **-** |          **NA** |
| Vectorized | 10        |       5.180 ns |      3.277 ns |     0.1796 ns |  0.63 |    0.03 |         - |          NA |
|            |           |                |               |               |       |         |           |             |
| **Scalar**     | **1000**      |     **832.974 ns** |  **1,190.778 ns** |    **65.2706 ns** |  **1.00** |    **0.10** |         **-** |          **NA** |
| Vectorized | 1000      |     202.617 ns |    210.903 ns |    11.5603 ns |  0.24 |    0.02 |         - |          NA |
|            |           |                |               |               |       |         |           |             |
| **Scalar**     | **100000**    | **391,023.098 ns** | **68,047.187 ns** | **3,729.8959 ns** |  **1.00** |    **0.01** |         **-** |          **NA** |
| Vectorized | 100000    |  30,759.954 ns | 18,622.002 ns | 1,020.7348 ns |  0.08 |    0.00 |         - |          NA |

Reading: at 10 intervals both are a few nanoseconds; at 1,000 the vector scan is about 4 times faster and at
100,000 about 12 times. A database round trip is about 100 µs, so for a real office (tens to hundreds of approved
leaves in a week) the scan is noise either way; it is measured because the ruling asked for SIMD where the data is a
column of numbers, and it has a scalar twin and a property test.
