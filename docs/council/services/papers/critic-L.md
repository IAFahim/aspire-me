# Critic L: performance, transport, caching

Lens: speed where it is real, honesty where it is not. Every number below was measured on this box: Intel Xeon (Sapphire Rapids class, model 173) @ 2.3 GHz, 4 vCPU under KVM, 15 GB RAM, Ubuntu 24.04, .NET SDK 10.0.115 / runtime 10.0.15, RyuJIT x86-64-v4. Flags include avx2, fma, bmi2, sha_ni, vaes, gfni, avx512f/bw/vl/dq/vbmi/vbmi2/vnni/fp16/bf16 and amx. Servers ran on CPUs 0-1 and load generators on CPUs 2-3.

## Decisions

1. **HTTP/3 goes at the edge, in Caddy.** Caddy already terminates TLS in the plan and serves h3 by default. Kestrel stays HTTP/1.1 + HTTP/2 on loopback. In Kestrel, QUIC needs libmsquic, TLS 1.3, a non-self-signed certificate for browsers, and IPv6 dual-mode sockets. Neither official aspnet:10.0 image ships libmsquic. Kestrel h3 is a supported option (`Http1AndHttp2AndHttp3` plus `UseHttps`) for a host with no proxy in front. Behind a loopback proxy it buys nothing.
2. **Do not adopt GenHTTP. Keep Kestrel and minimal APIs.** GenHTTP 11.3.0 is mature and pleasant. Its Kestrel engine is Kestrel with an extra layer, and it measured the same or slower. Its own engine would not bind on this IPv6-less kernel, even to 127.0.0.1. A framework-free core already makes the HTTP door replaceable, so a second door is cost without gain.
3. **Redis/Valkey: not now.** Use HybridCache L1 (in-process) only, for read-mostly data. Add an L2 when there is a second host, not before. Never cache an authorization decision past its revocation. Role lookups are cached with a short TTL (30 s) and are removed by tag on every membership, OU or policy write. Logon and password checks always go to the database.
4. **Realtime for multiple hosts uses Postgres LISTEN/NOTIFY, not Redis pub/sub.** A5 already says this. The server already exists, and events are small invalidation hints.
5. **SIMD only where the data is a column of numbers.** Use it for dashboard sums and date-overlap scans. Everything else is I/O bound or already ns-cheap. PBKDF2 is the real CPU hog, it is slow on purpose, and OpenSSL already uses SHA-NI for it.

## Measured

**HTTP/3, Kestrel direct.** Spike: `/tmp/critic-L/kestrel`, with libmsquic 2.6.4 .deb from packages.microsoft.com extracted locally via `LD_LIBRARY_PATH`.
- `QuicListener.IsSupported=False`. MsQuicApi reason: **"OS does not support dual mode sockets."** This kernel (6.18, Firecracker) has no IPv6 at all, so `socket(AF_INET6)` fails with errno 97. Kestrel silently fell back to h1/h2 and sent no Alt-Svc. The HTTP/3 HttpClient request failed.
- So Kestrel h3 **cannot be proven here**. It is an environment limit, not a .NET one.

**HTTP/3, Caddy edge.** `caddy:2` with `tls internal` and `reverse_proxy 127.0.0.1:5080`, probed with `alpine/curl-http3` (quiche):
```
curl -sk --http3-only https://localhost:8443/hello
HTTP/3 200 · via: 1.1 Caddy · server: Kestrel · {"message":"Hello, World!"}
(h2 response) alt-svc: h3=":8443"; ma=2592000
```
Caddy served HTTP/3 to the client and plain HTTP to Kestrel. This proves Decision 1 end to end.

**Hello-world JSON over HTTP/1.1, keep-alive.** Command: `bombardier -c 128 -d 10s` with the server pinned to 2 cores. Each figure is the average of 2 runs.

| Server | req/s | p50 | p99 |
|---|---:|---:|---:|
| Kestrel minimal API, source-gen JSON | ~161,000 | 0.69 ms | 2.6-2.9 ms |
| GenHTTP 11.3 on Kestrel engine, logging off | ~147,000 | 0.71 ms | 4.2-4.4 ms |

Run-to-run noise was ±10%. A trap: GenHTTP logs every request at Info by default. With logging on it ran at about 70k req/s and wrote 8 M log lines in 40 s. Turn it off with `.Logging(NullLoggerFactory.Instance, false)`.

**Cache latency.** Sequential, 20k operations, Postgres 18.6 and Valkey 9.2.1 in local containers:

| Path | p50 | p99 |
|---|---:|---:|
| Postgres PK lookup (Npgsql 10.0.4) | 98 µs | 151 µs |
| Valkey GET (SE.Redis 3.5.0) | 41 µs | 87 µs |
| HybridCache L1 hit (string[]: deserialized copy) | 1.8 µs | 6.5 µs |

On one machine, Redis saves about 57 µs per lookup over Postgres. L1 saves about 96 µs. The second cache server is not where the win is.

**Hot paths.** BenchmarkDotNet 0.15.8, `--job short`; full table in `/tmp/critic-L/bench/BenchmarkDotNet.Artifacts/results/Hot-report-github.md`.

| Method | Mean | Alloc |
|---|---:|---:|
| TypeId encode (UUIDv7 to 26-char Crockford, scalar UInt128) | 21 ns | 0 |
| Sum of 100k call durations, scalar loop | 26.0 µs | 0 |
| Same, `TensorPrimitives.Sum<int>` | 2.1 µs (12x) | 0 |
| Out-this-week over 1,000 leaves, scalar | 515 ns | 0 |
| Same, Vector256 compare + popcount | 146 ns (3.5x) | 0 |
| Leaderboard top-10 of 10k, PriorityQueue | 73 µs | 160 B |
| PBKDF2-SHA256, 600k iterations | **120 ms** | 56 B |

## Honest limits

- **I/O bound, so SIMD is pointless:** effective-policy merge (an OU path of fewer than 10 levels), LDAP filter evaluation (bounded at 500 entries, so per-entry work is nanoseconds against a database fetch of about 100 µs), "next lead" (`SKIP LOCKED` round trip), leaderboard (lives in an Orleans grain and is updated on write; sort only when a score changes).
- **TypeID** at 21 ns is already roughly 5,000x below one database round trip. A SIMD base32 would be a curiosity. Write it scalar and allocation-free, keep the benchmark, and stop there.
- **PBKDF2** caps logons at about 8/s per core, which is the design. The plan's "at most two hashes at a time" means one host can hit about 16 logons/s at its ceiling. Put that in `docs/BUDGET.md`. Do not "optimize" it.
- **`TensorPrimitives.Sum<int>` accumulates in int and wraps on overflow.** Sum `long` or `double`, or convert first.
- **Dashboard aggregates** belong in SQL (`count`/`sum ... filter`) over an index on `(at)`. SIMD in C# helps only if rows are already in memory. A 12x win on 26 µs saves less than one Postgres round trip.
- I measured HTTP/1.1 only. No h2load was available, and h3 is not runnable in Kestrel here. A 2-core loopback benchmark says nothing about a 1 vCPU VPS behind Caddy.
- **HybridCache L1 is per process.** In 10.x, `RemoveByTagAsync` does not reach other hosts' L1. That is a second reason to wait for a second host before adding L2, and then to keep L1 TTLs short.

## Exact facts the builder needs

- **Kestrel h3, only if ever exposed directly:** `ListenOptions.Protocols = HttpProtocols.Http1AndHttp2AndHttp3; UseHttps(cert)`. Install `libmsquic` ≥ 2.2.2 (current 2.6.4) from packages.microsoft.com; it depends on libssl3 and libnuma1. A custom image layer is needed. Alt-Svc is added automatically. AOT or trimmed apps need `<Http3Support>true</Http3Support>` (a .NET 10 breaking change). The host must have IPv6 enabled.
- **Caddy:** h3 is on by default. Open **UDP 443** in the firewall and in Compose (`"443:443/udp"`).
- **If an L2 is added later,** pin these:
  - `Aspire.Hosting.Redis` 17.0.1 (or `Aspire.Hosting.Valkey` 17.0.1; both exist)
  - `Microsoft.Extensions.Caching.Hybrid` 10.11.1, the net10.0 line that matches Http.Resilience 10.11.1 (11.0.x is the next line)
  - `Microsoft.Extensions.Caching.StackExchangeRedis` 10.0.15
  - `StackExchange.Redis` 3.5.0
  - Images `valkey/valkey:9` or `redis:8`
- **HybridCache use:** cache immutable sealed records marked `[ImmutableObject(true)]` to skip the copy on every hit. Key format `dir:roles:{usr_…}` with tags `user:{id}` and `ou:{id}`. TTL 30 s, L1 30 s.
- **SIMD:** `System.Numerics.Tensors` 10.0.15. Use `Vector256`/`Vector512` with `IsHardwareAccelerated` checks and a scalar tail. Every SIMD method needs a scalar twin and a property test that they agree.
- **Benchmarks:** `BenchmarkDotNet` 0.15.8 in `bench/Platform.Bench`, never referenced by product code.
  - Local full run: `dotnet run -c Release --project bench/Platform.Bench -- --filter '*' --exporters github`
  - CI smoke run: `--job dry` (or `--job short --filter '*TypeId*'`), not gated on timings.
  - Copy `BenchmarkDotNet.Artifacts/results/*-report-github.md` into `docs/BENCH.md` with the commit and the `lscpu` model line.
- **GenHTTP**, if anyone revisits it: version 11.3.0 (10 Nov 2026), net10.0/net11.0, Kestrel engine package `GenHTTP.Core.Kestrel`. Its internal engine needs IPv6.
