# Judge 3: performance, Native AOT, modern .NET, growth path

**My evidence.** The critics said there was no SDK here. There is one (10.0.115). I copied the repo to `/tmp/j3spike` (aspire-me was not touched) and measured. These results are **verified by running code**:

| Claim | Result |
|---|---|
| "CLI: AOT, always" (all five) | **False today.** The `PublishAot` publish fails with 6 errors (IL2026/IL3050): `PingPongApiClient` uses reflection JSON. Adding a ~15-line `JsonSerializerContext` to Contracts (no package needed) fixes it: 6.9 MB binary, 7 ms per call versus 110 ms under JIT. |
| A's CAF014 workaround (`<Compile Include="../../modcli/*/cli/**/*.cs"/>`) | **Works**, AOT included. Commands from outside the Cli folder register normally. |
| Migrate as AOT | **Works**: zero warnings, 11.7 MB, even with `NpgsqlDataSource.Create` (the Slim builder is not needed for correctness). |
| Orleans silo AOT | It builds (45 MB, warnings in 6 Orleans assemblies plus Newtonsoft.Json, which Orleans 10.4.2 pulls in transitively). It **crashes at startup**: `FileNotFoundException: Orleans.Reminders` in `ReferencedAssemblyProvider` during `UseOrleans`. |
| ReadyToRun silo, 1 CPU (`taskset`), in-memory dev mode | First successful ping in 0.81 s versus 1.24 s under JIT. The image grows from 19 to 44 MB and RSS rises about 10 MB. A small win, not a lever. |
| Static-abstract `IModule` + keyed services + RDG + source-gen JSON + `CreateSlimBuilder` | AOT with **zero warnings** (warnings treated as errors): 9.7 MB binary, about 24 MB RSS. `Platform__Modules=shop` correctly returns 404 for `/office`. Gotcha: **CS8920**, so `List<IModule>` is impossible. Composition must be an explicit generic call chain, which is good for AOT. |

## 1. Scores (facts / fit / decoupling / growth)

- **A, modular monolith: 7 / 9 / 7 / 8.** Its schema plan was wrong (conceded). Its CAF014 workaround turned out right.
- **B, polyrepo: 5 / 4 / 9 / 6.** The "4-5 silos per GB" claim and the gap in its event feed are errors.
- **C, shared Orleans cluster: 6 / 8 / 4 / 4.** The ServiceId self-correction was good. The 107 s stall was misapplied. Cross-service grain calls close the AOT and second-machine doors, though C withdrew them in round 2.
- **D, data isolation: 8 / 6 / 9 / 7.** The superuser, unqualified-SQL and sequence-gap findings were all verified. Too much ceremony too early.
- **E, AOT/ops: 7 / 9 / 6 / 8.** It brought the right method (a RAM budget). Errors: the same-transaction grain outbox and DATAS, both later retracted.

## 2. Rulings Q1-Q9

- **Q1 Repos.** One `platform` monorepo for everything loaded into the shared host. This sides with A, C, D, E and B in round 2. Rejected: B's round-1 repo-per-service. The host is composed at compile time.
- **Q2 CLIs.** One AOT executable. Command source is owned by each module and compiled in via `Compile Include` (verified), with typed clients in `X.Client`. A CI step runs `dotnet publish -p:PublishAot=true` on the CLI so the AOT claim stays true. Rejected: one CLI per service (B and D, round 1). CAF014 limits only where command classes live, not which Contracts the CLI references.
- **Q3 Databases.** One Postgres server, a **database per module**, and D's three roles. The host owns a `platform` database for membership and reminders. Each grain module gets named grain storage on its own database. Add a **connection budget**: `Max Pool Size` of about 4 per module and `max_connections` of about 4N + 5. E's "pool 8 and `max_connections` 40" overflows at N=5. Rejected: A's round-1 schema-per-module (unqualified Orleans functions, no per-module restore).
- **Q4 Cooperation.** Synchronous calls go through facades in `X.Contracts`: in-process now, HTTP implementation on extraction. Facts travel as events. No cross-module grain calls, no broker. Rejected: C's round-1 grain calls. They make every consumer an Orleans client, and an Orleans client cannot be AOT (spike above).
- **Q5 Versioning.** Events cross the boundary as **JSON with a source-generated context**, named `shop.order-placed.v1`, additive changes only, with a `.v2` running alongside v1. Pending events stored inside grain state keep `[Id]`/`[Alias]`. `EnablePackageValidation` applies once a Contracts package leaves the repo. Rejected: the Orleans serializer on the wire (A and C, round 1). It ties the second machine and any outside consumer to Orleans.
- **Q6 Aspire.** One AppHost per deploy unit. Slim runs use `Platform__Modules`. Rejected: per-service AppHosts and B's released-image dev loop.
- **Q7 AOT.** Silo plus API host: **JIT**, with ReadyToRun optional; workstation GC is automatic on 1 vCPU. Even under JIT, enable **RDG + source-gen JSON in the host now**: they also work under JIT, and they make extracting a module a move instead of a rewrite. CLI, Migrate, any extracted non-Orleans API and relay workers: AOT, each with a CI publish gate. `IsAotCompatible` belongs on `X.Module`/`X.Client` of non-Orleans modules. On Contracts alone it is a near no-op, because DTO records trigger no analyzer warnings.
- **Q8 Service N+1.** Template, then database and roles plus a pool line, then `.AddModule<X>()`, CLI source, an architecture rule, a backup entry, and an RSS line in `BUDGET.md`. If the module has no grains, CI also publishes a **standalone AOT host for that module alone**. That proves the extraction door is open.
- **Q9 Docs.** `PLATFORM.md` for the rules, immutable ADRs, a README per module, plus a generated catalog and `BUDGET.md` checked in CI.

## 3. The four disputes

**(i) Repo split.** Lagging triggers decide when a module leaves the repo (A, C, D, E). B's question is still asked in an ADR when a product is created. A "yes" does **not** create a new repo. It marks the module **extraction-ready**: no Orleans unless justified, its own database, JSON events, facades only, and the standalone AOT host gate from Q8. B's real fear is a late split that turns into a rewrite. With these rules a late split is mechanical, so the cost of a repo split up front buys nothing.

**(ii) Event infrastructure timing.** Sides with A. Build it at the first real cross-module consumer. Two things are free on day one and should be done now: event records with an `EventId` (`Guid.CreateVersion7()`, which is time-ordered and index-friendly), and the JSON context.

**(iii) Outbox for grain producers.** Use `PendingEvents` in grain state (A, B, C, D), delivered **in process with consumer-side `EventId` dedupe and no relay** (C). On performance this wins: zero extra producer writes in the normal case, because the clear piggybacks on the next state write. E's design needs two extra statements per event plus a polling loop. E's raw-Npgsql grain is **allowed by ADR** for grains whose state must be queried in SQL anyway (orders). It is the more AOT-friendly path for later extraction. Its 3 a.m. visibility point is answered by a pending-count metric. Rejected: E's pattern as the default, since it replaces Orleans storage for every producer.

**(iv) Restore protocol.** Not required now. The PLAN rule "restore only with silos stopped" plus a whole-host restore is correct for one person: seconds of downtime. D is right that per-module restore under live grains is unsafe. So nobody may *claim* per-module restore until the drain switch exists and has been drilled. The feed epoch arrives with the first cross-process feed.

## 4. Must be spiked, ranked

1. PendingEvents with in-process delivery: kill the process between `WriteStateAsync` and dispatch, then confirm redelivery and dedupe. Test the reminder backstop.
2. Named ADO.NET grain storage per module database plus a clustering database, all running under non-superuser roles that have no DDL rights.
3. RSS and connections for the host with 3 modules on a 1 GB box with Postgres tuned. This fills `BUDGET.md`.
4. An extracted module keeps its `ServiceId` and gets a new `ClusterId` in its own database. Does it still read its old `orleansstorage` rows? (Unverified: rows carry `serviceid`, so changing it may orphan state.)
5. Heterogeneous silo via `Platform__Modules` with ADO.NET clustering. Lowest priority.

## 5. Lens findings everyone missed

- **"AOT where possible" was asserted, never built.** Today no process in the repo publishes AOT. The fix is cheap (above), but without CI publish gates the claim will rot.
- **The second machine cannot join the cluster** (PLAN §6: two-way TCP, eviction about 15 s after a probe failure). So every growth path to two machines runs through facades with HTTP implementations, JSON events, and a database per module. Those three decisions are load-bearing. Repos and CLIs are not.
- **Scaling limit:** with many services, the binding cost is Postgres backends and pools, not repos. Leave Npgsql `Minimum Pool Size=0` and idle pruning on so that idle modules hold no connections.
- **Prefer type-based isolation to key strings.** An `internal sealed class ShopDb(NpgsqlDataSource)` that no other module can name is stronger than `[FromKeyedServices("shop")]`. Keep keyed services for things that really are named, such as grain storage.
- **"Fast as hell" here means steady state and process count**, not AOT for the silo. One JIT host with RDG and source-gen JSON, AOT at the edges, and no needless restarts beats an Orleans AOT port that needs about 1,500 rd.xml entries.
