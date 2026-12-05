# Critic D, round 2: data isolation hard-liner, revised

## 1. The other four papers

**A (modular monolith).**
- *Most damaging flaw (Q3):* the grain state of every module sits in one `orleans.orleansstorage` table in one shared `orleans` schema, written by the host's single role. A's per-module roles therefore protect only relational read models. The state that matters most stays shared, and no single module can be restored.
- *Adopted:* the in-process query facade (`IShopCatalog` in `Shop.Contracts`), which gets an HTTP implementation if the module is later extracted. I also take the generated `events.md` with a CI drift check.

**B (polyrepo).**
- *Most damaging flaw (Q1/Q8):* "a repo never contains two services", combined with one Orleans cluster per service. That means N CI pipelines, N Orleans bump PRs and about 160 MB per silo, for one person on 1 GB. B concedes this as its own attack #1.
- *Adopted:* the repo-split rule is triggered by an outside consumer, a different cadence or a different language, and the extracted service then ships its own CLI.

**C (one Orleans cluster).**
- *Most damaging flaw (Q4):* cross-service grain calls (`GetGrain<IInventoryGrain>(sku).Reserve`). It is a synchronous call into another service's private state, and it forces grain-interface versions to move in lockstep.
- *Adopted:* one **named grain storage provider per service, each pointing at that service's own database** (`AddAdoNetGrainStorage("shop", …shopdb)`, `[PersistentState("cart","shop")]`).

**E (AOT/ops).**
- *Most damaging flaw (Q4):* "writes its event into an outbox table … in the same transaction as its state change" is impossible for grain modules. Stock ADO.NET grain storage commits on its own (A, B, C and I all say so). Its relay into subscribers' inboxes also needs a login that can write to every database, which undoes E's own per-database isolation.
- *Adopted:* the RAM budget, which decides the matter: one silo per machine. I also take `IsAotCompatible` on libraries, the RSS budget check in CI, and "Orleans only where actors earn it".

## 2. Factual errors and contradictions

1. **E, Q4:** a same-transaction outbox for grain state contradicts the other four papers. This is not in FACTS, and nobody has spiked the "pending events in grain state" fix. **It must be spiked before Shop.**
2. **ServiceId:** my round-1 values `ServiceId=shop` / `ClusterId=shop-prod` are valid only for per-service clusters. In a single shared host there is one `ServiceId` (e.g. `platform`). `OrleansStorage` rows carry `serviceid` (FACTS), so renaming `ServiceId` later probably orphans stored state (unverified). Pick the value once.
3. **C's heterogeneous-silo claims hold.** I verified this on Microsoft Learn. All silos "should reference the interfaces of all grain types". A grain implementation "must be the same on each silo that supports it". `ImplicitStreamSubscription` and heterogeneous stateless workers are not supported. A's heterogeneous-silo extraction path inherits these limits.
4. **A, Q2:** compiling `Modules/*/cli/**/*.cs` into the executable plausibly avoids CAF014 but is **unverified** (no SDK here to spike it). E's `Commands/<Svc>/` folders are the safe fallback.
5. **Memory:** only the 160 MB and 52 MB figures are measured; the 800 MB (A, C), 30 MB (B) and OS/Caddy (E) numbers are estimates.
6. **My own errors:**
   - Round 1 Q2 argued that one CLI "would have to reference every service's Contracts" as if that were bad. Contracts are the permitted surface.
   - `WithCreationScript` is still unverified.
   - The superuser finding still stands. `deploy/compose/docker-compose.yaml` lines 32–33 and `ci.yml` line 47 use `Username=postgres`.

## 3. Revised position

| Q | Final recommendation |
|---|---|
| Q1 Repos | One platform monorepo: `services/<Svc>/{src,db,tests,docs}`, `.slnf` per service. A service leaves only on a trigger (outside consumer, different cadence, different language); its Contracts/Events then become a NuGet package with `EnablePackageValidation`. |
| Q2 CLIs | **Conceded.** One Native AOT executable (`app shop orders list`), with commands in `Platform.Cli/Commands/<Svc>/` (or A's compile-include, once spiked). It uses only `<Svc>.Contracts`, talks HTTP only and never touches the DB. The `dev-*` dispatcher is dropped. |
| Q3 DBs | One Postgres server per machine. **One database per service** (unchanged), with `<svc>_owner`/`_migrate`/`_app` roles made by one provisioning script; the superuser is used only there. **Conceded:** Orleans membership and reminder tables live in a `platform` database owned by the host, with one cluster and one `ServiceId`. Grain state uses a named provider per service on that service's own database. Each module resolves only its own keyed data source (architecture test). |
| Q4 Cooperation | Events by default, published as JSON with the outbox in the publisher's own database. Grain modules use the pending-events-in-state pattern (spike first). **Consumers pull and write their own inbox in their own database.** No relay writes into another service's database. Sync reads go through A's Contracts facade (in-process now, HTTP if extracted). Cross-service grain calls stay banned. NATS JetStream only past 5 consumers or 2 processing machines. |
| Q5 Versioning | `shop.order-placed.v1`, additive changes only within a version, v2 runs alongside v1, events are JSON with a source-generated context (**not** the Orleans serializer, contra A and C), and a committed schema has a breaking-diff test. `/v1` routes once there is an outside consumer. |
| Q6 Aspire | **Conceded.** One `Platform.AppHost` per deploy unit, with `AddDatabase` per service and dev on the per-service roles. Per-service isolation in dev comes from a TestCluster that registers only that module. |
| Q7 AOT | Silo host: JIT + ReadyToRun. CLI, Migrate and any split-out stateless API: Native AOT with Npgsql slim and no EF. Gateway: Caddy. `IsAotCompatible` on libraries. |
| Q8 N+1 | Template → `services/Foo` → add it to provisioning (database + 3 roles) → named storage if it has grains → `AddFoo()`/`MapFoo()` → CLI commands → `SERVICE.md` → backup entry → restore drill → RSS in `BUDGET.md`. |
| Q9 Docs | `PLATFORM.md` rulebook, immutable ADRs, `services/<Svc>/docs/SERVICE.md` (data owned, events in and out, facade), and a generated catalog with a CI drift check. Today's PLAN.md becomes PingPong's service plan. |

**What I conceded:** separate processes, clusters, AppHosts and CLIs per service. **What I kept:** a database, roles, migrations, backups, outbox and inbox per service, plus the bans on cross-service grain calls and on cross-database writes.

## 4. Where the majority is still wrong: Q3, single-service restore

A, C and E all list "restore one service on its own" as a benefit of their layout. None of them says how. In a shared host:
- Shop's grains are still active with cached state and ETags. Restoring `shop` underneath them leads to `InconsistentStateException` storms, or worse, to stale memory overwriting the restored rows.
- Every consumer's checkpoint and inbox now point *past* the restored outbox. Shop then reissues positions that consumers have already seen, so they skip real new events.

A per-service database is only worth having with a restore protocol:
1. A per-module **drain switch** that stops Shop's endpoints and deactivates its grains.
2. A **`feed_epoch`** that is regenerated on restore, so consumers detect the rewind and re-sync.
3. A drill that proves both.

Without these, "independent restore" exists only on paper.
