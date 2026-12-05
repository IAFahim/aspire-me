# Critic E: Performance / Native AOT and ops pragmatist

Stick: a 1 vCPU / 1 GB VPS run by one person. I judge **process count × RSS**, deploy steps, things to back up, and what breaks at 3 a.m. Measured: the PingPong host (silo + API) is **~160 MB RSS**, Postgres **~52 MB** (FACTS.md). The scarce resource is processes, not repos or projects.

## The budget (1 GB VPS)

| Item | Count | Budget |
|---|---|---|
| OS + Docker | 1 | ~200 MB (unverified estimate) |
| Postgres server | **1** | 150-200 MB (shared_buffers 128 MB, max_connections ~40) |
| Platform host: one silo + all HTTP modules | **1** | 250-350 MB |
| Caddy (TLS reverse proxy) | 1 | ~30 MB (unverified) |
| Migrate | one-shot | 0 steady |
| Swapfile | | 1 GB, safety only |

That fits **one** silo; a second costs ~160 MB more, a third does not fit. "One silo per service + one Postgres per service + a broker" is 3×(160+52) + RabbitMQ before the OS: dead on arrival. So the rule: **deploy units are per machine, not per service.** Services are modules inside one host process.

## Q1 Repos: hybrid, monorepo by default
One **platform repo** holds every service that runs in the shared host. Exact rule: *a service gets its own repo only if it ships as its own process on its own cadence (or has an outside consumer / other language); then it talks to the platform only through published Contracts packages and HTTP/events.* Reason: the host composes modules at compile time; a module in another repo means NuGet bump → rebuild host → redeploy per change.

```
platform/
  src/Platform.Host/  Platform.Cli/ (exe "app")  Platform.Migrate/  Platform.AppHost/  Platform.ServiceDefaults/
  src/Platform.Messaging/        outbox + inbox, Npgsql only (~300 lines)
  services/PingPong/  PingPong.Contracts  PingPong.Domain  PingPong.Module
  services/Shop/      Shop.Contracts  Shop.Domain  Shop.Module
  services/Office/    Office.Contracts  Office.Module        (no Orleans)
  db/platform/*.sql  db/pingpong/*.sql  db/shop/*.sql  db/office/*.sql
  tests/  docs/
```
`<Svc>.Module` exposes `AddShop(this IHostApplicationBuilder)` and `MapShop(this IEndpointRouteBuilder)`; the host is a 30-line list of those calls. Architecture test: `Shop.*` may reference `Office.Contracts` only, never `Office.Module/Domain`.

## Q2 CLIs: one AOT executable, one folder per service
CAF014 forces command classes into the executable, so: one `Platform.Cli` with `Commands/Shop`, `Commands/Office`, `Commands/Ops`. Typed HTTP clients live in `<Svc>.Client` libraries; CAF014 does not touch those. The CLI is the **#1 AOT win**: it starts on every invocation, uses only HttpClient + source-gen JSON, zero reflection. A separate-repo service ships its own CLI.

## Q3 Databases: one server, one database per service
- **One Postgres server per machine** (each extra server = +50-200 MB, another upgrade, another backup job).
- **`CREATE DATABASE` per service** with its own role: `platform`, `pingpong`, `shop`, `office`. Gives per-service `pg_dump -Fc shop`, per-service restore, no cross-service joins possible, and **independent Orleans persistence script versions** per DB.
- Orleans **clustering** tables live in `platform` (the host owns them, one cluster). Each Orleans module registers a **named** grain storage on its own DB: `AddAdoNetGrainStorage("shop", o => o.ConnectionString = shopDb)` and `[PersistentState("cart", "shop")]`.
- Connection budget: each Npgsql pool is per connection string, so cap `Maximum Pool Size=8` per module; Postgres backends cost memory each.
- Not schema-per-service: one `pg_dump` cannot restore one service cleanly, and the Orleans tables collide.

## Q4 Cooperation: events through Postgres, no broker process
- Default: **asynchronous events**. Each module writes its event into an `outbox` table in **its own DB in the same transaction** as its state change. A hosted service in the host relays (poll every 1 s + `LISTEN/NOTIFY` wake-up) to subscribers' `inbox` (dedupe on event id). In-process when the subscriber is a module; HTTP `POST /inbox` when it is another process. Zero extra processes, backed up with the DB.
- Sync reads: through the other service's **Contracts interface** (`IShopQueries`), implemented in-process in the host and by an HTTP client when split out. Grain-to-grain calls across services: forbidden.
- No MassTransit (v9 commercial) and no Wolverine (AOT incomplete). **Trigger for a broker:** events must flow between two machines that both process. Then NATS JetStream (single small binary, unverified RSS), not RabbitMQ/Kafka.

## Q5 Versioning
Events: envelope `{id, type, version, occurredAt, data}`; changes additive only; a breaking change is a new type (`shop.order-placed.v2`), published alongside v1 until consumers move. JSON via `JsonSerializerContext` (AOT-safe, also catches drift at compile time). Contracts packages for outside repos use `EnablePackageValidation` + baseline version (ApiCompat). Grain state keeps `[Id]`/`[Alias]` (already in the plan). HTTP `/v1` only when an outside consumer appears.

## Q6 Aspire
**One AppHost per deploy unit** (the platform repo), which also publishes the one Compose file per machine. A split-out repo has its own AppHost and points at the platform by connection string/URL. No per-service AppHost inside the monorepo. Production runs Compose, never the AppHost or dashboard.

## Q7 AOT stance per process (the core of my position)
| Process | Mode | Why |
|---|---|---|
| Silo host | **JIT + ReadyToRun** (not composite), Dynamic PGO (default), DATAS (default since .NET 9), `InvariantGlobalization`, chiseled `aspnet` image | Orleans AOT is unsupported; the one case study needed ~1,500 rd.xml entries to save ~2 s and 15-20 % memory. Starts once per deploy; same-address restarts rejoin at once (verified). Not worth it for one person. |
| Stateless API split out (e.g. Office if ever its own process) | **Native AOT**: `CreateSlimBuilder`, RDG, source-gen JSON, `NpgsqlSlimDataSourceBuilder`, raw SQL | Supported path; smallest RSS and image. |
| CLI | **Native AOT** always | Startup on every call. |
| Migrate | **Native AOT** (Npgsql only), `runtime-deps` chiseled image; `migrate --db shop` or `--all` | One binary for every DB; tiny image. |
| Gateway | **Not .NET**: Caddy | Auto TLS, nothing to maintain. |

Cheap insurance: `<IsAotCompatible>true</IsAotCompatible>` on every Contracts and non-Orleans Module library, so trim warnings fail the build today and splitting a module into an AOT process later is a move, not a rewrite.

Attack on AOT dogma: dropping Orleans or EF just to tick "AOT" trades a ~2 s once-per-deploy startup and ~25-30 MB (15-20 % of 160) for hand-written concurrency and persistence. Steady-state JIT with Dynamic PGO is likely as fast for a long-running server (unverified).
Attack on actor dogma: **Orleans is not for every service.** Office management is relational CRUD with lists, filters and reports; grain storage is opaque blobs with no secondary indexes. Office = Npgsql + SQL (EF Core allowed by ADR in the JIT host, never in an AOT process). Shop: catalog in SQL, cart/stock reservation as grains.

Observability: rotated Docker json-file logs; `dotnet-counters`/`dotnet-trace` over SSH; the (now AOT) Aspire dashboard on 127.0.0.1 only while debugging. Grafana/Prometheus/Loki does not fit 1 GB. External dead-man ping for the backup cron.

## Q8 Adding service N+1
1. `services/Foo/` with `Foo.Contracts` (+ `Foo.Domain` only if it needs actors) and `Foo.Module`.
2. `db/foo/0001_*.sql` (+ Orleans persistence scripts if grains); Migrate learns `--db foo`; AppHost adds `.AddDatabase("foo")`.
3. Host: `builder.AddFoo(); app.MapFoo();`. CLI: `Commands/Foo/`.
4. Architecture-test rule for Foo; events it publishes/consumes in `Foo.Contracts/Events`.
5. Backup script gets `foo`; restore drill run once.
6. **Measure RSS after a load script and update `docs/BUDGET.md`**; CI smoke test fails if host RSS exceeds the budget line.

## Q9 Docs
`docs/PLAN.md` becomes the platform rulebook (UNIVERSAL rules only). Decisions as `docs/adr/NNNN-title.md` (supersede, never edit). One page per service, `services/<Svc>/README.md`: owns DB, routes, events in/out, Orleans yes/no, RSS line. `docs/BUDGET.md`: per-machine process/RAM table with dates of measurement.

## Three strongest attacks on my own position
1. **Shared blast radius and lockstep.** One host means a memory leak in Shop takes Office down, every module ships on one Orleans version, and any module change redeploys all (seconds of downtime, no rolling deploy on one silo). That is real coupling at runtime, which the owner said he does not want.
2. **The budget is mostly estimates.** Only 160 MB and 52 MB are measured; OS, Caddy, a real Shop domain and Postgres under load are guesses. If a real domain pushes the host to 500 MB, the 1 GB VPS fails anyway and the "one process" argument weakens against simply buying a 4 GB box (cheap), where 3 silos fit.
3. **Home-grown outbox/relay is code the owner must own** (retries, poison events, ordering). A Postgres-as-broker is fine at this scale but is exactly the kind of "Common framework" the plan rejected, and its throughput ceiling is untested here.

Sources checked: DATAS default since .NET 9 (learn.microsoft.com/dotnet/standard/garbage-collection/datas); composite R2R recommended only self-contained with tiering off (learn.microsoft.com/dotnet/core/deploying/ready-to-run); ASP.NET Core AOT support table and CreateSlimBuilder (learn.microsoft.com/aspnet/core/fundamentals/native-aot).
