# Panel sums: scalar against SIMD

`Telesales.Bench` times `ScalarSums.Of` and `SimdSums.Of` over one day of calls spread across 8 agents.
Both produce the same `Sums`: totals, one tally per agent, and 24 hourly counts. A CsCheck property in `Telesales.Tests` checks that they agree.

Command:

```
dotnet run --project modules/Telesales/bench/Telesales.Bench -c Release -- --filter '*' --job short
```

Machine: Intel Xeon Processor 2.30GHz, 1 CPU, 4 logical and 4 physical cores. .NET SDK 10.0.115, .NET 10.0.15, X64 RyuJIT x86-64-v4. BenchmarkDotNet v0.15.8.

```
Job=ShortRun  IterationCount=3  LaunchCount=1  WarmupCount=3

| Method | Calls   | Mean           | Error          | StdDev        | Ratio | RatioSD | Gen0   | Allocated | Alloc Ratio |
|------- |-------- |---------------:|---------------:|--------------:|------:|--------:|-------:|----------:|------------:|
| Scalar | 100     |       362.7 ns |       257.3 ns |      14.10 ns |  1.00 |    0.05 | 0.0029 |     760 B |        1.00 |
| Simd   | 100     |       486.3 ns |       391.4 ns |      21.45 ns |  1.34 |    0.07 | 0.0029 |     760 B |        1.00 |
|        |         |                |                |               |       |         |        |           |             |
| Scalar | 10000   |    19,401.9 ns |     4,458.8 ns |     244.40 ns |  1.00 |    0.02 |      - |     760 B |        1.00 |
| Simd   | 10000   |     9,200.7 ns |     1,713.7 ns |      93.93 ns |  0.47 |    0.01 |      - |     760 B |        1.00 |
|        |         |                |                |               |       |         |        |           |             |
| Scalar | 1000000 | 2,243,456.1 ns | 1,827,309.4 ns | 100,160.99 ns |  1.00 |    0.06 |      - |     760 B |        1.00 |
| Simd   | 1000000 | 1,121,535.3 ns |   185,109.8 ns |  10,146.49 ns |  0.50 |    0.02 |      - |     760 B |        1.00 |
```

What it shows:

- At 100 calls the SIMD version is slower. The vectors barely fill and the 24 hourly passes cost more than they save.
- From 10,000 calls up, SIMD takes about half the time of the scalar loop.
- The gain is only about 2x because the SIMD version reads the data several times: once for the day total, once per agent, and once per hour of the day. The scalar version reads each call once.
- Neither version allocates per call; the 760 B is the result.
- ShortRun has only 3 iterations, so the error bars are wide, most of all for the scalar run at 1,000,000 calls.
