# Critic B, round 2: polyrepo, cross-examined

## 1. The other four papers

**A (modular monolith).**
- **Flaw:** Q3 puts everything in one database with a schema per module, and a shared `orleans` schema owned by the host. Three problems follow:
  - The Orleans scripts use unqualified names, so they depend on each role's `search_path` (D).
  - Every module is pinned to one Orleans script version.
  - `pg_restore` cannot restore one module alone.
  
  A's "~52 MB instead of N×52 MB" attacks N servers, which nobody proposed.
- **Adopt:** the `IModule` static-abstract registration and the `Platform__Modules=shop,pingpong` switch. That switch is the cheapest extraction path anyone offered.

**C (one shared cluster).**
- **Flaw:** Q4 allows grain calls across services. That locks every service into one cluster, one Orleans version and the Orleans binary wire format between products. C calls heterogeneous silos the "escape hatch with no code rewrite", but the Orleans docs (verified) list limits that break that promise:
  - Stateless grains are not supported in a heterogeneous deployment.
  - `ImplicitStreamSubscription` is not supported.
  - A client calling a grain type whose only host has left fails at runtime with an `OrleansException`.
  
  So the escape hatch is a rewrite.
- **Adopt:** C's correction that `ServiceId` is per cluster, not per service. Storage isolation inside one host therefore comes from a named grain storage per service database: `AddAdoNetGrainStorage("shop", …)`.

**D (data isolation).**
- **Flaw:** D makes "one Orleans cluster per service" the rule, then concedes shared hosting only as an exception. At about 160 MB per silo (measured for one host, so this is an extrapolation), that rule does not fit the stated 1 GB box after two or three services. The rule and the hardware contradict each other.
- **Adopt:** two things.
  - D found that the committed Compose file and `ci.yml` connect as `Username=postgres`, the superuser. I checked both files and it is true. The three-role-per-service provisioning should be fixed before service #2.
  - D's single-writer relay that assigns feed positions. It exposes a bug in my own round-1 paper (see section 2).

**E (AOT and ops).**
- **Flaw:** `Platform.Messaging`, a home-grown outbox/inbox library that every module depends on, is the "Common framework" that PLAN §8/§10 rejected. It lives in the repo rather than on NuGet, which helps. But a change to it still ripples into every module, and E admits as much in attack 3.
- **Adopt:** three things.
  - `<IsAotCompatible>true</IsAotCompatible>` on every Contracts and non-Orleans library.
  - `docs/BUDGET.md` plus a CI smoke test that fails when RSS goes over budget.
  - E's point that a module kept in another repo means a NuGet bump, a host rebuild and a redeploy for every change. This is the argument that beat my position (section 3).

## 2. Factual errors

- **Mine, Q4 (my event feed has a gap).** `GET /v1/events?after={cursor}` paged directly over the outbox ids. Postgres sequences are not transactional, so a row that commits late, with a lower id, is skipped for good. This is D's point and it is correct. Fix: one relay writes `event_log` with gap-free positions, and consumers page over `event_log`.
- **Mine, Q2 (overstated CLI argument).** I claimed one CLI "reintroduces the monolith at the edge". CAF014 only forces command *classes* into the executable. Typed clients in `<Svc>.Client` libraries are unaffected (E), and the CLI still speaks HTTP only. My argument was overstated.
- **C (failover time misapplied).** C says every Shop deploy restarts everything, "~107 s worst case". PLAN §6 shows the 107 s applies to a cold standby on a different address. A same-address restart rejoins at once.
- **A (CAF014 workaround not tested).** A's `<Compile Include="../../Modules/*/cli/**/*.cs" />` workaround for CAF014 has not been tried in this repo. A says so ("spike it"), so nobody should treat it as settled. E's plain `Commands/<Svc>/` folder needs no trick.
- **Cross-paper contradiction on Q3:**
  - A: one database, Orleans tables in a shared schema.
  - C and E: clustering tables in a platform database, grain storage per service database.
  - D: everything in each service's own database.
  
  Only the C/E split fits one host. It is also the only one where an Orleans script upgrade can roll database by database (unverified for the clustering table, which stays shared).

## 3. Revised position

What I concede: **for code that shares the host, the repo boundary goes.** The 1 GB budget forces one host process. One host is composed at compile time, so its modules belong in one repo (E's argument). My "repo per service" rule survives only for services that run as a separate process.

| Q | Final recommendation |
|---|---|
| Q1 Repos | `platform` monorepo for everything loaded into the shared host. `aspire-me` stays the template repo. A **separate repo** for a product that runs as its own process and ships to someone else: a customer, on-prem, open source, or a different licence. The decision is made **at creation time, in an ADR** (see section 4). |
| Q2 CLIs | One AOT executable `app` with `Commands/<Svc>/` folders and HTTP only. If the argument doesn't match a known command, `app shop …` falls through to `app-shop` on `PATH` (git style). That covers separate-repo services without rebuilding `app`. |
| Q3 DBs | One Postgres server per machine. One **database** per service. Three roles per service (D), and no superuser outside the provisioning script. The host owns Orleans clustering in the `platform` database. Each Orleans service gets named grain storage in its own database. A separate-process service owns its own cluster and tables. |
| Q4 Cooperation | Events by default: grain `PendingEvents` or a same-transaction outbox, then one relay into `event_log`, then an inbox with dedupe by `EventId`. Delivery is in-process inside the host and over an HTTP feed across processes. Sync reads go through a `Contracts` query interface: in-process now, an HTTP client later. **Cross-service grain calls are banned** (A, D and E agree). No MassTransit v9, no Wolverine. NATS only when a trigger fires. |
| Q5 Versioning | Events: `shop.order-placed.v1`, additive changes only, v2 published alongside v1. Pending events persisted in grain state use `[Alias]` and `[Id]`. Contracts packages that leave the repo use SemVer plus `EnablePackageValidation`. `/v1` routes only once there is an outside consumer. A CI diff on `openapi.json` and the event schemas. |
| Q6 Aspire | One `Platform.AppHost` publishes the Compose file per machine. A separate-repo service has its own AppHost and runs platform dependencies as **released images**, not source. |
| Q7 AOT | Silo + API host: JIT with ReadyToRun. CLI, Migrate (`migrate --db shop`), relay and separate-process CRUD APIs: Native AOT. Gateway: Caddy. Mark libraries `IsAotCompatible`. |
| Q8 Service N+1 | First, an ADR saying whether it is a module or a separate product. For a **module**: template under `services/<X>`, `db/<x>`, provision roles, `AddX`/`MapX`, `Commands/X`, backup entry, re-measure RSS in `BUDGET.md`. For a **product**: `gh repo create --template aspire-me`, provision a database on the shared server, add it to `catalog.yaml`, publish `X.Contracts`, add one Compose `include:`. |
| Q9 Docs | `PLATFORM.md` holds the universal rules. `docs/adr/NNNN` records are never edited. Each service has its own README (data owned, events in and out, Orleans yes/no, RSS). The catalog is generated from Contracts and checked in CI. A separate-repo product's plan opens with "Follows Platform vN". |

## 4. Where the majority is still wrong: the Q1 extraction trigger

A and E only split a repo once there is "a different cadence that has *hurt twice*", an outside consumer, or measured CPU or crash triggers. Every one of those is a **lagging** indicator. It fires after the module has:

- accumulated rows in a shared `schema_migrations`;
- joined the shared Orleans clustering table and `ServiceId`;
- become a subscriber in the in-process event map;
- been pinned to one `Directory.Packages.props`.

By then the move costs a `subtree split`, a data migration and an event-transport rewrite, all at once and under pressure. The owner named "a shop" and "office management software". Those are products that may be sold, installed on-prem for one customer, or open-sourced, which is A's own attack 3. That fact is knowable **on day one**, so the trigger should be leading: an ADR at creation asks "could this ever ship to someone who isn't me?" If yes, it gets its own repo, its own database and its own process from the start. AOT where it needs no actors keeps that cheap (tens of MB, unverified until measured). If no, it is a module. Splitting late is the expensive path. Deciding early costs one paragraph.
