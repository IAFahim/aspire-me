# Critic D: Data isolation hard-liner

**Thesis.** Repos, CLIs and processes are packaging. What actually couples services is shared data: a table two services read, a join, a grant, or a grain one service calls on another's state. Get the data rule right and you can change everything else later. Get it wrong and every "separate repo" is a lie.

**Finding in today's code:** the committed Compose file gives `migrate` and `host` the login `Username=postgres`, which is the superuser. While that is true, every isolation rule is just a good intention. Fix it before service #2.

## Q3 Databases (core answer)

- **One Postgres server per machine** (about 52 MB measured). Add another server only when a trigger fires: a different major version, different durability settings, its own machine, or a noisy neighbour.
- **One database per service, not a schema per service.**
  1. Postgres can't join across databases unless you install `dblink` or `postgres_fdw`, so never install them. A cross-service join then becomes impossible, not just forbidden. With schemas, it is one `GRANT` away.
  2. The Orleans scripts use unqualified names (`OrleansQuery`, `WriteToStorage`). With schemas, they would depend on each role's `search_path`, or every service would share one copy of the scripts, one Orleans version and one blast radius (FACTS).
  3. `pg_restore --clean -d shop` cannot touch `office`.
  4. Moving a service to another machine is a dump, a restore and a new connection string.
  The cost is a few MB of disk and one connection pool per service. Keep `Max Pool Size` around 10.
- **Three roles per service**, created by one idempotent platform provisioning script. That script is the only thing that ever uses the superuser.
  ```sql
  CREATE ROLE shop_owner NOLOGIN;
  CREATE ROLE shop_migrate LOGIN PASSWORD :'p1' IN ROLE shop_owner;
  CREATE ROLE shop_app LOGIN PASSWORD :'p2';
  CREATE DATABASE shop OWNER shop_owner;
  REVOKE ALL ON DATABASE shop FROM PUBLIC;
  GRANT CONNECT ON DATABASE shop TO shop_migrate, shop_app;
  -- in shop, as shop_migrate:
  ALTER DEFAULT PRIVILEGES FOR ROLE shop_owner GRANT SELECT,INSERT,UPDATE,DELETE ON TABLES TO shop_app;
  ALTER DEFAULT PRIVILEGES FOR ROLE shop_owner GRANT EXECUTE ON FUNCTIONS TO shop_app;
  ```
  Add a matching `pg_hba.conf` line: `host shop shop_app,shop_migrate samenet scram-sha-256`.
- **Migrations per service.** They live in `services/shop/db/migrations/*.sql`, including the Orleans scripts pinned to that service's Orleans version. `Shop.Migrate` (a copy of `PingPong.Migrate`) applies them as `shop_migrate`. The app role cannot run DDL.
- **Backups per service.** `backup.sh shop` runs `pg_dump -d shop -Fc`. A nightly `pg_dumpall --globals-only` saves the roles. A restore stops **only shop's host**, and it regenerates a `feed_epoch` value so that consumers detect the rewind (see Q4).
- **Orleans: one cluster per service, and the service owns its tables.** For example `ServiceId=shop`, `ClusterId=shop-prod`, with membership and storage tables in the `shop` database. Several clusters can share one database, separated by `DeploymentId`/`ServiceId` (FACTS). Don't do it: that is shared-DB thinking applied to Orleans.
  - Concession: if several modules share one process to save RAM, the membership table belongs to that host, because it is plumbing. Each module still registers its own grain storage against its own database: `AddAdoNetGrainStorage("shop", shopConn)`.

**Why "one shared DB with schemas and good intentions" fails.** Every shortcut is one line: a view across schemas, a `GRANT SELECT` "just for a report", a superuser connection string (as today). At 11 pm a solo developer takes it. Six months later, renaming a column in shop breaks office, and neither compile time nor deploy time catches it. Good intentions don't stop that. Permission errors do.

## Q4 Cooperation

- **Default: events.** Each service writes its events to an `outbox` table in its own database, in the same transaction as the change they describe.
- **The Orleans catch:** stock ADO.NET grain storage commits in its own transaction, so a grain cannot write an outbox row atomically with its state. My proposed pattern (unverified here):
  1. Grain state carries a `PendingEvents` list with stable `[Id]`s, so it is saved atomically with the rest of the state.
  2. After `WriteStateAsync`, the grain inserts those events into `outbox` with `ON CONFLICT (event_id) DO NOTHING`.
  3. The grain clears the list on its next write.
  4. `OnActivateAsync`, plus a reminder that exists while the list is non-empty, re-flushes anything left over.
  Plain Npgsql data uses a true same-transaction outbox.
- **Transport, with no broker on a 1 GB VPS:**
  1. The publisher exposes `GET /events?after={pos}&epoch={id}`.
  2. A single relay loop moves outbox rows into `event_log` and assigns positions. It must be one writer: Postgres sequences are not transactional, so a reader that pages by id would skip rows that commit late.
  3. The consumer, in one transaction in **its own** database, applies the side effect, inserts the event into `inbox(event_id PK)` and advances its checkpoint.
  4. `LISTEN/NOTIFY` is only a wake-up signal.
  5. Trigger to add NATS JetStream: more than about 5 consumers on one feed.
  6. Avoid MassTransit v9 (commercial) and Wolverine (incomplete AOT).
- **Sync calls: narrow, HTTP only**, to the owning service's public API. Use them only when the caller needs a *current* answer (stock at checkout). Each call has a timeout and a defined degraded behaviour. Everything else is answered from local read models fed by events.
- **Grain calls across services: banned.** A cross-service grain call is hidden data coupling:
  - It forces both services into one cluster and one membership table.
  - It ships the other service's Orleans binary types into your assembly.
  - Both services then have to deploy in lockstep.
  - It is a synchronous read of the other service's private state: a shared table with a method in front.
  The architecture test fails if any `Shop.*` assembly references `Office.Domain*`.
- **Contracts packaging:** `Shop.Contracts` (HTTP DTOs) and `Shop.Events` (records plus a source-generated `JsonSerializerContext`). Neither has package dependencies, and they are the **only** projects another service may reference.

## Q5 Versioning

- Event type names carry a version: `shop.order-placed.v1`. Changes within a version are additive only, and consumers are tolerant readers.
- A breaking change becomes `.v2`, published alongside v1 until every consumer has moved. An ADR retires v1.
- Events go over the wire as JSON, never with the Orleans serializer.
- Commit an `events.schema.json` with a test that fails on any breaking diff.
- Add `/v1/` HTTP routes once there is an outside consumer.

## Q1 Repos

Hybrid. One monorepo with `services/<svc>/{src,db,tests,docs}`, each with its own `.slnx`. That way a forbidden cross-service reference shows up in one diff and fails one architecture test. The rule: a service moves to its own repo when it gets its own release cadence, its own language or an outside consumer. Its `*.Contracts` and `*.Events` then become NuGet packages.

## Q2 CLIs

One executable per service (`shop`, `office`), each talking HTTP only to its own API. Because of CAF014, a single CLI would have to reference every service's Contracts. An optional `dev` dispatcher runs `dev-<svc>` from `PATH`, the way git runs subcommands. CLIs never touch databases; for that, use `psql` with the service's role.

## Q6 Aspire

Both. A per-service `Shop.AppHost` runs the service alone with its own Postgres. A `Platform.AppHost` runs everything on one Postgres resource with `AddDatabase` per service and publishes the Compose file for each machine. Dev must use the per-service roles too, via the provisioning SQL (possibly `WithCreationScript`, unverified), so cross-database mistakes fail on the laptop.

## Q7 AOT

| Process | AOT | Note |
|---|---|---|
| Silo | No | Orleans doesn't support AOT. Use ReadyToRun + TieredPGO. |
| Split API (minimal API + `NpgsqlSlimDataSourceBuilder`) | Yes | |
| CLI | Yes | |
| Migrate | Yes | Raw Npgsql, no EF. |
| Relay / consumer workers | Yes | Raw Npgsql, no EF. |
| Gateway (YARP) | ReadyToRun | AOT status unverified. |

## Q8 Adding service N+1

1. `dotnet new svc -n Office` creates `services/office/`.
2. Add it to `platform/provision/services.txt`, run provisioning, and put the passwords in `.env`.
3. Copy the Orleans scripts into its migrations. Set `ServiceId=office`, `ClusterId=office-prod`.
4. Write `SERVICE.md`: the data it owns, events it publishes and consumes, and queries it exposes.
5. Wire it into `Platform.AppHost` and Compose. Add `backup.sh office` to the backup timer.
6. If it consumes events: reference the publisher's `*.Events` package, add `inbox`/checkpoint migrations, and register the feed URL.
7. Run the architecture test and a restore drill of office alone.

## Q9 Docs

- `docs/PLATFORM.md` is the rulebook (these data rules).
- `docs/adr/NNNN-*.md` records cross-cutting decisions and event retirements.
- Each service has `services/<svc>/docs/SERVICE.md` with a fixed ownership table.
- Today's `PLAN.md` becomes PingPong's service plan.
- A new event or sync query means an edit to the owning service's `SERVICE.md`, plus an ADR if it is breaking.

## Three strongest attacks on my position

1. **Ceremony for one person on 1 GB.** Every service needs 3 roles, a database, a migrate container, a backup job, an outbox, a relay and an inbox. My answer is that a service is a bounded context, not a table: shop and inventory are one service. Even so, the fixed cost per service is real.
2. **Joins and atomicity are gone.** A checkout across services needs sagas, and reporting needs a read-model service. Draw the boundaries wrong and I have turned a `JOIN` into a distributed-systems problem.
3. **The Orleans outbox is home-grown and untested.** Stock grain storage can't share a transaction with an outbox. The pending-events pattern has subtle failure modes: duplicates, and events stuck in a grain that never reactivates. A bug there silently loses integration events, which is worse than an honest shared table.
