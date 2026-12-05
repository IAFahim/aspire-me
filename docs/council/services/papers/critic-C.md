# Critic C: data, Postgres and operations

Scope: docs/services/PLAN.md against ARCHITECTURE.md sections 5, 8, 9, 13, 14 and the code on `claude/platform-base`
(PingPong.Migrate, AppHost, SiloSetup, db/migrations, Compose, backup scripts, CI).

Checked by running, against a throwaway `postgres:17` container:
- `CREATE DATABASE` inside `DO $$ ... $$` fails ("cannot be executed from a function"); inside a multi-statement
  command it fails ("cannot run inside a transaction block"). It must be sent alone.
- **Advisory locks are per database.** Session 1 holds `pg_advisory_lock(42)` in database `a`; session 2 gets
  `pg_try_advisory_lock(42) = true` in database `b`. A per-database lock does not serialise anything cluster-wide.
- After `REVOKE ALL ON DATABASE a FROM PUBLIC`, a fresh login cannot connect to `a`, but **can still connect to `b`
  (any newly created database) and to `postgres`**. ARCHITECTURE section 14 item 2 claims "app role cannot connect
  elsewhere"; that is false for the maintenance database.

Ranking: 3 blockers, 7 should-fix, 2 nice-to-have.

---

## 1. BLOCKER: nobody defines how the N databases get created, and the plan's lock does not protect it

Today the database is created by two different things depending on the mode: Aspire `AddDatabase` creates it in run
mode, and Compose relies on `POSTGRES_DB: pingpong` (the image creates exactly one database). Migrate never creates a
database; it connects *into* `pingpong`. The plan says "For each module: create database if missing" with an
"advisory lock per database", which does not work as written:

- `CREATE DATABASE` cannot run in a transaction, a `DO` block or a multi-statement command (verified). It must be its
  own single-statement `NpgsqlCommand`, after a `SELECT FROM pg_database` check.
- It must be issued from a connection to some other database (`postgres`), so Migrate's input changes from "admin
  connection to pingpong" to "admin connection to the server".
- Roles are cluster-wide and advisory locks are per database (verified), so two concurrent runs (CI retry, a second
  `compose up`, dev + test) can both see "role missing" and one dies on `CREATE ROLE`.
- Keeping Aspire `AddDatabase` means dev creates databases owned by `postgres` while production has Migrate create
  them: two code paths, and the tested one is not the deployed one.

**Simplest correct design.** Migrate takes one admin connection string to the server (database `postgres`):
1. `pg_advisory_lock(K)` **in `postgres`**, held for the whole run (one lock, not one per database).
2. Per database, in a fixed order (`platform` first): ensure `<m>_owner`, `<m>_app`; if missing,
   `CREATE DATABASE "<m>" OWNER <m>_owner` (alone); then at once, still from `postgres`,
   `REVOKE ALL ON DATABASE <m> FROM PUBLIC; GRANT CONNECT ON DATABASE <m> TO <m>_app`.
3. Open a connection to `<m>`, `SET ROLE <m>_owner`, apply pending migrations, grant (finding 3).
- AppHost: no `AddDatabase` at all; Migrate gets `WithReference(postgres)`. Compose: drop `POSTGRES_DB`, health check
  `pg_isready -d postgres`.
- Database and role names are spliced into DDL: validate `^[a-z][a-z0-9_]{1,30}$` and reject `postgres`,
  `template0`, `template1`, and `platform` as a module name.
- `--all` stops at the first failing database and exits non-zero, so Compose's `service_completed_successfully`
  keeps the whole host down. For one owner that is right (no half-migrated host), but say it in the README.

## 2. BLOCKER: migration identity, Orleans script placement and embedded-resource names are undefined

Three things the plan leaves open, and each one breaks an existing database if guessed wrong:

- **`schema_migrations` keys.** The existing `pingpong` database recorded `0001_orleans_main.sql` ...
  `0004_orleans_storage_one_row_per_grain.sql`. If the new name "carries the module" (`pingpong/0001_...`,
  `PingPong.db.migrations._0001_...`), Migrate thinks 0001 is pending and fails on `CREATE TABLE OrleansQuery`.
- **Which Orleans script goes in which database.** `OrleansQuery` (0001) is needed in *both* `platform` and
  `pingpong`, because each ADO.NET provider reads its queries from its own connection. `platform` needs
  0001 + 0002 (clustering); `pingpong` needs 0001 + 0003 + 0004 (persistence + unique index). ARCHITECTURE says one
  copy in `db/orleans/`; the plan says everything comes from `modules/*/db/migrations`. Copying the scripts into
  PingPong's folder breaks "one copy"; leaving them out leaves `platform` with no source. `IModule.Database` is
  mentioned ("see 4") but never defined, and Migrate (AOT, no module references) cannot call it anyway.
- **Resource names.** MSBuild's default manifest name for `..\..\modules\X\db\migrations\0001_x.sql` mangles
  directories (dots, `_`-prefixed digit segments, hyphens to underscores) and is easy to get wrong silently.

**Design.**
- Record the **bare file name**, as today. A build-time test asserts file names are unique within each database's list.
- Embed with an explicit `LogicalName="db/%(RecursiveDir)%(Filename)%(Extension)"` using a `**` include, and add a
  test that lists `GetManifestResourceNames()` against the files on disk.
- Migrate holds the database list in code, one line per database, which replaces the AppHost line the plan counts:
  ```csharp
  Db("platform", orleans: [Main, Clustering]);
  Db("pingpong", orleans: [Main, Persistence]);   // + modules/PingPong/db/migrations (0004 moves there, same name)
  Db("office");
  ```
  Shared Orleans scripts live once in `db/orleans/` with their current names; module files keep their own.
- The old `pingpong` database keeps dead clustering tables and membership rows; that is harmless. Optionally add a
  later migration that drops them, but not in this change.

## 3. SHOULD-FIX: the grant step does not generalise, and "cannot connect elsewhere" is not true

- `GrantAppAsync` ends with `REVOKE ... ON OrleansQuery, schema_migrations`. In `office`, `directory` and
  `telesales` there is no `OrleansQuery`, so a copy-paste generalisation fails on the first run. Revoke
  `schema_migrations` always, and `OrleansQuery` only when `to_regclass('orleansquery') IS NOT NULL`.
- Keep the current **re-grant on every run** (`GRANT ... ON ALL TABLES/SEQUENCES/FUNCTIONS`) instead of
  `ALTER DEFAULT PRIVILEGES`. It is simpler and correct because the host never runs before Migrate finishes. Write
  that down, so nobody "fixes" it into default privileges and forgets the `FOR ROLE <m>_owner` clause.
- Any login can connect to `postgres` and to any database created before its `REVOKE` (verified). Add
  `REVOKE CONNECT ON DATABASE postgres FROM PUBLIC` (the admin is a superuser or the owner, so it is unaffected).
  Test the claim as a matrix: every `<m>_app` against every database, and only its own may connect.
- The plan silently drops ARCHITECTURE's `<m>_migrate` login ("Only admin login"). That is the right call: Migrate
  holds the admin password anyway, so a per-module migrate login adds N passwords and protects nothing. Record it as
  departure 9.5.

## 4. SHOULD-FIX: one password per module costs N secrets everywhere for a guardrail ARCHITECTURE calls "not security"

With five databases (`platform` + four modules) the plan needs five Aspire parameters and five Compose variables.
`aspire publish` emits every connection string twice (`ConnectionStrings__x-db` and `ConnectionStrings__x_db`), plus
seven `X_ADMIN_DB_*` variables per `AddDatabase` reference (see the current compose file). Each new module then means
an `.env` edit on the server, and a forgotten value stops Migrate ("role does not exist yet").

What the roles buy inside one process is **a wrong wiring fails loudly**, not secrecy. Keep the roles and drop the
N secrets:
- One secret, `PLATFORM_DB_SECRET`. Password of `<m>_app` = base64url(HMAC-SHA256(secret, "pg:" + m)), computed the
  same way in Migrate and in the host (about 5 lines, AOT-safe).
- The host gets one base string, `ConnectionStrings__postgres-app` (`Host=...;Port=...`), and builds
  `Database=<m>;Username=<m>_app;Password=<derived>;Maximum Pool Size=4;Minimum Pool Size=0;Gss Encryption Mode=Disable`
  inside `AddModuleDatabase<T>()`.
- Result: zero per-module lines in the AppHost and in Compose, constant `.env`, and rotation stays "change one value,
  `compose up -d`". A leaked log line still exposes only one database.
- A fallback that is just as safe in-process: one shared app password for all `<m>_app` roles. Either way, not N.

## 5. SHOULD-FIX: the connection budget leaks through Orleans, and Postgres is not sized for 1 GB

- The Orleans ADO.NET providers do not use the module's `NpgsqlDataSource`. They open `NpgsqlConnection(connString)`
  through the provider factory, which uses Npgsql's global pool for that string, with the default
  **Maximum Pool Size = 100**. `SiloSetup` passes the raw string. So clustering (`platform`) and storage
  (`pingpong`) are uncapped, and a keyed `pingpong` data source would be a *second* pool on top.
- Fix: the same helper builds the Orleans strings, with `Maximum Pool Size=2` for `platform` and 4 for storage.
  PingPong gets no keyed data source unless it runs SQL outside grains.
- Budget: 3 SQL modules x 4 + storage 4 + clustering 2 = 18, plus Migrate 1, `pg_dump` 1, psql 2, and
  `superuser_reserved_connections` 3, so about 25. Compose leaves Postgres at its defaults (`max_connections=100`,
  `shared_buffers=128MB`). Set `command: postgres -c max_connections=40 -c shared_buffers=64MB` (or 96MB) and
  record the measured `pg_stat_activity` peak in `BUDGET.md`.
- Pool exhaustion is a 15 s wait and then an exception, not a queue. Findings 6 and 7 are where it actually bites.

## 6. BLOCKER: "next lead" with `FOR UPDATE SKIP LOCKED` does not hand a lead to exactly one agent once the request commits

A row lock lives only until commit. The agent's "call" lasts minutes and spans several HTTP requests, so after
"next lead" returns, the lock is gone and the next agent gets the same lead. A concurrency test that holds
transactions open will pass while the real flow double-assigns. A transaction held open across HTTP requests would
also burn one of four pooled connections per agent.

**Design: SKIP LOCKED only to pick, plus a persisted lease.**
```sql
-- next lead (one statement, one short transaction); @now from TimeProvider
WITH mine AS (                        -- idempotent: a double click or a page reload returns the same lead
  SELECT id FROM lead WHERE claimed_by = @agent AND claim_expires_at > @now LIMIT 1),
pick AS (
  SELECT id FROM lead
  WHERE campaign_id = @campaign
    AND status IN ('new','callback')
    AND (status = 'new' OR callback_at <= @now)
    AND (claim_expires_at IS NULL OR claim_expires_at <= @now)
    AND NOT EXISTS (SELECT FROM mine)
  ORDER BY (status = 'callback') DESC, callback_at NULLS LAST, created_at, id   -- callbacks due first
  LIMIT 1
  FOR UPDATE SKIP LOCKED)
UPDATE lead SET claimed_by = @agent, claim_expires_at = @now + interval '15 minutes'
WHERE id IN (SELECT id FROM mine UNION ALL SELECT id FROM pick)
RETURNING *;
```
- **Log call** is `UPDATE ... WHERE id = @id AND claimed_by = @agent` and clears the claim. Zero rows means 409:
  "your claim expired and the lead moved on". An abandoned lead comes back by itself when the lease runs out.
- Add a partial index: `(campaign_id, status, callback_at, created_at) WHERE status IN ('new','callback')`.
- Decide whether a callback goes back to its owning agent first; that is a product rule, but the query has to know.
- Tests run on committed transactions: N agents in parallel get N distinct leads; a double "next" returns the same
  lead; an expired claim is re-issued; a late "log call" after expiry gets 409.

## 7. SHOULD-FIX: Directory lockout and PBKDF2 against a pool of 4

- Lockout as read-check-write in C# races: 20 parallel wrong binds all read `failed=4` and all pass. Do it in one
  statement:
  `UPDATE account SET failed = CASE WHEN first_failed_at > @now - interval '15 min' THEN failed + 1 ELSE 1 END,
  first_failed_at = CASE ... END, locked_until = CASE WHEN <new failed> >= 5 THEN @now + interval '15 min' END
  WHERE id = @id RETURNING locked_until`.
  Reset on success in the same statement that records the logon event.
- Check `locked_until` **before** hashing. PBKDF2 at 600k iterations costs roughly 0.2 to 0.5 s of CPU on one vCPU,
  so a locked account must not cost CPU.
- **Never hold a pooled connection or a transaction across the hash.** Read the salt and hash, release the
  connection, verify, then run the one `UPDATE`. Otherwise four concurrent LDAP binds take Directory's whole pool,
  and the UI and `plat directory` stall behind them.

## 8. SHOULD-FIX: time is unspecified (lockout windows, leases, "today", "this week", hourly chart)

- Use `timestamptz` everywhere and send UTC `DateTime` (Npgsql 6+ throws on `Kind=Local` for `timestamptz`). Leave
  dates are `date` mapped to `DateOnly`, not midnight timestamps.
- Pick one clock. Pass `@now` from `TimeProvider` (already registered in the host) into every lease, lockout and
  due-callback query, so tests use `FakeTimeProvider` instead of sleeping 15 minutes. Do not mix it with SQL `now()`
  in the same rule.
- "Calls today", "who's out this week" and the hourly chart need a business time zone. The containers run UTC.
  Add `Platform:TimeZone` (IANA) and bucket with `date_trunc('hour', at AT TIME ZONE @tz)`; the chart then survives
  DST days.

## 9. SHOULD-FIX: PingPong data continuity contradicts ARCHITECTURE section 13 step 3

The plan accepts that freezing `[GrainType("pingpong.player")]` (and maybe `ServiceId`) orphans existing rows.
ARCHITECTURE section 13 step 3 says "Prove old players still read back". Pick one, in the ADR:
- **Nothing deployed with real data** (likely): say so, and start clean. Rename the volume
  (`pingpong-postgres-data` to `platform-postgres-data`) so no orphan rows or dead membership tables linger, and
  strike the read-back requirement.
- **Something deployed**: freeze the ids to what is stored now. `ServiceId` stays `"pingpong"`, and the grain types
  are Orleans' defaults for the current classes (expected `player` and `leaderboard`; confirm with one read-back
  test before freezing). Namespaced names can wait for the second grain module, when a collision is real.

Either way, the compose-smoke restore drill should start from a dump taken with the *old* image. That is the only
test that proves the move.

## 10. SHOULD-FIX: backups and restore are hard-wired to `pingpong`

`backup.sh` and `restore.sh` name the `pingpong` database, and the compose smoke globs `pingpong-*.dump`.
- `backup.sh`: loop over `SELECT datname FROM pg_database WHERE NOT datistemplate AND datname NOT IN ('postgres','platform')`,
  one `pg_dump -Fc` each, named `<db>-<UTC stamp>.dump`. A new module is then backed up with no script edit.
  `platform` holds only membership, which a restart rebuilds, so it is skipped until reminders arrive.
- `restore.sh <db> <dump>`: stop host, `pg_restore -d <db> --clean --if-exists --single-transaction`, run Migrate,
  start host. One process means "restore one module" still stops all of them, as ARCHITECTURE already says.
- A fresh server works because `compose up` runs Migrate first (roles and database exist), then the restore. Say so
  in the README.
- In `platform-all`, Telesales agents and Office people point at Directory users across databases. Restoring
  Directory alone can leave dangling ids. Store a stable directory `guid` (not a serial) in the consumers and show
  "unknown user" instead of failing.

## 11. SHOULD-FIX: tests and CI

- **Keep the env-gated real-Postgres tests; no Testcontainers needed.** CI has a Postgres service, and Docker and
  the Aspire persistent container cover local runs. But `Assert.SkipWhen` makes a misnamed variable look green. Set
  `PLATFORM_TEST_REQUIRE_DB=1` in the CI job, so a skip becomes a failure.
- Isolate tests by data (a campaign or OU per test), not by transaction rollback: SKIP LOCKED and lockout need
  committed, concurrent transactions.
- Generalise `PostgresTests` from PingPong to every database: no DDL, no role changes, the connect matrix
  (finding 3), Migrate `--all` twice (second run applies 0), and **two Migrate runs at once** (finding 1).
- Prove ARCHITECTURE section 14 item 1: clustering in `platform` and grain storage in `pingpong`, each under its own
  non-superuser app login, survive a host restart.
- CI jobs per branch: `build-test`, `postgres` (migrate + db tests + host/CLI smoke), `compose-smoke` (with the
  per-database restore drill), `native-aot` (CLI, Migrate, and in non-Orleans branches the host, **run**, not just
  published), `web` (typecheck + `vite build`), plus an `ldapsearch` step on the Directory branch.
- Pin one Postgres major everywhere. CI uses `postgres:17`, Compose `18.6`, and Aspire its own default; 0004 already
  depends on 15+.

## 12. NICE-TO-HAVE

- **StartupGuard per data source.** It now checks only `pingpong-db`. Run `DatabaseLogin.Describe` once per
  module string (one query each at startup) so a misconfigured admin string on any module refuses to start.
- **Connection-string key names.** The new key names (`ConnectionStrings:pingpong` instead of `pingpong-db`) change
  the deployed `.env`. With finding 4 the question disappears. Otherwise list the rename in the upgrade notes,
  as PLAN.md did for `PINGPONG_APP_PASSWORD`.

---

## The simplest correct shape, in one paragraph

One Postgres (pinned major, `max_connections=40`). One Migrate, given one admin string to `postgres` and one
`PLATFORM_DB_SECRET`. It takes one advisory lock in `postgres`, walks an explicit list of databases
(`platform` + modules), creates database and roles, revokes PUBLIC connect, applies shared Orleans scripts and module
files keyed by bare file name, and re-grants. The host gets one base connection string and the same secret, and
derives each module's string with the pool caps built in, Orleans' strings included. Telesales uses SKIP LOCKED to
pick and a lease column to hold. Directory never holds a connection across PBKDF2. Backups loop over databases.
CI fails when the database tests skip.
