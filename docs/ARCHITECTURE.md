# Many services, one platform: architecture

Status: **decided 2026-12-05** by a five-critic debate (two rounds) and a three-judge council. The full record is in [council/DEBATE.md](council/DEBATE.md). This document is the rulebook for every service Dev builds after PingPong: a shop, office management software and whatever comes next. [PLAN.md](PLAN.md) remains the rulebook for the inside of one module (skeleton, Orleans, Postgres, deploy); where the two disagree, this document wins.

"Navtive IOT" in the request was read as **Native AOT** (ahead-of-time compiled native executables).

Tags as in PLAN.md: **RULE** is done every time; **TRIGGER** is done only when its named condition happens.

---

## 0. The idea in one paragraph

Decoupling lives in **contracts, data ownership and dependency rules**, not in repos, executables or processes. On one or two small machines run by one person, the scarce resource is **processes and Postgres connections**, not projects or folders. So every service is a **module**: its own folder, its own contracts, its own database, its own commands, its own tests, and compiler-enforced rules about what it may touch. Modules run together in **one host process per machine**. A module can leave (its own process, machine or repo) as a mechanical move, because the three things that make it portable are in from day one: it is reached only through **facades in its Contracts**, it talks in **JSON events**, and it owns **its own database**.

---

## 1. The verdicts on Dev's questions

| Question | Verdict |
|---|---|
| Separate repo per service? | **No. One platform monorepo** for everything that runs in the shared host. A module leaves only on a concrete trigger (section 2). |
| Separate CLI per service? | **No. One Native AOT CLI.** Each module owns its command source in `modules/<X>/cli/`; the CLI compiles it in. A second executable only for a different audience or credential set. |
| Separate database? | **Yes: one database per module, on one Postgres server per machine**, with per-module roles. Never shared tables, never cross-database queries. Not one Postgres server per service (memory). |
| How do they work together while decoupled? | **Synchronous: facade interfaces** in the other module's Contracts, called in process. **Asynchronous: JSON events through a transactional outbox**, built only when the first real consumer exists. No cross-module grain calls, no broker. |
| How do plan docs change? | This file is the platform rulebook; decisions become short immutable ADRs in `docs/adr/`; each module gets a README with what it owns. PLAN.md keeps the one-module rules. |
| Native AOT? | **At the edges, honestly.** CLI, migrate, any extracted non-Orleans service: Native AOT. The Orleans host: JIT, because Orleans 10.4 is not AOT ready (it built and then crashed at startup when tried). |

---

## 2. Repos

**RULE: one platform monorepo.** All of Dev's modules live in it, share one `Directory.Packages.props` (one Orleans version, one Aspire version, one .NET), one CI, one AppHost. A dependency upgrade is one PR, not N.

**RULE: when a new product is created, its first ADR answers "could this ever ship to someone who isn't me?"** A "yes" does **not** create a repo. It marks the module **extraction-ready**: no Orleans unless an ADR justifies actors, JSON events only, facades only, and a CI job that publishes the module alone as a Native AOT host (the spike in section 11 shows the shape).

**TRIGGER: a module moves to its own repo** only when one of these is concretely true:
- a named outside consumer (another person's code calls it),
- a real customer, licence or on-prem install for it alone,
- another language,
- it already runs as its own process and its release cadence has hurt the others.

Then: `git subtree split` (keeps history), its Contracts become a NuGet package with SemVer and `EnablePackageValidation`, its facades get HTTP implementations, it gets its own CLI (a `plat <module>` call can exec `plat-<module>` from PATH), and its database moves with `pg_dump`/`pg_restore`.

Rejected: repo per service from day one (N pipelines, N upgrade PRs, publish-then-bump for every contract change, failures at run time instead of compile time; see the debate), git submodules (PLAN.md section 10).

---

## 3. Layout

```
aspire-me/                       the platform monorepo (rename is Dev's call, section 13)
  global.json  Directory.Build.props  Directory.Packages.props  .editorconfig
  Platform.slnx                  everything;  modules/<X>/<X>.slnf  just one module
  src/
    Platform.Modules/            IModule + AddModule/MapModule. The whole shared kernel.
    Platform.Host/               the one process: Orleans silo + HTTP API. Composition root. JIT.
    Platform.Cli/                the one CLI (Native AOT). Compiles modules/*/cli/**/*.cs.
    Platform.Migrate/            one-shot schema step: --db <module> | --all.
    Platform.AppHost/            Aspire: dev run + Compose publish. Never in production.
    Platform.ServiceDefaults/    OpenTelemetry, health, resilience.
  modules/
    PingPong/
      PingPong.Contracts/        DTOs, facades, events, JSON context. No packages. IsAotCompatible.
      PingPong.Domain/           grains and grain state (only modules whose state earns actors).
      PingPong.Module/           IModule implementation: services, endpoints, storage. Internals stay internal.
      cli/                       command classes, compiled into Platform.Cli.
      db/migrations/             this module's own SQL.
      tests/
      README.md                  owner table (section 10).
    Shop/                        same shape.
    Office/                      no Domain project: plain Npgsql, no Orleans.
  db/
    orleans/                     the ONE copy of the Orleans scripts, matching the one Orleans package version.
    platform/                    provisioning: databases and roles. The only place the superuser is used.
  tests/Platform.ArchitectureTests/
  deploy/  docs/  scripts/
```

**RULE: `Platform.Modules` is the entire shared kernel**: one interface and two extension methods (about 50 lines; see `spikes/modular-host/src/Platform.Modules/IModule.cs`). Rule of two: nothing else goes into shared code until two real modules need it. No "Common" library (PLAN.md section 7 still holds).

**RULE: modules are composed explicitly**, with static abstract interface members:

```csharp
public interface IModule
{
    static abstract string Name { get; }
    static abstract void AddServices(IHostApplicationBuilder builder);
    static abstract void MapEndpoints(IEndpointRouteBuilder endpoints);
}

builder.AddModule<PingPongModule, WebApplicationBuilder>()
       .AddModule<ShopModule, WebApplicationBuilder>();   // service N+1 = one line here...
app.MapModule<PingPongModule>()
   .MapModule<ShopModule>();                              // ...and one line here
```

No assembly scanning, no reflection, AOT safe. (A `List<IModule>` cannot be written: CS8920. That is a feature.)

**RULE: `Platform:Modules=shop,office`** limits which modules a process runs (slim dev runs, tests, a later split into a second process). Unset means all. The host sets `ValidateOnBuild`, so a module whose dependency is switched off **refuses to start** instead of failing on the first request (verified in the spike).

---

## 4. Dependency rules (enforced by the architecture test over compiled assemblies)

| Project | May reference | Must not reference |
|---|---|---|
| `<X>.Contracts` | nothing (base library) | any package, any other project |
| `<X>.Domain` | Orleans SDK/Runtime | any `*.Contracts` (stored state never uses DTOs, PLAN.md section 2), any other module |
| `<X>.Module` | `Platform.Modules`, own Contracts and Domain, **other modules' Contracts** | other modules' `Module` or `Domain` |
| `Platform.Cli` | `*.Contracts`, ConsoleAppFramework | any `Orleans.*`, any `*.Module`, any `*.Domain` |
| `Platform.Host` | everything it composes | |

Plus, as test rules:
- **No cross-module grain calls.** A grain interface of module Y is never resolved from module X. (It would make X an Orleans client of Y forever and block Y from ever leaving the process or becoming AOT.)
- **Each module reaches only its own database**: an `internal sealed class ShopDb(NpgsqlDataSource)` type that no other module can name, rather than a key string anyone can type.
- **Grain types have explicit identities**: `[GrainType("pingpong.player")]`. The storage key includes the grain type string, so a class rename or two modules' `OrderGrain`s would otherwise orphan or collide with stored state.

---

## 5. Databases

**RULE: one Postgres server per machine. One database per module. Nothing else.**

| Database | Owner | Holds |
|---|---|---|
| `platform` | the host | Orleans clustering (membership) and, when needed, reminders |
| `pingpong`, `shop`, ... | that module | its own tables, its outbox (section 6), and for grain modules its Orleans grain-state table |

Why a database and not a schema per module: the Orleans scripts create **unqualified** table and function names (`OrleansQuery`, `writetostorage`), so they cannot live twice in one database; and `pg_dump -d shop` / `pg_restore` work per module only with a database per module.

**RULE: roles, from one provisioning script in `db/platform/`** (the only thing that ever logs in as the superuser):
- `<m>_owner` (NOLOGIN) owns every object; `<m>_migrate` (LOGIN) runs migrations **after `SET ROLE <m>_owner`** (otherwise the tables are owned by the migrate role and default privileges never apply: found by running it); `<m>_app` (LOGIN) gets read/write only.
- `REVOKE CONNECT ON DATABASE <m> FROM PUBLIC` (new databases let any role connect otherwise: found by running it) and `GRANT CONNECT` to that module's roles only.
- Passwords are generated by the script into `.env`, never reused and never committed.
- **Done for PingPong (2026-12-05).** Until step 3 brings `db/platform/`, `PingPong.Migrate` does the provisioning: it is the only process given the admin login, creates `pingpong_owner` and `pingpong_app`, hands every existing object to the owner, applies migrations after `SET ROLE pingpong_owner`, and grants the app read/write on data only (not on `OrleansQuery`, the SQL text Orleans executes, nor `schema_migrations`). The host connects as `pingpong_app` and refuses to start outside Development as a superuser, a role creator or the database owner. Proved by `tests/PingPong.Tests/PostgresTests.cs` (run by `scripts/smoke-postgres.sh` in CI): as `pingpong_app`, `CREATE TABLE`, `DROP TABLE OrleansStorage`, `UPDATE OrleansQuery`, `DELETE FROM schema_migrations` and `CREATE ROLE` all fail; as `postgres` they all succeeded.
- Inside one host process the roles are a **guardrail, not a security boundary** (the process holds every password). They stop accidents; the dependency rules stop design mistakes.

**RULE: Orleans in one host.**
- One cluster per machine, one `ServiceId` and `ClusterId` for the host. **`ServiceId` is per cluster, not per module**, and it is part of every stored grain row: changing it later makes all stored state invisible (verified: rows written as `pingpong` read back as 0 rows under another ServiceId). Treat it as a frozen identifier once data exists.
- Clustering on the `platform` database; **one named grain-storage provider per grain module**, pointing at that module's database: `AddAdoNetGrainStorage("shop", ...)` and `[PersistentState("cart", "shop")]`.
- `db/orleans/` holds one copy of the Orleans scripts. The one host loads one Orleans version, so every grain module database runs the same script version; Migrate applies the persistence script to each grain module database and the clustering script to `platform`.
- **Add a unique index to `OrleansStorage`** (as a new migration, never by editing the copied script): the stock table has no unique key, and two concurrent first writes of the same grain both succeed and leave two rows, silently losing one (found by running it). **Done (2026-12-05):** `db/migrations/0004_orleans_storage_one_row_per_grain.sql`. Before: two overlapping first writes both returned version 1 and left 2 rows. After: the second waits for the first and fails with a unique violation, 1 row. Needs Postgres 15+ (`NULLS NOT DISTINCT`). The migration refuses to run, and says why, if a database already holds duplicates.

**RULE: connection budget.** Npgsql pools are per connection string. `Maximum Pool Size` about 4 per module, `Minimum Pool Size=0` so idle modules hold nothing; Postgres `max_connections` about 4 x modules + 10. Measure and record (section 9).

**RULE: never** `dblink` or `postgres_fdw`, never a query across databases, never a write into another module's database, never a table two modules both write.

**Backups and restores.**
- Nightly `pg_dump` per database, copied off the machine (PLAN.md section 5).
- **Restore = stop the host, restore one database, start the host.** A restart on the same address rejoins at once (PLAN.md section 6), so this costs seconds. Nobody may claim "restore one module while the others run" until a per-module drain switch exists and has been drilled.
- Per-database dumps are taken one after another and are not consistent with each other. For "put everything back to 03:00", a base backup plus WAL archiving restores every database to one instant (its memory and disk cost on a 1 GB box is unverified).

---

## 6. How modules work together

**RULE: synchronous questions go through a facade.** Module Y publishes an interface in `Y.Contracts` (`IShopCatalog`), implements it with an internal class in `Y.Module`, and registers it. Module X depends on the interface only. Today it is an in-process call (no serialization, no network: as fast as a method call can be). When Y leaves the process, the same interface gets an HTTP implementation and X does not change.

**RULE: no event infrastructure until the first real consumer.** Today no module consumes another module's events. Every design for a home-grown event pipeline is unproven code whose bugs lose data silently, and code with no caller doesn't get tested. So the outbox, dispatcher, inbox and checkpoints are built by the ADR that names the first consumer, and not before.

**RULE (free now): event shapes.** Events are records in the producer's Contracts, named `<module>.<event>.v<n>` (`shop.order-placed.v1`), with an `EventId` from `Guid.CreateVersion7()` (time-ordered, index friendly) and a source-generated `JsonSerializerContext`. JSON on the wire, never the Orleans serializer, so a consumer never needs Orleans.

**RULE (free now): a module whose facts others will plausibly need** (Shop's orders) writes its state in a way an outbox row can join from its first commit (below). Outbox history cannot be backfilled later.

**When the first consumer arrives** (its ADR settles the details and spikes them):
- **Write side: a real same-transaction outbox.** A SQL module inserts the outbox row in the transaction that changes its rows. A grain whose facts are published persists **its own row with raw Npgsql** (`UPDATE ... WHERE version = @v; INSERT INTO outbox ...; COMMIT`) instead of `IPersistentState`; the grain stays the single writer and in-memory cache. The **version check is mandatory**: Orleans does not guarantee a single activation during failures. This keeps stuck events visible to `SELECT count(*) FROM outbox WHERE ...` at 3 a.m. (Judges 1 and 2; Judge 3 dissented for a `PendingEvents` list inside grain state, see the debate.)
- **Read side: consumers own their position.** One in-process dispatcher; each consumer keeps its checkpoint and an inbox (idempotent by `EventId`) **in its own database**, in the same transaction as its own change. No login ever writes into another module's database.
- **Ordering hazard:** Postgres sequence values are not assigned in commit order, so a reader paging `id > cursor` permanently skips a row that commits late (found by running it). The ADR picks one fix and proves it: a single-writer relay that assigns positions under an advisory-lock leader, or a commit-order-safe read.
- **Restore hazard:** the day any consumer checkpoints positions, restoring a producer rewinds its positions. Add a feed epoch (or bump positions past every checkpoint) on restore, and drill it.
- **No broker.** Add NATS JetStream only when two machines both process events. Not MassTransit v9 (commercial licence since v9) and not Wolverine (its Native AOT support is still landing).

**Banned:** cross-module grain calls, cross-database reads or writes, shared tables, synchronous call chains where a module calls a module that calls a module (make the second hop an event).

---

## 7. Versioning

- **Inside the repo the compiler is the versioning tool.** Rename a DTO field and every caller breaks at build time.
- **Grain state**: stable `[Id]`s and `[Alias]`es, binary Orleans storage serializer (PLAN.md section 5). Frozen identifiers per module: `ServiceId`, `[GrainType]` names, storage provider names, event names. Listed in the module README.
- **Events**: additive changes only within a version. A breaking change is a new `.v2` type, published alongside `.v1` until every consumer has moved.
- **TRIGGER: a contract leaves the repo** (outside consumer or extracted module): Contracts become a NuGet package with SemVer and `EnablePackageValidation` against the last release, routes get `/v1`, `openapi.json` and the event schemas are committed and diffed in CI.

---

## 8. Native AOT and speed, per process

| Process | Mode | Evidence |
|---|---|---|
| Platform host (Orleans silo + API) | **JIT**. Request Delegate Generator and source-generated JSON on anyway. ReadyToRun optional. | Orleans 10.4 is not Native AOT ready: its own PR #11513 says "without claiming end-to-end AOT support"; an AOT build of this host **built and then crashed at startup** (`FileNotFoundException: Orleans.Reminders`). ReadyToRun on 1 CPU: first ping 0.81 s vs 1.24 s, image 19 to 44 MB, about +10 MB RSS: a small win, not a lever. |
| CLI | **Native AOT** (done on this branch) | 6.9 MB native binary; 8-17 ms per command vs 130-170 ms under JIT, measured here. |
| Migrate | Native AOT when convenient | Publishes AOT with zero warnings (measured by the council, 11.7 MB). Not switched yet because its container image would change. |
| Extracted non-Orleans module | **Native AOT** host | Spike: two modules, 10 MB binary, **19 MB RSS**, zero warnings. |
| Gateway | Caddy (TLS, reverse proxy), not .NET | |

Rules that keep the AOT door open:
- **`IsAotCompatible`** on every Contracts project and every non-Orleans module, so the trim/AOT analyzers fail the build on reflection.
- **`EnableRequestDelegateGenerator`** in every project that maps endpoints, not only the host: the generator runs per project, and a module library that maps endpoints without it produces IL2026/IL3050 under AOT (found in the spike).
- **`AddProblemDetails()`** in any slim-builder host: without it `TypedResults.ValidationProblem` throws at run time under Native AOT even though the publish had zero warnings (found in the spike). Zero warnings is not proof; **run the native binary** (CI does, section 12).
- **EF Core is not used in AOT processes** (Microsoft: "highly experimental ... recommend against deploying EF NativeAOT applications in production"). Default data access is raw Npgsql. EF Core is allowed in the JIT host only by ADR.
- **Not every module needs Orleans.** Actors earn their place for many small independent stateful things with hot state (players, carts). CRUD over tables (office management) is plain Npgsql, and is then AOT-ready if it ever leaves.
- **GC**: on a 1 vCPU machine .NET always uses workstation GC, so Server GC/DATAS tuning is moot there; set `GCHeapHardLimit` so the host can't take the machine down.

"Fast as hell" on this hardware means: one warm process with in-process module calls, no network hops between modules, no broker, reflection-free endpoints and JSON, and native tools at the edges. Not an Orleans AOT port that needs about 1,500 hand-kept runtime directives (the one public case study).

---

## 9. Machine budget

| Item | Count per machine | Memory |
|---|---|---|
| OS + Docker | 1 | about 200 MB (estimate) |
| Postgres server | **1** | 52 MB idle measured; 150-200 MB budget with buffers and connections |
| Platform host (all modules) | **1** | 160 MB measured for PingPong alone; budget 250-350 MB |
| Caddy | 1 | about 30 MB (estimate) |

So a 1 GB machine fits **one** silo; a second costs about 160 MB more; a third does not fit. That is why deploy units are **per machine, not per service**.

**RULE (from module #2): `docs/BUDGET.md`**: after each module lands, measure host RSS and Postgres connections under a small load script and record them, dated. A CI smoke check fails when the host goes over its line.

**Growing to a second machine.** A second machine cannot join the cluster over the internet (silos need two-way TCP, and are evicted about 15 s after failed probes: PLAN.md section 6). So growth to two machines is: pick a module, run it as its own process there (its own AOT host if it has no grains, or its own one-silo cluster if it has), switch its facades to HTTP, move its database, and add a broker only if both machines now process events. The facade, JSON-event and database-per-module rules exist so that this is a move, not a rewrite.

---

## 10. Adding service N+1 (checklist)

1. **ADR** in `docs/adr/`: what the module owns, grains or plain SQL, which other modules' facades it uses, and the "could this ship to someone else?" answer.
2. Create `modules/<X>/` with `<X>.Contracts`, `<X>.Module`, `<X>.Domain` (only with grains), `cli/`, `db/migrations/`, `tests/`, `README.md`. Copy PingPong's shape; a `dotnet new` module template only from module #4 (a template copied from one example encodes that example's accidents).
3. Provisioning: add the database and its three roles in `db/platform/`; add the connection string and pool size.
4. Grain module: `[GrainType("<x>.<grain>")]` on every grain, a named storage provider on its database.
5. Host: one `AddModule<XModule, WebApplicationBuilder>()` line and one `MapModule<XModule>()` line. AppHost: one `AddDatabase`.
6. CLI: commands in `modules/<X>/cli/`, one `app.Add<XCommands>("<x>")` line in `Platform.Cli/Program.cs`.
7. Architecture test: the rules in section 4 apply by naming convention; add a rule only for a new dependency edge.
8. Backup line, a restore drill of that database, an RSS and connection line in `BUDGET.md`.
9. If extraction-ready: the CI job that publishes it alone as an AOT host.

Module README (one page): what it owns (database, tables, grain types), its frozen identifiers, the facades it offers and uses, the events it publishes and consumes, how to restore it.

---

## 11. Proofs on this branch

Run, not just written:

- **The PingPong CLI is now Native AOT clean.** Before: the publish failed with six IL2026/IL3050 errors (reflection JSON). Now: `PingPong.Contracts/ContractsJson.cs` (source-generated JSON for every DTO) is used by the CLI and by the host; the CLI sets `PublishAot`; Contracts sets `IsAotCompatible`; the host uses the Request Delegate Generator. Verified: 22 tests green, zero warnings, native CLI against the host for ping, rally, get, list, not-found (exit 2), validation error (exit 1), admin info and wrong admin key.
- **`spikes/modular-host/`**: a two-module platform (Shop, Office) shaped like section 3. Office prices expenses through Shop's `IShopCatalog` facade and has no reference to Shop's implementation. Each module owns its CLI commands in `modules/<X>/cli/`, compiled into one `plat` executable (this is how the CAF014 limit from PLAN.md section 4 is met). Host and CLI publish as Native AOT with warnings as errors. `scripts/smoke.sh` checks: module commands work end to end, `Platform:Modules=shop` removes Office's routes, `Platform:Modules=office` refuses to start because Office's dependency is missing. Host RSS 19 MB.
- **CI** has a `native-aot` job that publishes the CLI and runs the spike smoke, so the AOT claims stay true.

---

## 12. Plan docs from now on

- **`docs/ARCHITECTURE.md`** (this file): the platform rules. Edited in place when a rule changes, with the date.
- **`docs/adr/NNNN-title.md`**: one short, never-edited record per decision (context, decision, consequences). A later decision supersedes an earlier one by number. `0001` records this decision.
- **`docs/PLAN.md`**: the rules for the inside of one module and the PingPong reference implementation.
- **`modules/<X>/README.md`**: per module (section 10).
- **`docs/BUDGET.md`**: from module #2. **Generated catalog** of facades and events with a CI drift check: from module #4.
- **`docs/council/`**: this debate's record.

---

## 13. Order of work from here

Each step is its own PR, each verified before the next.

1. ~~**Stop using the Postgres superuser** at run time.~~ Done 2026-12-05 for PingPong (section 5); the per-module `<m>_migrate` login comes with step 3. `deploy/compose/docker-compose.yaml` and the CI workflow connect as `postgres` today. Provisioning script with the role rules in section 5, then Compose, CI and the Aspire dev run on the module roles.
2. **Freeze identifiers before real data exists**: `[GrainType]` on PingPong's grains, choose the platform `ServiceId` once. (The `OrleansStorage` unique-index migration is done: section 5.)
3. **Restructure into the platform layout** with PingPong as the first module: `Platform.Modules`, `Platform.Host` with clustering on `platform` and PingPong's named storage on `pingpong`, Migrate with `--db`/`--all` and `db/orleans/`. Prove old players still read back.
4. **`BUDGET.md`** with measured host RSS and connections.
5. Shop, when real work on it starts, through the checklist in section 10.

---

## 14. Still to prove (ranked) and what is unverified

To spike before relying on it:
1. Named ADO.NET grain storage per module database plus a clustering database, all under non-superuser roles without DDL rights (step 3 above).
2. The provisioning script in Compose and in the Aspire dev run (`SET ROLE` in Migrate, app role cannot run DDL or connect elsewhere). Done for the single PingPong database (section 5); still to prove for several module databases.
3. A per-database restore drill inside the shared host: stop, restore one database, start, grains load, nothing else touched.
4. When the first consumer exists: the grain-owned outbox under two concurrent activations (one must fail the version check, no lost update) and a kill between commit and dispatch (exactly one outbox row, redelivered, deduplicated); the ordering fix.
5. Host RSS and connections with three modules on a 1 GB box.
6. Lowest: a second, different silo in the same cluster via `Platform:Modules` (heterogeneous silos). Microsoft documents its limits: every silo must know all grain interfaces, no implicit stream subscriptions, stateless workers on every silo.

Unverified: the OS and Caddy memory estimates; the 250-350 MB host budget for several real modules; the cost of WAL archiving on a 1 GB machine; whether `[GrainType]` defaults would actually collide for two `OrderGrain`s (the safe rule makes it moot); that Native AOT cannot cross-compile between operating systems (if the home PC is Windows and the VPS is Linux, build the CLI per OS in CI).
