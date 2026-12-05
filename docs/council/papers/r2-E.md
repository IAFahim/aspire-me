# Critic E, round 2: performance / Native AOT and ops pragmatist

## 1. The other four papers

**A (modular monolith).** *Most damaging flaw:* the Q3 answer is one database, a schema per module, and all grain state in one `orleans.orleansstorage` table. That makes a per-module restore impossible: you cannot restore Shop's carts without rewinding every module's grains. It also miscounts: N databases share **one** server, so they don't cost N×52 MB. *Adopted:* registration through `IModule` with static abstract members, and the `Platform__Modules=shop` switch as the extraction path (a heterogeneous silo, spiked first). I also take the module-owned CLI source compiled into one executable (`<Compile Include="../../Modules/*/cli/**/*.cs" />`). The linked files compile into the executable, so CAF014 should not fire (unverified: no SDK here, so spike it).

**B (polyrepo).** *Most damaging flaw:* an Orleans cluster per service on 1 GB fails on arithmetic. After the OS (~200 MB, estimated) and Postgres, about 700 MB is left: 3-4 empty 160 MB silos, not B's "four or five". Q6 repeats that multiple on the dev box, because each AppHost pulls the other services' images. *Adopted:* the exec-style `dev` dispatcher for any service that has really been split out, and a contract diff in CI (ApiCompat/`EnablePackageValidation` for packages; oasdiff unverified) once a Contracts package leaves the repo.

**C (one Orleans cluster).** *Most damaging flaw:* grain calls as the default synchronous path between services. Every consumer then depends on Orleans types, and no service can ever become a non-Orleans Native AOT process without rewriting its callers to HTTP. *Adopted:* C's correction that `ServiceId` is per cluster (confirmed: `SiloSetup.cs` sets it on `ClusterOptions`), so in-cluster isolation comes from a **named grain storage per service database**. Also adopted: the host owns `clusterdb`, and a generated `CATALOG.md` is checked in CI.

**D (data isolation).** *Most damaging flaw:* the fixed cost per service. Each service gets its own cluster, its own Migrate executable, three roles, a per-publisher HTTP feed with an `event_log` relay and an epoch, and its own CLI. That is a distributed log built before a second process exists. *Adopted, most of all:* D's **superuser finding is verified**. `deploy/compose/docker-compose.yaml` (lines 32-33, 52-53) and `ci.yml` connect as `Username=postgres`. I also adopt the owner/migrate/app roles, "never install dblink/postgres_fdw", and the **sequence-gap point**: a reader that pages by id skips late commits, so the relay must be a single writer.

## 2. Factual errors spotted

- **Mine:** I said DATAS (on by default since .NET 9) helps the silo. Microsoft's docs say: "Workstation garbage collection is always used on a computer that has only one logical CPU, regardless of the configuration setting." On the 1 vCPU VPS, Server GC/DATAS tuning is moot. Retracted.
- A: the N×52 MB miscount (above).
- B: "four or five silos per 1 GB" (above).
- C applies PLAN.md's ~107 s stall to an ordinary deploy. That stall is for a standby on a *different* address. A same-address restart rejoins at once (PLAN.md §6, verified), so a redeploy costs seconds.
- D: its Q3 (one cluster per service) and its concession (a shared host owns membership) disagree.

## 3. Revised position

| Q | Final recommendation |
|---|---|
| Q1 | One platform monorepo. A service gets its own repo only when it ships as its own process on its own cadence, or has an outside consumer or another language. Its Contracts then ship as NuGet with ApiCompat. |
| Q2 | One Native AOT CLI. Commands are module-owned source files compiled into it (A), if the spike passes; otherwise `Commands/<Svc>/`. Split-out services: own CLI via B's dispatcher. |
| Q3 | One Postgres server per machine, one **database per service**, D's three roles, and fix the superuser before service #2. The host owns `platform`/`clusterdb` (membership, reminders). Each Orleans module gets a named `AddAdoNetGrainStorage("shop", ...)` on its own database. Pool cap 8-10. |
| Q4 | Sync: an in-process facade from `X.Contracts`, swapped for an HTTP client when split out. No cross-service grain calls. Facts: an outbox table in the publisher's DB and one single-writer relay per host (`LISTEN/NOTIFY` wake-up) into an idempotent `inbox`. Add NATS only when two machines both process events. |
| Q5 | Additive-only events, `.v2` published alongside v1, source-generated JSON, `[Id]`/`[Alias]` on grain state, `/v1` only for outside consumers. |
| Q6 | One AppHost per deploy unit. A slim dev run uses `Platform__Modules=shop` (conceded instead of per-service AppHosts). |
| Q7 | Silo: JIT + ReadyToRun, `ServerGarbageCollector=false` stated explicitly, `GCHeapHardLimit`. CLI, Migrate, split-out APIs and relay workers: Native AOT. Gateway: Caddy. `IsAotCompatible` on every Contracts and non-Orleans module. |
| Q8 | Template, `provision.sql` (DB + 3 roles), migrations, `AddX/MapX`, CLI source, an architecture rule, a backup line, then measure RSS into `BUDGET.md`. |
| Q9 | `PLATFORM.md` rulebook, immutable ADRs, a README per service, a generated catalog checked in CI, a dated `BUDGET.md`. |

**Conceded:** the DATAS claim, CLI layout (to A), the roles and the superuser fix (to D), per-service storage via named providers (C's framing), and a single-writer relay (D).

## 4. Where I think the majority is still wrong

A, B, C and D all make the **grain-state "PendingEvents" list** the outbox. I think that is wrong. At 3 a.m. that bites:

1. The events sit inside an opaque blob in `OrleansStorage`. You cannot run `SELECT count(*) FROM outbox WHERE sent_at IS NULL` to see stuck events.
2. Delivery depends on the grain reactivating or a reminder firing. D's attack #3 names this: an event can stay stuck in a grain that never reactivates.
3. It triples writes: blob, outbox row, blob again to clear.

Better: **a grain whose state other services must hear about persists that state itself, with raw Npgsql.** The grain is the single writer and acts as a cache. It runs `BEGIN; UPDATE orders ...; INSERT INTO outbox ...; COMMIT;` as one transaction, a real same-transaction outbox, AOT-safe and visible to SQL. The generic `OrleansStorage` blob is kept for state nobody else needs to know about. It is less custom code than the pending-list protocol (estimate, unverified until spiked).

Sources: [Workstation vs server GC](https://learn.microsoft.com/dotnet/standard/garbage-collection/workstation-server-gc), [DATAS](https://learn.microsoft.com/dotnet/standard/garbage-collection/datas).
