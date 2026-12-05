# Four services: the critics' council and the ruling

Date: 2026-12-05. Plan under review: the first draft of [docs/services/PLAN.md](../../services/PLAN.md) (kept in git
history at the commit that adds this file). Five critics read it against the code and the rulebook
([ARCHITECTURE.md](../../ARCHITECTURE.md)) before any code was written. Their papers, unedited:
[A architecture and elegance](papers/critic-A.md), [B security and identity](papers/critic-B.md),
[C data and operations](papers/critic-C.md), [D frontend and CLI](papers/critic-D.md),
[E scope and "will it hold"](papers/critic-E.md).

Together they raised 60 findings: 15 blockers. Several critics found the same thing independently; those are
marked with every critic who found it. The plan was rewritten from this ruling. "Adopted" means the final plan does
what the critic asked; "changed" means it does something else, with the reason.

## Blockers

| # | Finding | Critics | Ruling |
|---|---|---|---|
| 1 | A base branch with no module proves nothing, and moving PingPong out of `src/` is ARCHITECTURE step 3, the riskiest step, hidden inside a "service" branch. | A, E | **Adopted.** `platform-base` is the platform with PingPong as module #1 (backend + CLI). `svc-pingpong` adds only PingPong's web folder and tour, like the other branches add theirs. |
| 2 | New grain type names (`pingpong.player`) and a new ServiceId would make every stored player unreadable. ARCHITECTURE requires "old players still read back". | A, C, E | **Adopted.** Freeze today's names: `[GrainType("player")]`, `[GrainType("leaderboard")]`, ServiceId `pingpong` (now the platform's, documented as frozen). Proof: a database written by the old host is migrated and read back by the new one. |
| 3 | Nobody creates the N databases; `CREATE DATABASE` cannot run in a transaction or `DO` block; per-database locks don't serialise server-wide roles. | C | **Adopted.** Migrate connects to `postgres`, takes one advisory lock for the whole run, walks an explicit list of databases, runs `CREATE DATABASE` alone, revokes PUBLIC connect at once, then roles, migrations, grants. Aspire's `AddDatabase` and Compose's `POSTGRES_DB` are dropped. |
| 4 | Migration identity and Orleans script placement undefined; a module prefix in recorded names re-runs PingPong's 0001. | C | **Adopted.** Bare file names recorded per database; one copy of the Orleans scripts in `db/orleans/`; `platform` gets main + clustering, `pingpong` gets main + persistence + the unique index. Embedded with explicit logical names. |
| 5 | `FOR UPDATE SKIP LOCKED` holds a lead only until the request commits, so two agents can get the same lead. | C, E, A | **Adopted.** SKIP LOCKED picks, a lease (`claimed_by`, `claimed_until`) holds. "Next" returns your current lead if you hold one; logging a call on an expired lease is 409. A 20-agent race test proves zero duplicates. |
| 6 | Swapping Office's people for Directory's in `platform-all` orphans rows that point at local ids. | A | **Adopted.** People and agents are keyed by account name (`alice`) in every module from the first table. |
| 7 | Module web code in `modules/*/web` cannot resolve `react` (Vite looks upward from the file) and Tailwind v4 does not scan outside its root. | A, D, E | **Adopted.** One `package.json` and lockfile at the repo root (like `Directory.Packages.props`), `@source` lines in the CSS, one `@plat/ui` alias. |
| 8 | Accent colours fail the plan's own contrast floor (brass 3.3:1, orange 3.3:1, raspberry 2.95:1 on dark; input border 1.27:1); module colours read as status colours. | D | **Adopted** D's revised tokens: module colour only on the switchboard lamps, ink for actions, one danger colour, text-safe light/dark pairs (4.8 to 8.6:1). |
| 9 | Cookie auth is not supported under Native AOT, its tickets can't be revoked, and keys vanish on container recreate. | B | **Changed the premise, kept the fix.** The host stays JIT (ruling 13), but B's design is simpler anyway: a random session token in memory, only its SHA-256 kept, checked by the same filter as the CLI's Bearer key. Sign out revokes it; a restart signs everyone out. |
| 10 | Domain join and logon have no caller identity: logon would be an open password checker. | B | **Adopted.** Join (operator only) returns a one-time machine secret, stored as SHA-256. Logon must present the computer name and that secret. |
| 11 | The LDAP parser runs in the shared host: a hostile length or nested filter can take down every module. | B, E | **Adopted with limits, not cut.** Built on `System.Formats.Asn1`'s `AsnReader`; 16 KB message cap, filter depth cap, connection cap, size and time limits, attribute allow-list, no anonymous bind, empty-password bind rejected. Off unless `Directory:Ldap:Enabled`; binds loopback only unless configured; a startup guard refuses a non-loopback bind outside Development. Fuzz-style test with random and truncated input. |
| 12 | "Localhost only" does not survive Docker: a published port opens on every interface, past ufw, with clear-text passwords. | B | **Adopted.** Compose publishes `127.0.0.1:3890` only; remote use is an SSH tunnel; the README says so. |
| 13 | The proposed AOT host in non-Orleans branches is a departure that buys little once PingPong is in the base. | A | **Adopted: dropped.** The host stays JIT as ARCHITECTURE says. Modules without grains stay `IsAotCompatible`, so a later split is still a move. |
| 14 | Base will shift under four branches built in parallel and force rebases. | E | **Adopted.** Office is built first as the pathfinder; anything it needs from the platform goes into base; base is tagged; the other branches are cut from the tag. Branches take merges from base, never rebases. |
| 15 | Dev will read "Directory" as a real Active Directory. | E | **Adopted.** The page header, README and tour say what it is not (no Kerberos, no SMB, Windows cannot join it) and name Samba AD DC as the real thing. |

## Should-fix (adopted unless noted)

- **Host owns `/api` and auth** (A S6): the kernel stays one interface; the host maps each module under `/api/<name>`
  and puts the auth filter on the group. Unknown `/api/*` is a JSON 404, never `index.html`. `/api` returns 401 JSON,
  never a redirect (D).
- **No key strings for databases** (A S5): `Platform.Data` (three modules use Npgsql, so the rule of two is met)
  registers a module's own `internal` database type; nothing else can name it.
- **One secret, derived passwords** (C 4): `PLATFORM_DB_SECRET`; each module's app password is HMAC-SHA256(secret,
  module). Migrate and host derive the same value; Compose carries one secret instead of five.
- **Pool caps everywhere, Orleans included** (C 5): max 4, min 0 per database; Postgres `max_connections=40`.
- **Grants re-run every time, per database** (C 3); the `OrleansQuery` revoke only where that table exists.
- **Time** (C 8): `timestamptz`, `TimeProvider`, one configured business time zone for "today" and "this week".
- **Backups loop over databases** (C 10).
- **PBKDF2 behind a concurrency cap, no pooled connection held during a hash, atomic lockout UPDATE that expires,
  one identical error for every failed bind** (B S1, C 7).
- **Operator key**: compare SHA-256 digests in fixed time, never in a `VITE_*` variable, rate-limit sign-in (B S2).
  CSRF: SameSite=Strict plus JSON-only bodies plus an Origin check (B S3).
- **Audit log append-only by grant**: the app login may INSERT and SELECT, not UPDATE or DELETE (B S5).
- **Never-log list with a test** (B N1); strict CSP header on the web app (B N2).
- **Office "as simple as possible"** (E 7): People, Leave, Assets. **Tasks cut.**
- **Telesales "acting as"** (D): one operator key has no agent identity, so the panel has an agent picker
  (`?agent=alice`) and the CLI `--agent`.
- **The wiring strip** (D): every page can show the `plat` command, the HTTP call and the tables behind what you are
  looking at. This is how Dev "sees how web, DB and CLI fit" inside the product. A test runs each listed command's
  `--help` so the strip cannot drift from the real CLI.
- **Switchboard lamps light when a module needs you** (D): each module answers `GET /api/<m>/attention` with a count
  (locked accounts, pending leave, callbacks due); the rail is information, not decoration.
- **CLI** (D): `PLAT_URL`, `PLAT_KEY`; `--json` on list commands; errors to stderr; exit codes 0 ok, 1 error, 2 not
  found, 3 rejected (validation or conflict), 4 not signed in.
- **"See if it holds" as scripted checks** (E 9): restart after `kill -9`, database down and back, the module's race,
  a fixed small load with numbers into `docs/BUDGET.md`, a one-database restore, role isolation.
- **Generated proof** (E 10): each module's TOUR transcript is produced by a script and stamped with the commit.
- **Departures listed in full** (A S7, C): see PLAN.md section 9.

## Changed or deferred

- **Generated TypeScript types from OpenAPI** (A S4): deferred. The web app is in the same repo and built by the same
  CI; the drift risk is caught by the web build plus the API smoke. Recorded as a departure; the trigger is the first
  consumer outside the repo.
- **`[RegisterCommands]` attribute so the CLI needs no registration lines** (A S2): adopted if it works under Native
  AOT with nested paths; otherwise one `app.Add<T>("x y")` line per command group. (Result recorded in PLAN.md.)
- **Directory accounts as platform sign-in** in `platform-all` (B S4, E cut list): **cut.** One operator key.
- **A CI check that service branches only touch their module folder** (E 2): nice, done as a script if time allows.
- **Screenshots from a container image** (E 11): **not done.** The Playwright browser download host is blocked by this
  sandbox's network policy. Pulling the same browser from another registry would be routing around that block, so the
  build does not. Screenshots are attempted only through tools this session is allowed to use; if none can reach the
  app, the tours say so and Dev gets a one-command script to take them on his machine. No mockups.

## Verdict on elegance (from A, accepted)

The core idea, a module is one folder compiled into every front end (host, CLI, web) under one name, is the elegant
part. The flaws came from bending the platform to fit the branch picture. Most fixes remove parts: no AOT host, no
kernel database helper, no per-module secrets, no Tasks, no directory sign-in.
