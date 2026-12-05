# Benchmarks

Every number here was measured on this machine: Intel Xeon 2.30GHz, 4 vCPU (AVX2 and AVX-512), .NET 10.0.15,
RyuJIT x86-64-v4, BenchmarkDotNet 0.15.8, short job (3 iterations). The machine is shared, so read the ratios and
the orders of magnitude, not the last digit. Each module's `bench/RESULTS.md` has the full table and the command.

| Module | What is timed | Size | Scalar | SIMD | SIMD / scalar | Allocated |
|---|---|---:|---:|---:|---:|---:|
| Office | Who is out this week: leave intervals that touch a 7-day window | 1,000 | 833 ns | 203 ns | 0.24 | 0 B |
| Office | same | 100,000 | 391 µs | 30.8 µs | 0.08 | 0 B |
| Telesales | Today's panel: totals, per-agent tallies, 24 hourly counts | 10,000 calls | 19.4 µs | 9.2 µs | 0.47 | 760 B |
| Telesales | same | 1,000,000 calls | 2.24 ms | 1.12 ms | 0.50 | 760 B |
| Directory | Effective groups of one user through nested groups | 1,000 groups | 38.1 µs | none | | 123 KB |
| Directory | LDAP filter `(&(objectClass=user)(memberOf=*)(mail=u*@plat.local))` | 10,000 entries | 2.73 ms | none | | 7.0 MB |

## What the numbers mean

- **SIMD where the data is a column of numbers.** Office's overlap scan compares eight `int` intervals per
  `Vector256` instruction; Telesales sums call durations and buckets with vectors. Each SIMD method has a scalar twin
  and a CsCheck property test that both return the same answer on random input, so the fast path is checked
  against the plain one.
- **No SIMD where it would not help.** Directory work is walking small records and strings. A vector form would
  add code and gain nothing, so there is none.
- **Below the noise floor.** One Postgres round trip on this machine is about 100 µs. For a real office (hundreds
  of leaves) or a real sales floor (thousands of calls a day) every pure function above finishes before the
  database answers. The benchmarks prove that the pure core is never the bottleneck; they do not make the
  service faster end to end.
- **Allocation.** The Office scan allocates nothing. Telesales allocates one fixed result (760 B) whatever the
  input. The Directory filter allocates about 0.7 KB per entry through LINQ; that is the first thing to tune if a
  directory grows past tens of thousands of entries.

## End to end, from the recorded tour

`docs/TOUR-ALL.md` runs the real host in Production against Postgres 18.6 in Docker. One line from it:
`plat pingpong players rally ada --hits 21` reported 9.2 and 9.8 ms per hit in two runs. Each hit is an HTTP call, an Orleans grain
call and a Postgres write; that figure is the whole path, not the pure core.

## Run them

```
dotnet run --project modules/Office/bench/Office.Bench -c Release -- --filter '*' --job short
dotnet run --project modules/Telesales/bench/Telesales.Bench -c Release -- --filter '*' --job short
dotnet run --project modules/Directory/bench/Directory.Bench -c Release -- --filter '*' --job short
```
