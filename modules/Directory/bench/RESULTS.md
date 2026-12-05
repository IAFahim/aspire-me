# Directory: effective groups and LDAP filters

`Directory.Bench` times the two pure functions the Directory runs on every sign-in and every LDAP search.

- `Membership.Reach` walks nested groups upward from one user, breadth first, and returns every group the user is in, directly or through other groups. The graph is a random tree of N groups (each group is a member of one earlier group, seed 42) and the user is a direct member of up to three of them.
- `Filter.Matches` evaluates `(&(objectClass=user)(memberOf=*)(mail=u*@plat.local))` against N entries shaped like the ones the LDAP door serves.

There is no SIMD version: both are pointer-chasing over small records, not wide arithmetic, so a vector form would add code without a gain.

Command: `dotnet run --project modules/Directory/bench/Directory.Bench -c Release -- --filter '*' --job short`

Machine: Intel Xeon Processor 2.30GHz, 4 vCPU, .NET 10.0.15, X64 RyuJIT x86-64-v4, BenchmarkDotNet v0.15.8. Load average about 1.5 at the time.

| Method          | Groups | Mean         | Error         | StdDev       | Gen0    | Gen1    | Gen2    | Allocated  |
|---------------- |------- |-------------:|--------------:|-------------:|--------:|--------:|--------:|-----------:|
| **EffectiveGroups** | **10**     |     **758.4 ns** |      **70.26 ns** |      **3.85 ns** |  **0.0095** |       **-** |       **-** |    **2.59 KB** |
| **EffectiveGroups** | **1000**   |  **38,104.5 ns** |   **4,230.59 ns** |    **231.89 ns** |  **0.4272** |  **0.0610** |       **-** |  **122.56 KB** |
| **EffectiveGroups** | **10000**  | **700,757.1 ns** | **780,707.73 ns** | **42,793.23 ns** | **41.0156** | **41.0156** | **41.0156** | **1275.83 KB** |

| Method  | Entries | Mean        | Error     | StdDev    | Gen0    | Allocated |
|-------- |-------- |------------:|----------:|----------:|--------:|----------:|
| **Matches** | **100**     |    **24.86 μs** |  **15.84 μs** |  **0.868 μs** |  **0.2747** |  **76.29 KB** |
| **Matches** | **10000**   | **2,727.20 μs** | **763.56 μs** | **41.853 μs** | **23.4375** | **7005.2 KB** |

Reading: `Reach` builds a lookup over every edge on each call, so its cost grows with the size of the forest, not with how deep the user sits. A user in a 1,000-group forest resolves in about 38 µs, so the 30-second identity cache in the host is a convenience, not a necessity. Filter evaluation costs about 0.27 µs and 0.7 KB of short-lived garbage per entry; a 10,000-entry search takes under 3 ms. The allocation comes from LINQ in `Filter.Values` and is the first thing to tune if a directory grows past tens of thousands of entries.
