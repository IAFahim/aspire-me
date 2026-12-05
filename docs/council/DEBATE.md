# Architecture council, 2026-12-05: the record

**Question (Dev):** there will be many services (ping pong now; a shop, office management software and many more). Separate repos? Separate CLIs? Separate databases? How do they work together while fully decoupled, fast, Native AOT, with the best modern C#/.NET practice? How do plan docs change?

**Outcome:** [../ARCHITECTURE.md](../ARCHITECTURE.md). ADR: [../adr/0001-many-services-one-platform.md](../adr/0001-many-services-one-platform.md).

**Raw papers:** [papers/](papers/). They are the positions *as argued*, including claims later shown wrong; this page says which. Scratch paths in them (`/home/claude/...`, `/tmp/...`) were the working copies at the time.

---

## How it was run

1. **Fact sheet** ([papers/FACTS.md](papers/FACTS.md)): current versions and AOT status checked on the web and in the repo before anyone argued. Main facts: Orleans 10.4 has Native AOT "building blocks" but no support claim; EF Core Native AOT is "highly experimental"; Npgsql, minimal APIs with the Request Delegate Generator, and ConsoleAppFramework are AOT friendly; MassTransit v9 is commercial; Wolverine's AOT support is still landing.
2. **Round 1:** five critics, each assigned an opposing position, answered the same nine questions and attacked their own position.
3. **Round 2:** each critic read all five papers, named each rival's most damaging flaw and one thing worth adopting, listed factual errors, and revised.
4. **Council:** three judges with different lenses scored the critics, ruled on each question and the four live disputes, and ranked what must be proven by running code. Two judges ran spikes (Postgres, AOT publishes).
5. **Proofs:** the thread then built and ran the parts the rulings lean on (ARCHITECTURE.md section 11).

| Critic | Assigned position |
|---|---|
| A | Monorepo modular monolith |
| B | Polyrepo microservices (repo, CLI, database, deploy per service) |
| C | Orleans-centric shared cluster (services are grain libraries, grain calls between them) |
| D | Data isolation hard-liner (exclusive data per service, outbox/inbox, no shared tables) |
| E | Performance / Native AOT and operations pragmatist |

| Judge | Lens |
|---|---|
| 1 | One person, two years from now: cognitive load, moving parts, upgrade toil |
| 2 | Correctness and data integrity: lost events, transactions, restores, roles |
| 3 | Performance, Native AOT, modern .NET, growth path to many services and machines |

---

## Scores (sum of four 1-10 scores: facts, fit for one person on small hardware, decoupling achieved, growth path; out of 40)

| Critic | Judge 1 | Judge 2 | Judge 3 | Average |
|---|---|---|---|---|
| A modular monolith | 30 | 29 | 31 | **30.0** |
| E AOT / ops | 31 | 29 | 30 | **30.0** |
| D data isolation | 28 | 29 | 30 | **29.0** |
| B polyrepo | 22 | 26 | 24 | 24.0 |
| C Orleans shared cluster | 26 | 24 | 22 | 24.0 |

The winning design is not any one critic's: it is A's shape (one repo, one host, modules), E's method (a memory budget per machine, AOT only where it is real), and D's data rules (a database per module, roles, no cross-database access), with C's correction on Orleans storage and B's question kept as a creation-time ADR.

---

## How the positions moved

- **B (polyrepo)** conceded in round 2 that a 1 GB machine fits one silo, so modules sharing a host belong in one repo; kept only "decide at creation whether a product could ship to someone else".
- **C (shared cluster)** withdrew cross-service grain calls and corrected its own premise: `ServiceId` is per cluster, not per service, so isolation inside one cluster comes from one named storage provider per module database.
- **D (data isolation)** gave up a process, cluster, AppHost and CLI per service; kept a database, roles, migrations, backups and outbox per service.
- **A (monolith)** gave up schema-per-module for database-per-module, and the Orleans serializer for JSON events; argued that no event infrastructure should be built before a consumer exists.
- **E (AOT/ops)** retracted its same-transaction outbox for grain state (stock grain storage commits on its own) and its DATAS GC claim (workstation GC is forced on one CPU).

---

## Rulings

| Q | Ruling | Vote |
|---|---|---|
| 1 Repos | One platform monorepo; leave on concrete triggers only | 3-0 |
| 2 CLIs | One Native AOT CLI; module-owned command source compiled in | 3-0 for one CLI. Module-owned source: Judge 3 for (verified it); Judges 1 and 2 preferred a folder in the CLI project because the trick was unproven. **The thread then proved it** in the spike, so it is the rule. |
| 3 Databases | One Postgres server, one database per module, three roles each, `platform` database for clustering, named grain storage per module | 3-0 |
| 4 Cooperation | Facades in Contracts; no cross-module grain calls; events only when a consumer exists | 3-0 |
| 5 Versioning | Compiler inside the repo; JSON events, additive, `.vN` side by side; package validation and `/v1` only when a contract leaves | 3-0 |
| 6 Aspire | One AppHost per deploy unit; `Platform:Modules` for slim runs | 2-1 (Judge 1 against the switch: a dependency switched off breaks DI; answered in the spike, where the host refuses to start instead) |
| 7 AOT | Host JIT; CLI, migrate, extracted non-Orleans modules AOT; Caddy gateway | 3-0. Detail: `IsAotCompatible` on Contracts **and** non-Orleans modules (Judge 3) over Contracts only (Judge 1). |
| 8 N+1 | Checklist; template only from module #4 | 3-0 on the checklist; the module-#4 timing is Judge 1's |
| 9 Docs | Rulebook + immutable ADRs + module READMEs; catalog and budget later | 3-0 |

### The four live disputes

| Dispute | Ruling | Dissent |
|---|---|---|
| (i) Split rule: lagging triggers vs an ADR at creation (B) | Lagging triggers decide when a module leaves. B's question is asked in the creation ADR; a "yes" makes the module **extraction-ready**, not a new repo (Judge 3's synthesis). | B: by the time a lagging trigger fires, the module already shares too much. Answered by the data and facade rules, which keep a late split mechanical. |
| (ii) Build event infrastructure now or at the first consumer | At the first consumer (3-0). Free now: event naming, `Guid.CreateVersion7()` ids, JSON contexts; a module whose facts others will need writes in a way an outbox row can join from its first commit (Judge 2). | B, D, E wanted the pipeline specified up front. |
| (iii) Outbox for grain producers | The grain persists its own row with raw Npgsql and inserts the outbox row in the same transaction, with a mandatory version check (2-1: Judges 1 and 2). Consumers keep their checkpoint and inbox in their own database. | **Judge 3**: a `PendingEvents` list inside grain state is cheaper (no extra writes in the normal case) and keeps Orleans storage; E's pattern only by ADR for state that must be queried in SQL. Judges 1 and 2: pending lists are invisible to SQL and can get stuck in a grain that never reactivates. |
| (iv) Single-module restore protocol (drain switch + feed epoch) | Not now (3-0). Restore = stop host, restore one database, start host. An epoch becomes mandatory the day any consumer checkpoints positions. Nobody claims per-module restore under live grains until a drain switch is drilled. | D: "independent restore" without a protocol exists only on paper. Accepted as a ban on claiming it. |

---

## Findings that came out of the debate (not in anyone's opening position)

Verified by running code unless marked:
- **The deploy and CI run as the Postgres superuser** (`Username=postgres` in `deploy/compose/docker-compose.yaml` and `.github/workflows/ci.yml`). No data isolation is real until that changes. (Critic D; confirmed by four others.)
- **The Orleans scripts use unqualified names**, so two copies can't share a database: database per module, not schema per module. (D; confirmed in the repo.)
- **`OrleansStorage` has no unique key**: two concurrent first writes of the same grain both succeed and leave two rows; one write is lost silently. A unique index fixes it. (Judge 2, on Postgres 16.)
- **Changing `ServiceId` hides all stored state.** (Judge 2.)
- **Postgres sequences are not commit ordered**: a reader paging by id skips late commits for good. (B found it in its own design; Judge 2 reproduced it.)
- **Roles need `SET ROLE <m>_owner` in migrations and `REVOKE CONNECT ... FROM PUBLIC`**, or the permissions silently don't apply. (Judge 2.)
- **The PingPong CLI was not AOT clean** (six IL2026/IL3050 errors from reflection JSON), although every paper said "CLI: AOT". Fixed on this branch. (Judge 3; fixed and verified by the thread.)
- **An Orleans 10.4 host published as Native AOT builds and then crashes at startup** (`FileNotFoundException: Orleans.Reminders`). (Judge 3.)
- **ConsoleAppFramework's CAF014 is met by compiling module-owned command files into the CLI.** (Judge 3; verified again by the thread under Native AOT.)
- **Module libraries that map endpoints need `EnableRequestDelegateGenerator` themselves**, and **a slim-builder AOT host needs `AddProblemDetails()`** or validation errors throw at run time despite a zero-warning publish. (Thread, in the spike.)
- **Workstation GC is always used on one CPU**, so GC-mode tuning is moot on the 1 vCPU VPS. (E's retraction, from Microsoft docs.)
- **Connection budget**: a pool of 8 per module overruns `max_connections` 40 at five modules; about 4 per module with `Minimum Pool Size=0`. (Judges 1 and 3; arithmetic, not measured.)

## Claims that were wrong

- "4-5 Orleans silos fit in 1 GB" (B): ignores the OS and Postgres; one fits.
- "One ServiceId per service" (C's assignment): ServiceId is per cluster.
- "The outbox row goes in the same transaction as the grain state" (E, round 1): not with stock grain storage.
- "Every deploy stalls 107 s" (C): that is a standby on a different address; a restart on the same address rejoins at once.
- "Per-module restore" claimed by several papers without saying how live grains and consumer positions are handled (D's round-2 point).
