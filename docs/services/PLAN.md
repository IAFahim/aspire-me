# Four services on the platform: the plan as built

Ask (Dev, 2026-12-05): three new services plus a face for PingPong, each on its own branch, each with a modern web
UI, its own database and CLI control, showing how web, API, database, CLI and Aspire fit together, and "see if it
holds". Then: build on the reviewed architecture, "the most elegant way".

1. **Directory**: a "PC Active Directory domain controller", in spirit (section 6 says exactly what it is not).
2. **Office**: office management, as simple as possible.
3. **Telesales**: a telesales agent panel.
4. **PingPong**: the existing Orleans service, now with a web app.

This is the plan after five critics attacked the first draft ([ruling](../council/services/RULING.md), draft in git
history). It follows [ARCHITECTURE.md](../ARCHITECTURE.md); every departure is in section 9.

**Read [ADDITIONS.md](ADDITIONS.md) next.** Two more councils ([ruling](../council/services/RULING-2.md)) changed the
module shape (a framework-free `<X>.Core` behind four doors), identity, IDs and realtime. Where they differ,
ADDITIONS.md wins.

---

## 1. Branches

```
claude/architecture-council
  └─ claude/platform-base       ARCHITECTURE step 3: the platform, with PingPong (backend + CLI) as module #1
       ├─ claude/svc-office      + modules/Office          (built first: the pathfinder; platform fixes go to base)
       ├─ claude/svc-directory   + modules/Directory       (cut from base after Office)
       ├─ claude/svc-telesales   + modules/Telesales       (cut from base after Office)
       ├─ claude/svc-pingpong    + modules/PingPong/web    (PingPong's backend is already in base)
       └─ claude/platform-all    merge of the four + the one cross-module port, "does it hold together"
```

A service branch adds one folder under `modules/` and one registration line in the host and the AppHost. The CLI,
the migrations and the web app find a module folder at compile time. Branches take merges from base, never rebases.

## 2. Layout

```
package.json                 one npm workspace root and lockfile (like Directory.Packages.props for npm)
src/
  Platform.Modules/          IModule + AddModule. The whole kernel. No packages beyond ASP.NET.
  Platform.Data/             UseModuleDatabase<TDb>: a module's own internal Npgsql type, pool caps, derived login.
  Platform.Host/             composition root: /api/<module>, auth, the web app, /health. JIT (Orleans).
  Platform.Cli/              `plat`, Native AOT. Compiles modules/*/cli/**/*.cs.
  Platform.Migrate/          creates databases and roles, applies migrations. Native AOT. The only admin login.
  Platform.AppHost/          Aspire: Postgres, migrate, host, Vite dev server, dashboard commands.
  Platform.ServiceDefaults/
  Platform.Web/              Vite + React 19 + TypeScript + Tailwind v4: shell, UI kit (@plat/ui), compiles modules/*/web.
db/orleans/                  the one copy of the Orleans scripts
modules/<X>/
  <X>.Contracts/ <X>.Module/ [<X>.Domain/ PingPong only] cli/ web/ db/migrations/ tests/ README.md TOUR.md
tests/Platform.Tests/        kernel, auth, migrate, architecture rules over compiled assemblies
```

**One idea, three times.** A module is a folder with one name. The host composes its `Module` (one explicit line),
the CLI compiles its `cli/`, the web app compiles its `web/`, Migrate embeds its `db/migrations/`. The name is the
route prefix (`/api/office`), the database (`office`), the logins (`office_owner`, `office_app`), the CLI verb
(`plat office`) and the web route (`/office`).

## 3. Kernel and host

- `IModule` is unchanged from ARCHITECTURE section 3. The host maps each module's endpoints under `/api/<Name>` and
  owns authentication on that group. Unknown `/api/*` paths are JSON 404; every other path serves the web app.
- Orleans: a grain module calls `builder.UsePlatformSilo(...)` from its own `AddServices`; the helper configures the
  silo once (clustering on the `platform` database) and lets each grain module add its named storage. With
  `Platform:Modules=office` no silo starts.
- `Platform.Data`: `builder.UseModuleDatabase<OfficeDb>("office", ds => new OfficeDb(ds))` registers the module's
  `internal sealed` database type only. The connection string is derived (section 4), pool max 4, min 0, GSS off.

## 4. Databases, logins, migrations

- One Postgres server (`max_connections=40`). Databases: `platform` (Orleans clustering) plus one per module.
- **One secret.** `PLATFORM_DB_SECRET`; a module's app password is HMAC-SHA256(secret, module name). Migrate and
  host derive the same value. The host receives the server address and the secret, never the admin login.
- **Migrate** (Native AOT, admin login to the `postgres` database): one advisory lock for the whole run; for each
  database in order: `CREATE DATABASE` if missing (alone, outside any transaction), `REVOKE CONNECT ... FROM PUBLIC`,
  roles `<m>_owner` (NOLOGIN) and `<m>_app` (LOGIN, derived password), `SET ROLE <m>_owner`, apply migrations each in
  its own transaction recorded by bare file name in that database's `schema_migrations`, then re-grant the app DML on
  every table and sequence. Orleans: `platform` gets main + clustering, `pingpong` main + persistence + its unique
  index. Module migrations are embedded from `modules/*/db/migrations/*.sql`.
- Raw Npgsql, hand-written SQL, `timestamptz` everywhere, `TimeProvider` for now, one `Platform:TimeZone` for
  "today" and "this week".

## 5. Auth (one mechanism)

- Operator key `Platform:ApiKey` (Aspire generates it). CLI: `Authorization: Bearer $PLAT_KEY`.
- Web: `POST /api/session {key}` (rate limited) creates a random session token kept in memory as its SHA-256 and
  sets cookie `plat_session` (HttpOnly, SameSite=Strict, Secure on https, Path=/api). `DELETE /api/session` revokes.
  A restart signs the browser out.
- Both checked by one filter; keys compared as SHA-256 digests in fixed time. Cookie-authenticated unsafe requests
  must carry an `Origin` equal to the host. `/api` answers 401 JSON, never a redirect.
- Response headers: strict CSP, `X-Content-Type-Options`, `Referrer-Policy`. Never logged: keys, passwords, session
  tokens, machine secrets, connection strings (a test checks the log output).

## 6. The four modules

### Directory (a directory service shaped like Active Directory; not a domain controller)
- Objects: OUs (a tree), users (`sAMAccountName`, display name, mail, enabled), security groups (members: users and
  groups, nested, cycle-safe), computers (name, OS, OU, joined, last logon). Every object has a distinguished name.
- Passwords: PBKDF2-SHA256, 600,000 iterations, 16-byte salt; at most two hashes at a time; no pooled connection held
  while hashing. Lockout: one atomic `UPDATE` (5 failures in 15 minutes locks for 15 minutes, then expires). Every
  failed bind gives the same error.
- Group Policy, simplified: policies with typed settings (minimum password length, screen lock minutes, USB storage
  allowed, wallpaper https URL) linked to OUs. **Effective policy** of a user or computer = merge down its OU path,
  nearer OU wins, each value shown with the OU it came from.
- **Join** (operator) creates a computer and returns a one-time machine secret (only its SHA-256 is stored).
  **Logon**: the computer presents its name and secret plus the user's name and password; Directory checks the
  password, records the logon, and answers with the user's groups and the effective policy: what a DC hands a
  workstation at logon. `plat directory logon PC-042 alice` simulates it.
- Audit log of binds, logons, joins and changes; the app login may insert and read it, not change or delete it.
- **LDAP (read only)**: off unless `Directory:Ldap:Enabled`; loopback only unless `Directory:Ldap:Bind` says
  otherwise (refused outside Development); simple bind for users (no anonymous, empty password rejected); search with
  base, one-level and subtree scope; filters `&`, `|`, `!`, equality, presence, substring; a fixed attribute list.
  Decoded with `System.Formats.Asn1`; 16 KB per message, filter depth 8, 16 connections, 500 entries, 5 s per search.
  Clear text, so it is for this machine or an SSH tunnel. `plat directory export` prints LDIF.
- **What it is not**: no Kerberos, no NTLM, no SMB or NETLOGON, no DNS, no replication, a Windows PC cannot join it.
  For a real domain controller on Linux, use Samba AD DC.

### Office (as simple as possible)
People (account name, name, team, email), Leave (request, approve or decline once, "who's out this week"), Assets
(laptops and phones: assign, return, history). Three pages. Tasks were cut by the council.

### Telesales
- Campaigns, leads (name, company, phone, status new/contacted/callback/won/lost), agents (account names).
- **Next lead**: `FOR UPDATE SKIP LOCKED` picks, a 10-minute lease holds; callbacks due first; you get your own lead
  back if you already hold one; logging a call on an expired lease is 409.
- Log a call: outcome, duration, notes, callback time; the lead's status follows the outcome.
- Panel: today's calls, connects, wins, conversion, callbacks due, per-agent table, calls per hour. No telephony: dial
  is a timer and an outcome form, and the page says so. "Acting as" an agent: `?agent=alice`, `--agent alice`.

### PingPong
Moves to `modules/PingPong/`. Grain types frozen at today's names (`player`, `leaderboard`), ServiceId `pingpong`
frozen, so existing players read back (proved). Routes move under `/api/pingpong`; the separate admin key is replaced
by the operator key. Web (branch `svc-pingpong`): leaderboard, player page, rally control.

## 7. `platform-all`: how they meet

Office asks "who are the people?" through a port in its own Contracts (`IPeopleSource`) whose default reads Office's
own table. In `platform-all` the host (composition root) binds it to an adapter over Directory's facade
(`IDirectoryLookup`), keyed by account name. Neither module references the other; an architecture test checks it.

## 8. Web design (frontend-design skill + the council's tokens)

- Subject: the back office of a small company run by one technical person, at a desk, daily. Job: see what needs
  you, act in two clicks, trust the numbers.
- Concept: **a switchboard.** A left rail of module jacks. A jack is unlit until its module has something waiting
  (locked accounts, pending leave, callbacks due), then its lamp lights with a count. Module colour appears only there
  and in a thin line under the open module's header. Actions are ink. One status colour: danger.
- **Wiring strip**: every page can open a strip showing the `plat` command, the HTTP call and the tables behind the
  current view. This is the answer to "how web, DB and CLI fit", inside the product.
- Tokens (light / dark): exchange `#ECEEE9`/`#121614`, card `#F8F9F6`/`#1A201C`, ink `#161C18`/`#E6EAE4`, muted
  `#4F5A52`/`#A3ADA5`, edge `#707A72`/`#7D877F`, danger `#B42318`/`#FF8A7A`. Lamps: Directory `#0A6B66`/`#4CC2B8`,
  Office `#85570A`/`#E2A84C`, Telesales `#AD1F4D`/`#F27BA1`, PingPong `#B2440A`/`#F7955C`.
- Type: Schibsted Grotesk (self-hosted), system monospace only for identifiers and commands. Sentence case,
  tabular numbers, `Intl` for dates and numbers, `…` in loading states.
- Floor: visible focus, reduced motion, labels on every input, inline field errors from the API, empty states that say
  what to do, destructive actions confirm, state in the URL.

## 9. Departures from ARCHITECTURE.md

1. **Web app** (`Platform.Web`, `modules/<X>/web/`): ARCHITECTURE has no UI. Same compile-in pattern as the CLI.
2. **Two roles per module, not three**: no `<m>_migrate` login; Migrate uses the admin login and `SET ROLE <m>_owner`.
3. **One derived secret** instead of a generated password per module.
4. **Auth**: one operator key and an in-memory browser session; ARCHITECTURE only had PingPong's admin key.
5. **PingPong's API changed**: routes under `/api/pingpong`, operator key instead of `X-Admin-Key`, `plat pingpong`
   instead of `pingpong`.
6. **Consumer-owned port** in `platform-all` (section 7) instead of Office referencing Directory's Contracts.
7. **An LDAP listener inside the shared host**, with the limits in section 6.
8. **TypeScript types are hand-written**, not generated from OpenAPI (the trigger is a consumer outside the repo).
9. Kept as the rulebook says: host JIT, `Platform:Modules`, ADR + README + BUDGET line + restore drill per module.

## 10. Verification per branch

Build with warnings as errors; unit and architecture tests; Postgres tests that fail (not skip) in CI without a
database; AppHost run; CLI end to end; `psql` on each database; a `hold` script (kill -9 restart, database down and
back, the module's race, a small load into `docs/BUDGET.md`, a one-database restore, role isolation); LDAP checked
with `ldapsearch`. Each module's `TOUR.md` transcript is generated by a script and stamped with the commit.
Screenshots only if a browser this session may use can reach the app (see the ruling).
