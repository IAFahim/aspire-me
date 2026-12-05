# Critic A, round 2: modular monolith, revised

## 1. The other four papers

**B (polyrepo).** *Worst flaw:* its memory arithmetic. Attack 1 says "four or five Orleans services per 1 GB VPS". That is 160 MB × 5, with nothing counted for the OS, Postgres or Caddy. E's budget gives OS about 200 MB and Postgres 150-200 MB, so one silo fits, a second is tight and a third does not. B's Q3/Q6/Q8 assume N clusters fit: hardware the owner doesn't have. *Adopt:* B's CI breaking-change guard. Commit `openapi.json` and the event schemas, then diff them against the last release tag (the tool is unverified).

**C (one shared cluster).** *Worst flaw:* Q4's synchronous grain calls across services (`GetGrain<IInventoryGrain>` from Shop). Every service's grain interfaces become public API, and the only exit is heterogeneous silos, whose docs (fetched) say all silos "should reference the interfaces of all grain types in the cluster". Extraction stays cluster-bound or becomes an HTTP rewrite. *Adopt:* C's self-correction that `ServiceId` sits on `ClusterOptions`, one per cluster. Storage is isolated by **named grain storage providers**, one per module database. Its heterogeneous-silo limits (no implicit streams, same stateless grains everywhere) I confirmed in the docs.

**D (data isolation).** *Worst flaw:* Q3/Q8 give each service its own Orleans cluster, with `ServiceId=office` and `ClusterId=office-prod`. That is N membership tables, failure detectors, GC heaps and processes on one vCPU. D's own concession ("if several modules share one process... the membership table belongs to that host") contradicts its default. *Adopt (the big one):* **a database per module, not a schema.** I checked our migrations: `OrleansQuery` is a single table keyed by `QueryKey`, and the functions (`writetostorage`, `insert_membership`) are created with unqualified names. My schema plan leaned on `search_path` and one script version per DB; D is also right about per-DB restore. I also adopt three roles per module, the single-writer relay (sequences aren't transactional), and D's finding, which I verified: `deploy/compose/docker-compose.yaml` connects as `Username=postgres`, the superuser. Fix that before module #2.

**E (AOT/ops).** *Worst flaw:* Q4 says each module writes its outbox row "in the same transaction as its state change". That doesn't hold for grain modules. ADO.NET grain storage commits in its own transaction (FACTS; D and I both said so in round 1). E's `Platform.Messaging` is also the shared "Common" framework that PLAN.md rejects, as E itself concedes. *Adopt:* `docs/BUDGET.md`, a CI smoke test that fails when host RSS goes over its budget line, `<IsAotCompatible>true</IsAotCompatible>` on every Contracts project and non-Orleans module, and "Orleans only where actors earn it": Office is SQL CRUD with no grains.

## 2. Factual errors and contradictions

1. **B and E disagree on capacity.** B says 4-5 silos fit in 1 GB; E says a third doesn't. Both are estimates, and E's is the one that counts the OS and Postgres. Only 160 MB and 52 MB were measured.
2. **E, Q4:** a same-transaction outbox is impossible with stock grain storage (see above).
3. **C, attack 1:** "about 107 s worst case" on every Shop deploy. PLAN §6 measured 107 s only for a standby on a *different address*. A restart on the same address "rejoins at once", which is what a single-host deploy is. E states this correctly.
4. **B, Q4:** "grain calls across services are impossible by construction". This holds only by convention. Any process can open an `IClusterClient` to another cluster. The real enforcement is an architecture test.
5. **My own r1:** the `orleans` schema plan ignored the unqualified Orleans SQL names (point 3 of D's Q3). It is withdrawn. My CAF014 workaround (`<Compile Include="../../Modules/*/cli/**/*.cs" />`) is **still unverified**: there is no .NET SDK in this sandbox to test it.
6. **C's** `Streaming.AdoNet 10.4.2-alpha.1` and **D's** `WithCreationScript`: plausible, but unverified by me.

## 3. Revised position

| Q | Final recommendation | Changed? |
|---|---|---|
| Q1 Repos | One `platform` monorepo, `src/Modules/<X>/`. A module leaves only on a trigger: an outside consumer, another language, licence or owner, or a release cadence that has hurt twice. Then its Contracts become NuGet packages. | Same |
| Q2 CLIs | One AOT exe, `plat <module> <noun> <verb>`. Commands live in `Platform.Cli/Commands/<Module>/` (C/E style). Typed HTTP clients live in `<X>.Client` libraries, which CAF014 doesn't affect. The glob trick is an optional spike. | Conceded the glob as the default |
| Q3 Databases | One Postgres server. One **database per module** (`pingpong`, `shop`, `office`), with roles `<x>_owner/_migrate/_app` (D). A `platform` database holds membership and reminders and is owned by the host. Each Orleans module uses a named storage provider on its own database. Drop the superuser now. | **Conceded** schema→DB |
| Q4 Cooperation | Queries go through an in-process facade interface in `X.Contracts`, swappable for HTTP later. No cross-module grain calls (an architecture test enforces this). Durable facts: grain modules use the pending-events-in-state pattern; SQL modules use a true same-transaction outbox; one relay delivers them in process. Lossy notifications use broadcast channels (C). No broker until two machines both process events. | Refined |
| Q5 Versioning | Events are JSON with a source-generated `JsonSerializerContext` (D/E), named `shop.order-placed.v1`, additive only. A breaking change becomes v2, published alongside v1. Committed schemas are diffed in CI (B). Grain state keeps `[Id]`/`[Alias]`. HTTP gets `/v1` only once an outside consumer exists. | **Conceded** Orleans serializer→JSON |
| Q6 Aspire | One `Platform.AppHost` with `AddDatabase` per module and one Compose output per machine. A slim dev run uses `Platform__Modules=shop`. | Same |
| Q7 AOT | Silo host: JIT + ReadyToRun + DATAS. CLI and Migrate: AOT. Any extracted non-Orleans API: AOT. Gateway: Caddy. `IsAotCompatible` set on Contracts and non-Orleans modules. | Added E's insurance |
| Q8 N+1 | Template creates the module projects and `db/`. Provision the database and roles. Add `.AddModule<X>()`, `AddDatabase`, the CLI folder and the backup entry. Run a restore drill. Measure RSS and update BUDGET.md. Write an ADR only for a new dependency edge. | Added data/RSS steps |
| Q9 Docs | `PLATFORM.md` holds the rules. ADRs are immutable. `modules/<x>/README.md` has an ownership table. A generated `events.md` and BUDGET.md complete the set. | Same |

What I conceded: schema-per-module (D was right on Orleans SQL and on restore), the Orleans serializer for integration events, and the CAF014 glob as the default.

## 4. Where I think the majority is wrong

**Building the event pipeline on day one.** B, D and E each specify a durable broker-less pipeline now: an outbox, a relay, an inbox, cursors, feed epochs, and HTTP `/events` feeds. My round-1 `IEventBus` did too, and I retract it. Today **no module consumes another module's events**. The owner has PingPong, and a shop that doesn't exist yet. Every paper admits the Orleans pending-events outbox is unspiked, home-grown code whose failure modes lose data silently (D's attack 3, E's attack 3, C's attack 3). My rule: **no event infrastructure until the first real cross-module consumer, and an ADR that names it.** Then build the smallest version that works: in-process, single relay, one table per module database. Add HTTP feeds and epochs only when a module actually leaves the process.
