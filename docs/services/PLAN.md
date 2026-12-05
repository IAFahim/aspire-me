# Four services on the platform: plan (draft for the critics)

Ask (Dev, 2026-12-05): build three new services and give PingPong a face, each on its own branch, so each can be
seen and run alone:

1. **Directory**: "a PC Active Directory domain controller", in spirit.
2. **Office**: office management, as simple as possible.
3. **Telesales**: a telesales agent panel.
4. **PingPong**: the existing Orleans service, now with a web app on the new design.

Each needs a modern web UI, its own database, control from the CLI, and must show how web, API, database, CLI and
Aspire fit together. Dev's second message: build on the reviewed architecture (docs/ARCHITECTURE.md) and find "the
most elegant way".

This plan follows ARCHITECTURE.md. Where it departs, it says so (section 9).

---

## 1. Branches

```
claude/architecture-council
  └─ claude/platform-base          the platform with no product module: kernel, host, CLI, migrate, web shell, AppHost
       ├─ claude/svc-pingpong       base + modules/PingPong (moved from src/, gets a web app)
       ├─ claude/svc-directory      base + modules/Directory
       ├─ claude/svc-office         base + modules/Office
       ├─ claude/svc-telesales      base + modules/Telesales
       └─ claude/platform-all       merge of the four + the cross-module wiring, "does it hold together"
```

Each `svc-*` branch differs from `platform-base` by **one folder** under `modules/` plus one line each in the host,
the CLI and the AppHost. That diff *is* the demonstration that a service is a module, not a project fork. The merge
into `platform-all` should then be mechanical (one-line conflicts in the three composition files only).

---

## 2. Layout (ARCHITECTURE.md section 3, made real)

```
src/
  Platform.Modules/        IModule + AddModule/MapModule (+ IModule.Database, see 4). The whole kernel.
  Platform.Host/           composition root. Serves /api/<module>/..., the web app, /health. JIT only when a
                           module needs Orleans; otherwise Native AOT publishable.
  Platform.Cli/            `plat`, Native AOT. Compiles modules/*/cli/**/*.cs (CAF014 workaround).
  Platform.Migrate/        provisioning + migrations for every module database. Native AOT. Only admin login.
  Platform.AppHost/        Aspire: Postgres, migrate, host, Vite dev server, dashboard commands.
  Platform.ServiceDefaults/
  Platform.Web/            Vite + React 19 + TypeScript + Tailwind v4 shell and UI kit.
                           Compiles modules/*/web/**/*.tsx (same trick as the CLI).
modules/<X>/
  <X>.Contracts/  <X>.Module/  [<X>.Domain/ only PingPong]  cli/  web/  db/migrations/  tests/  README.md
tests/Platform.Tests/      kernel + architecture rules over compiled assemblies
```

**One idea, three times.** A module owns a folder. The host, the CLI and the web app each *compile in* what every
module folder offers (`Module`, `cli/`, `web/`) through one explicit registration line. Nothing is discovered by
reflection at run time.

---

## 3. The kernel (Platform.Modules), unchanged in spirit

```csharp
public interface IModule
{
    static abstract string Name { get; }                      // route prefix, db name, CLI verb, web route
    static abstract void AddServices(IHostApplicationBuilder b);
    static abstract void MapEndpoints(IEndpointRouteBuilder e);  // mapped under /api/<Name>
}
```

Plus one helper: `builder.AddModuleDatabase<TModule>()` registers a keyed `NpgsqlDataSource` from
`ConnectionStrings:<name>` with the pool limits of ARCHITECTURE section 5 (max 4, min 0), GSS off. A module wraps it
in its own `internal sealed class XDb` so no other module can name it.

---

## 4. Databases, logins, migrations

- One Postgres server; database per module named by `IModule.Name`; roles `<m>_owner` (NOLOGIN) and `<m>_app`
  (LOGIN), as PingPong does today, generalised.
- `Platform.Migrate --all` (or `--db office`): migrations are embedded resources compiled from
  `modules/*/db/migrations/*.sql` (resource name carries the module), so the binary needs no files beside it and stays
  Native AOT. For each module: create database if missing, roles, `REVOKE CONNECT ... FROM PUBLIC`, `SET ROLE
  <m>_owner`, apply, grant the app login DML only. Advisory lock per database.
- App passwords: `<M>_APP_PASSWORD` env vars. Aspire generates one secret parameter per module.
- Data access: raw Npgsql, hand-written SQL, no ORM (ARCHITECTURE section 8). Records map rows by hand.

## 5. Host, API, auth

- Endpoints under `/api/<module>/...`; the SPA is served from `wwwroot` with fallback to `index.html` for any
  non-API path. Problem Details everywhere; validation errors are 400 with field errors (the web shows them inline,
  the CLI prints them).
- **Auth, one mechanism for the whole platform:** an operator key (Aspire secret parameter / env `PLATFORM_API_KEY`).
  CLI sends `Authorization: Bearer <key>`. The web signs in once by POSTing the key to `/api/session`, which sets an
  HttpOnly, SameSite=Strict cookie. `/health` and the static files are open; every `/api/*` route needs one of the two.
  Directory does not become the platform's login in the single-service branches (they must stand alone); in
  `platform-all` see section 7.
- Orleans: only PingPong has grains. The silo is added by PingPong's branch (host gains Orleans packages and
  `AddPlatformSilo`, clustering on a `platform` database, PingPong's named grain storage on `pingpong`). In the
  other branches the host has no Orleans at all, which is what lets them publish Native AOT.

## 6. The four modules

### Directory ("domain controller", honestly scoped)
What it is: a small directory service modelled on Active Directory's objects, with a read-only **LDAPv3** listener so
standard tools can query it (`ldapsearch -H ldap://localhost:3890 -x -b dc=corp,dc=example`).
- Objects: organisational units (tree), users (sAMAccountName, display name, mail, enabled, OU), security groups
  (members: users and groups, nested), computers (name, OS, OU, joined, last seen).
- Passwords: PBKDF2-SHA256, 600k iterations, per-user salt; never returned. Account lockout after 5 failed binds
  within 15 min.
- Group Policy, simplified: a policy is a set of typed settings (min password length, screen lock minutes, USB storage
  allowed, wallpaper URL) linked to OUs; **effective policy** for a computer or user = merge down the OU path, nearer
  OU wins. Shown in the UI as a resolved table with "inherited from".
- "Domain join" and "logon" from a PC: `plat directory computers join PC-042 --ou Workstations` returns a one-time
  machine secret; `plat directory logon --computer PC-042 --user alice` binds, records a logon event, returns the
  user's groups and the computer's effective policy (what a real DC hands a workstation at logon).
- LDAP: simple bind (users) and anonymous-off by default; search with base/one/sub scope, filters `&`, `|`, `!`,
  equality, presence, substring on common attributes; returns objectClass, cn, sAMAccountName, mail, memberOf,
  member, distinguishedName. Read only. No TLS (bind on localhost only by default).
- What it is not: not Kerberos, not SMB/NETLOGON, a Windows PC cannot join it, no replication, no schema extension.

### Office (as simple as possible)
Three things a small office actually tracks, around one list of people:
- **People** (name, role, email, team).
- **Tasks**: a three-column board (to do, doing, done), assignee, due date.
- **Leave**: request, approve or decline; a "who's out this week" strip.
- **Assets**: laptops, monitors, phones; who has what.
One page per thing. No permissions model inside Office.

### Telesales
- Campaigns; leads (name, company, phone, status new/contacted/callback/won/lost, owner); agents.
- **"Next lead" dialer queue**: an agent asks for the next lead to call; Postgres `FOR UPDATE SKIP LOCKED` hands out
  each lead to exactly one agent, callbacks due first. Proved by a concurrency test.
- Log a call: outcome, duration, notes, next callback time. Lead status moves with the outcome.
- Panel: calls today, connects, conversion, a per-agent leaderboard, callbacks due, a small hourly calls chart.
- No real telephony: the "call" is the agent clicking dial, a timer, and an outcome form.

### PingPong
Moves from `src/PingPong.*` into `modules/PingPong/`. Grain types get frozen ids (`pingpong.player`,
`pingpong.leaderboard`). Web: leaderboard, player page, a "rally" control; polls every 2 s.

## 7. `platform-all`: how they meet

Modules never reference each other in the single-service branches. In `platform-all`:
- Office and Telesales want "who are the people / agents". Each declares a tiny **port** in its own Contracts
  (`IOfficePeopleSource`, `ITelesalesAgentSource`) with a default local implementation. The **host** (composition
  root) adds adapters that implement those ports with Directory's facade `IDirectoryLookup` (users in a group).
  Result: Office's people and Telesales' agents come from the directory, and neither module references Directory.
- Platform sign-in additionally accepts a directory account in group `Platform Admins`.

## 8. Web design (frontend-design skill applied)

Subject: the back office of a small company, run by one technical person. Audience: that person, at a desk, daily.
Primary job: see state at a glance, act in two clicks, trust the numbers.

- Concept: **a switchboard.** A narrow left rail of four module "jacks", each with its own colour; the open module's
  colour runs as a thin live line along the top. The rest is quiet: dense tables, generous line height, numbers in
  tabular figures.
- Type: **Schibsted Grotesk** (headings, UI) + **Source Serif 4** for nothing but long text (policy descriptions, notes).
  Self-hosted via @fontsource, no CDN.
- Colour: paper `#F3F5F7`, ink `#0E1726`, line `#D5DBE3`; module accents Directory `#0B7A75` (teal), Office `#B7791F`
  (brass), Telesales `#C2255C` (raspberry), PingPong `#E8590C` (ball orange). Dark theme from the same tokens.
- Quality floor: keyboard focus visible, reduced motion respected, labels on every input, `Intl` for dates/numbers,
  empty states that say what to do, destructive actions confirm.
- The one memorable thing: the switchboard rail. Everything else stays disciplined.

## 9. Departures from ARCHITECTURE.md (proposed)

1. **Web app.** ARCHITECTURE.md has no UI. Added `Platform.Web` with `modules/<X>/web/`, mirroring `modules/<X>/cli/`.
2. **Host AOT when no grain module.** ARCHITECTURE says the host is JIT; here only when Orleans is present.
3. **Ports owned by the consumer** (section 7) instead of the consumer referencing the producer's Contracts, so the
   single-service branches stay independent. The host owns the adapters.
4. **Auth.** ARCHITECTURE.md is silent beyond PingPong's admin key. One operator key + cookie for the platform.

## 10. Verification per branch

Build (warnings as errors), unit + architecture tests, Postgres tests (roles, migrations, the module's tricky query:
lockout, SKIP LOCKED, effective policy), `aspire`/AppHost run with dashboard commands, CLI end to end against the
running host, web screenshots (if a headless browser is available here), `psql` look at each database. LDAP checked
with `ldapsearch`.
