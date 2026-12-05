# Critic C, round 2: cross-critique

## 1. The other four papers

**A, modular monolith.**
- **Worst flaw (Q3):** every module's grain state goes into one `orleans.orleansstorage` table, written by the host under one role. The per-module schema roles therefore protect only the side tables, not carts or players. There is also no restore of one module's state, and all modules share one version of the Orleans scripts.
- **I adopt:** static-abstract `IModule` registration, the `Platform__Modules` switch, facade interfaces in `X.Contracts`, and measured extraction triggers.

**B, polyrepo.**
- **Worst flaw (Q3/Q4):** one cluster per service plus an HTTP feed per publisher. E's 1 GB budget fits one silo, two at most. B admits this as its own attack 1 and recommends the design anyway. B's Q6 also has services develop against released images, so every cross-service change becomes a publish-then-bump cycle for one person.
- **I adopt:** a CI diff of the contract surface against the last tag, failing on any unversioned breaking change. Contracts NuGet packages with SemVer, but only after a service leaves the repo.

**D, data isolation.**
- **Worst flaw (Q4):** a full remote protocol (outbox, single-writer relay into `event_log`, `GET /events?after&epoch`, an inbox and a checkpoint) even when publisher and consumer share one process. D's own concession allows them to.
- **I adopt:**
  - The superuser finding. I verified it: `docker-compose.yaml` lines 32-33 and 52-53, and `ci.yml` line 47, all use `Username=postgres`.
  - Three roles per service, plus `REVOKE FROM PUBLIC` and `pg_hba`.
  - The argument that the Orleans scripts use unqualified function names, which kills schema-per-service.
  - The warning that a feed which pages by sequence skips late commits.

**E, AOT/ops.**
- **Worst flaw (Q4):** "outbox ... in the same transaction as its state change" is impossible for grain modules. Stock ADO.NET grain storage commits in its own transaction: A, B and D say so, but I have not checked the source myself. Platform.Messaging is therefore wrong for exactly the stateful modules.
- **I adopt:** Orleans is not for every service, so Office becomes plain Npgsql. Also `IsAotCompatible` on Contracts and on non-Orleans modules, `BUDGET.md` with an RSS smoke test, and one AOT `Migrate --db`.

## 2. Factual errors

- **E, Q3:** "one `pg_dump` cannot restore one service" under schemas is overstated, because `pg_dump -n` exists. It is true only of A's layout, where grain state sits in the shared `orleans` schema.
- **B and D, Q2:** "one CLI must reference every service, so it becomes the monolith at the edge." That is wrong. CAF014 limits only where command classes live. Referencing DTO-only `X.Contracts`/`X.Client` libraries is fine, as E notes.
- **A, extraction:** I verified on Microsoft Learn that heterogeneous silos require stateless workers on every silo, don't support `ImplicitStreamSubscription`, and don't notify clients when grain types change. `Platform__Modules=office` as a second silo is not free, and it is untested with ADO.NET clustering.
- **Mine (round 1):** `IEventSink<T>` as a cross-service grain call contradicted my own isolation claim. I withdraw it. My other heterogeneous-silo claims match the docs: all silos reference all grain interfaces, and an implementation must be identical on every silo that hosts it.
- **Memory:** everything beyond 160 MB for a silo and 52 MB for Postgres is an estimate. That includes "800 MB for five silos" from A, B and me, and E's OS and Caddy lines.

## 3. Revised position

| Q | Final |
|---|---|
| Q1 | One platform monorepo. A service leaves only when it runs as its own process on its own cadence, gets an outside consumer, or uses another language. Its Contracts then become NuGet packages. |
| Q2 | One AOT CLI, `estate <svc> ...`. Commands go in `Estate.Cli/Commands/<Svc>/`, or are globbed in (A; not verified against CAF014). Typed clients live in `<Svc>.Client`. A second executable only for a different audience or credential set. |
| Q3 | One Postgres server, and a database per service holding that service's pinned Orleans Persistence scripts as named grain storage. A host-owned `cluster` database for membership and reminders. Three roles per service. No superuser at runtime, fixed before service #2. |
| Q4 | Cross-service calls go only through plain C# facades in `X.Contracts`. They may be grain-backed inside, but nobody references another service's grain interfaces. Events: `PendingEvents` kept in grain state (grain modules) or a same-transaction `outbox` (Npgsql modules), then an in-process dispatch to `IEventHandler<T>`, with `inbox(event_id)` dedupe. Events carry both `[GenerateSerializer, Id, Alias]` and a source-generated JSON context. No broker. |
| Q5 | Additive changes only. A breaking change gets a parallel `.vN` type. `[Version]` only on grain interfaces inside one service. A generated `CATALOG.md` plus a contract diff in CI. HTTP `/v1` only once an outside consumer exists. |
| Q6 | One AppHost per deploy unit. `.slnf` files and a TestCluster per module for focused work. An extracted repo gets its own AppHost. |
| Q7 | Silo: JIT, ReadyToRun and PGO. CLI, Migrate and any extracted non-Orleans API: AOT. Gateway: Caddy. |
| Q8 | Template → database and roles → `AddX`/`MapX` → migrations → architecture tests by convention → README → measured `BUDGET.md` line → restore drill. Grains only where single-writer state is needed. |
| Q9 | `PLATFORM.md` for the rules, immutable ADRs, a README per service, and a generated `CATALOG.md` and `BUDGET.md`. |

**What I concede:**
- Orleans is optional per service.
- Direct cross-service grain calls are banned in favour of facades.
- My grain-call event sink is withdrawn.
- Database access is isolated by role (D).

**What I keep:** one cluster, one host per machine, one repo, one CLI, and a database per service with the cluster's tables kept separate.

## 4. Where the majority is still wrong: Q4 in-process event transport

B, D and E all route events between modules in one process through a Postgres relay: outbox, then relay or log, then feed or inbox. For a grain producer, the durable record already exists. `PendingEvents` is saved atomically with the state, the same fact that broke E's design. Copying it again turns one durable write into three or four. On one vCPU that adds a polling loop and a second at-least-once hop with its own duplicate and ordering bugs (D's attack 3). It is also the "Common framework" PLAN.md rejected. In-process at-least-once delivery with `EventId` dedupe gives the same guarantee. Use an outbox table only for non-grain producers. Build the feed/cursor/epoch protocol on the day a module actually leaves the process, behind the same `IEventHandler<T>` seam. Building it earlier pays for distribution that doesn't exist yet.
