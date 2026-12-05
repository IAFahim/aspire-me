# Judge 2: correctness and data integrity

Method: I read every paper and ran this repo's Orleans SQL (`db/migrations/0001`, `0003`) on a throwaway Postgres 16. "Spiked" means I ran it. Nothing in /home/claude/aspire-me was changed.

## 1. Scores (facts / fit / decoupling / growth)

| Critic | a | b | c | d | Reason |
|---|---|---|---|---|---|
| A | 7 | 9 | 6 | 7 | Its schema-per-module plan was wrong, but A corrected it. "No event infrastructure yet" is the most correct point in the debate. |
| B | 6 | 4 | 9 | 7 | "4-5 silos per GB" is wrong, and its own feed skipped late commits (spiked). The leading ADR is useful. |
| C | 7 | 8 | 4 | 5 | The ServiceId correction is right. In-process delivery ties every producer to every consumer being up. |
| D | 8 | 5 | 9 | 7 | The superuser and sequence-gap findings are both verified. Its role SQL is broken (spiked), and it overstates the restore risk. |
| E | 7 | 9 | 6 | 7 | The best budget in the debate. Its round-1 outbox was impossible, and its push relay writes into other modules' DBs. |

## 2. Rulings Q1-Q9

- **Q1 Repos.** One platform monorepo for the shared host; a service leaves on a trigger. Sides with A/C/D/E. I rejected "a leading ADR forces a split" (B): extraction cost lies in the data, not the repo. With a DB per module and pinned identifiers (section 5), a later split is a dump, a restore and one `UPDATE`.
- **Q2 CLIs.** One AOT CLI with `Commands/<Svc>/`, HTTP only. Sides with C/E and the revised A/B/D. A's glob trick stays an optional spike.
- **Q3 Databases.** One server; a database per service with 3 roles; a host-owned `platform` database for membership; a named grain storage per module. Sides with D/E/C. I rejected A's original schemas: I confirmed the Orleans functions use unqualified names, and with schemas grain state can't be restored per module.
- **Q4 Cooperation.** Facades in `X.Contracts`, and no grain calls across services. A producer-owned outbox; **consumers pull and keep their own checkpoint and inbox in their own DB**. Sides with D. I rejected E's push-into-inboxes: it needs cross-DB write rights, and it loses events when a consumer is restored (section 5, point 7).
- **Q5 Versioning.** JSON events with a source-generated context, additive changes only, v2 alongside v1, and a CI schema diff. Grain state keeps `[Id]`/`[Alias]`. Sides with B/D/E. I rejected A/C's Orleans serializer for integration events, because it ties consumers to Orleans types.
- **Q6 Aspire.** One AppHost per deploy unit; dev runs on the per-service roles, never `postgres`. Sides with A/C/E and the revised D.
- **Q7 AOT.** Silo on JIT+R2R. CLI, Migrate, relays and split-out CRUD APIs on AOT. Unanimous.
- **Q8 N+1.** The D/E step list, plus explicit `[GrainType("svc.x")]`, `REVOKE CONNECT`, the storage unique index (section 5) and a restore drill.
- **Q9 Docs.** `PLATFORM.md`, immutable ADRs, a README per service and a generated catalog (unanimous). Each README also lists its ServiceId and grain types as **frozen identifiers**.

## 3. Live disputes

**(i) Repo split rule.** Lagging triggers win. Record B's question in the creation ADR. A "yes" forces its own repo only when a real customer, licence or on-prem install is named. The lasting risk is data identity, not repo layout, and pinning that identity is free.

**(ii) Event infrastructure timing.** A is right about delivery and wrong about the write side. Build no relay, feed, inbox, epoch or broker until a real consumer exists. But the first grain whose facts others will need (Shop orders) writes an `outbox` row in its state's transaction from day one. A relay can be added later; outbox history can't be backfilled.

**(iii) Grain outbox.** **E wins, on one condition.** The grain persists its own row with raw Npgsql: `UPDATE ... WHERE version=@v; INSERT INTO outbox ...; COMMIT`. That gives real atomicity and makes stuck events queryable in SQL. The condition: Orleans single activation is not guaranteed under failure, so the version check is mandatory.

PendingEvents is acceptable only if the reminder is registered *before* the state write. Otherwise a crash leaves events stuck in a grain that may never reactivate. This repo also has no reminder tables or package yet.

C's no-relay delivery is rejected for four reasons:
- Producers must track an acknowledgement per consumer.
- A poison consumer pins its events forever.
- New consumers can't backfill.
- Delivering inside a grain turn deadlocks on a callback.

**(iv) Restore protocol.** Required, at the right granularity. Today the drain is "stop the host", and `restore.sh` already refuses while the host runs, so no per-module switch is needed yet. D overstates the grain risk. Per the stored procedure, a grain whose ETag is ahead of the restored row gets `InconsistentStateException`, not a silent overwrite. The real harms are stale reads and rewound feed positions. An epoch, or bumping the sequence past every consumer checkpoint, becomes **mandatory the day any consumer checkpoints positions**, and not before.

## 4. Must be spiked (ranked)

1. **E's grain pattern.** Two concurrent activations must produce one `InconsistentStateException` and no lost update. A kill after commit must leave exactly one outbox row. Compare against PendingEvents with the reminder registered first.
2. **PingPong into the shared host.** Keep the ServiceId, or `UPDATE ... SET serviceid` while drained, and add `[GrainType]`. Old players must still read back.
3. **Provisioning in Compose and in Aspire dev.** Check `SET ROLE` in Migrate, that the app role can't run DDL, and that it can't connect to other databases.
4. **Restore drills.** (a) One database with the host stopped, with consumers re-syncing through the epoch. (b) A point-in-time restore of all databases.
5. **Single-writer relay** with an advisory-lock leader during deploy overlap.
6. Outside my lens: heterogeneous silos with ADO.NET clustering, and the CAF014 glob.

## 5. My lens: what every critic missed

1. **`OrleansStorage` has no unique key.** Spiked: two concurrent first writes (`version NULL`) both returned version 1 and left two rows; the next update hit both. Under duplicate activation, one first write is lost silently, with no exception. A unique index on (grainidhash, graintypehash, n0, n1, graintypestring, coalesce(ext,''), serviceid), added as a *new* migration, fixes it: in the spike, the second writer failed with a unique violation. The function's comment promises a pessimistic lock it never takes.
2. **Changing ServiceId silently hides all state.** Spiked: rows written as `pingpong` read back as 0 rows under `platform`. D's `ServiceId=platform`, applied naively, would make PingPong's state unreadable.
3. **Grain type identity is implicit.** No `[GrainType]` exists in the repo, and `graintypestring` is part of the storage key. A rename orphans state, and two modules' `OrderGrain`s may collide (the exact default derivation is unverified).
4. **D's role SQL fails.** Spiked: tables created by `shop_migrate` are owned by `shop_migrate`. The default privileges declared for `shop_owner` never apply, so `shop_app` gets "permission denied". Migrate must `SET ROLE shop_owner` first.
5. **New databases grant CONNECT to PUBLIC.** Spiked: a role connected to a database it was never granted. Databases made by `POSTGRES_DB` or `AddDatabase` need `REVOKE CONNECT ... FROM PUBLIC`.
6. **In one process, roles are a guardrail, not a security boundary.** The host holds every password. The superuser finding (compose lines 32-33 and 52, ci.yml line 47) is verified; fix it before service #2.
7. **Per-database dumps are mutually inconsistent.** `pg_dumpall` takes them one after another. With push and mark-sent, a consumer restored to an earlier point loses events forever. Pull with a consumer-owned checkpoint recovers them, **if the producer keeps its `event_log` at least as long as backups are kept**. For whole-system recovery use a base backup plus WAL archiving, which restores every database to one instant (its cost on 1 GB is unverified). Keep per-database dumps for surgical restores.
8. **Sequence gaps are harmless; late commits are not.** Spiked: paging `id > cursor` permanently skipped a late-committing row. D's single-writer relay fixes it only with a leader lock. Consumers must never treat a gap as a missing event.
