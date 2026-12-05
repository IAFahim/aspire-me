# plat: Operation and Maintenance Manual

Effectivity: branch `claude/platform-all`. Four modules (Directory, Office, Telesales, Ping pong) in one host,
one CLI (`plat`), one web app, one Postgres server.

Applies to: .NET 10, Postgres 18, Orleans 10, Aspire 17, Caddy 2.

---

## 00 Introduction

### 00-00 How to use this manual

Each procedure is a **task** with a number, `TASK cc-ss-nn`: chapter, section, task. A task lists what you need,
then numbered steps, then the result you must see. Do the steps in order. If the result is different, go to the
fault isolation table in chapter 45 and look up what you saw.

Three kinds of notice appear before the step they apply to:

> **WARNING:** Doing this wrong loses data or opens the system to people who should not have it.

> **CAUTION:** Doing this wrong stops the service or leaves it in a state that needs a manual fix.

> **NOTE:** Information that makes the step easier. Nothing breaks if you ignore it.

### 00-10 Conventions

| Item | Meaning |
|---|---|
| `$ command` | Type this in a shell. |
| `<id>` | Put the value in. Do not type the angle brackets. |
| Operator | Whoever holds the operator key. Sees every module. Break-glass only. |
| User | A Directory account. Sees the modules its policies allow and does what its roles allow. |
| Agent | An MCP client holding an agent token issued by a user. Acts as that user, never as the operator. |
| Door | A way in to the same rules: HTTP, CLI, MCP or web. |

### 00-20 CLI exit codes

Every `plat` command ends with one of these. Scripts can test them.

| Code | Meaning | HTTP behind it |
|---:|---|---|
| 0 | Done. | 2xx |
| 2 | Not found. | 404 |
| 3 | Refused: a field is wrong, or the request conflicts with what is stored. The message names the field. | 400, 409, 503 |
| 4 | Not allowed: not signed in, wrong password, or the role is missing. | 401, 403 |

---

## 05 Limits

Every limit below is enforced in the module's `Core` project, so every door enforces it the same way. A value
outside a limit is refused with exit code 3 (HTTP 400) and a message that states the limit.

### 05-10 Directory

| Item | Limit |
|---|---|
| Account name | 1 to 20 characters: a to z, 0 to 9, `.`, `_`, `-`; starts with a letter or digit. Never changes. |
| Password | 8 to 256 characters. Stored as PBKDF2-SHA256, 600,000 iterations, 16-byte salt. |
| Group or policy name | 1 to 64 characters: a to z, 0 to 9, `.`, `_`, `-`. |
| Computer name | 1 to 15 characters: A to Z, 0 to 9, `-`. |
| OU path | 1 to 16 names joined by `/`, each 1 to 64 characters. |
| Display name | 1 to 128 characters. |
| Lockout | 5 failed sign-ins in 15 minutes lock the account for 15 minutes. |
| Group nesting | Any depth. A cycle is refused. |
| LDAP | 16 KB per message, filter depth 8, 16 connections, 500 entries, 5 s per search. |

### 05-20 Office

| Item | Limit |
|---|---|
| Account | 1 to 64 characters: letters, digits, `-`, `_`, `.`. |
| Asset tag | 1 to 32 characters: letters, digits, `-`, `_`, `.`. |
| Email | One `@` between a name and a domain with a dot, at most 254 characters, no spaces. |
| Leave | At most 366 days in one request. A decision (approve or decline) is final. |
| Note | At most 200 characters. |
| Deletes | None. The app login has no DELETE right on any Office table. |

### 05-30 Telesales

| Item | Limit |
|---|---|
| Lead name, company | 1 to 100 and at most 100 characters. |
| Phone | 3 to 32 characters: digits, spaces, `+`, `-`, `(`, `)`; at least 3 digits. |
| Notes | At most 2000 characters. |
| Lease | An agent holds a lead for 10 minutes. After that, another agent can take it. |
| Callback | Must be in the future. Required for the `callback` outcome, refused for the others. |

### 05-40 Ping pong

| Item | Limit |
|---|---|
| Hits in one rally | 1 to 1000. |

### 05-50 Host

| Item | Limit |
|---|---|
| Sign-in attempts | 10 per minute per client address. |
| Role and app cache | 30 seconds. Every membership, OU or policy change clears it at once. |
| Database connections | 4 per module pool. |

---

## 10 Description and operation

### 10-00 The system

```
                 web (React)      plat (CLI)       agents (MCP)
                      \               |               /
   Caddy (TLS, HTTP/3) ── host: one process, Orleans silo + HTTP API + /mcp + LDAP (read-only)
                                      |
                      Postgres: platform | pingpong | directory | office | telesales
```

One **host** runs every module. Each module has its own database, its own pair of database roles and its own
code folder (`modules/<Name>`). A module never references another module's code. The host is the only place
where two modules meet (`src/Platform.Host/Wiring`).

Each module is split the same way:

| Part | Holds | Depends on |
|---|---|---|
| `<X>.Core` | Records, rules, decisions, the operations. Pure functions: time and ids are passed in. | `System.*`, `Platform.Core` |
| `<X>.Postgres` | The store: SQL against the module's database. | Core, Npgsql |
| `<X>.Module` | HTTP endpoints and service wiring. | Core, Postgres |
| `<X>.Mcp` | MCP tools and the A2UI surface. | Core |
| `cli` | `plat <x> ...` commands. | Core |
| `web` | The module's pages. | `@plat/ui` |
| `db/migrations` | SQL files, applied in name order. | |

Because the rules live only in Core, the whole business can run with no host at all: `plat` with a
`postgres://` URL loads every module's Core and store and runs them in its own process (TASK 20-30-01).

### 10-10 Directory

A directory service shaped like Active Directory: OUs in a tree, users, security groups that nest, computers,
and a small Group Policy. Distinguished names look like AD: `CN=carol,OU=sales,OU=corp,DC=plat,DC=local`.

It is the platform's identity provider. A user signs in with a Directory account. Their **roles** come from the
groups they reach through membership, at any depth. Their **apps** (the modules they see) come from the `apps`
setting of the policies linked to their OU path; the nearest OU wins.

What a user sees at a computer is three filters, applied in order:

1. Installed: the modules the host runs (`Platform:Modules`).
2. Computer: the `apps` policy of the computer's OU.
3. User: the `apps` policy of the user's OU.

`plat directory desk <computer> <user>` prints each step and where it came from.

> **NOTE:** Apps decide what is **shown**. Roles decide what is **allowed**. A module hidden by policy is hidden in
> the web app, in `plat status` and in every MCP tool list. A request that needs a role is refused without it,
> whatever is shown.

### 10-20 Office

People, leave and assets. Office keeps its own people table. When a Directory runs in the same host, Office asks
it about anyone it does not know yet: the list shows Directory users, and the first leave request or asset
assignment for one of them copies the person into Office. A Directory account with no mail address, or one that
is disabled, is nobody to Office.

### 10-30 Telesales

Campaigns, leads and calls. An agent asks for the next lead and holds it for 10 minutes. Only the holder can log a
call on it. The outcome sets the lead's status. The panel sums today's calls per agent and per hour.

### 10-40 Ping pong

The reference module. A player pings, the server pongs and counts hits in an Orleans grain stored in Postgres.

### 10-50 Data

| Database | Owner role (no login) | App role (the host logs in as this) |
|---|---|---|
| platform | platform_owner | platform_app |
| pingpong | pingpong_owner | pingpong_app |
| directory | directory_owner | directory_app |
| office | office_owner | office_app |
| telesales | telesales_owner | telesales_app |

The app role may read and write rows. It cannot change tables, roles or the migration record. Each app role's
password is `HMAC-SHA256(PLATFORM_DB_SECRET, "login:" + database)`, so one secret gives every module its own
password and no password is stored anywhere. The host checks at start-up that it is connected as a
least-privilege role and logs one line per database.

All keys are UUID version 7 (time-ordered). All times are `timestamptz`.

### 10-60 Realtime

The host sends change events on `/api/events` (server-sent events). The web app keeps one stream per browser,
shared between tabs, and lights a module's lamp when something waits for you. `plat events` prints the same
stream.

---

## 20 Standard practices: start and stop

### TASK 20-10-01 Start everything for development (Aspire)

Need: Docker running, .NET 10 SDK, Node 22.

1. `$ npm ci`
2. `$ dotnet run --project src/Platform.AppHost`
3. Open the Aspire dashboard link it prints.

Result: resources `postgres`, `migrate` (finished), `host` (healthy) and `web` (Vite). The operator key is the
parameter `platform-api-key` in the dashboard.

### TASK 20-20-01 Start the host by hand against Postgres

1. Start Postgres 18.
2. Create every database and role:
   `$ dotnet run --project src/Platform.Migrate -- "Host=<host>;Port=5432;Username=postgres;Password=<admin>"`
   with `PLATFORM_DB_SECRET` set.
3. Build the web app: `$ npm run build` (it writes into the host's `wwwroot`).
4. Start the host from `src/Platform.Host` with:

| Variable | Value |
|---|---|
| `ConnectionStrings__platform-server` | `Host=<host>;Port=5432` (address only, no user) |
| `PLATFORM_DB_SECRET` | the same secret as step 2 |
| `Platform__ApiKey` | the operator key, 32 characters or more |
| `Platform__Modules` | optional, `*` (default), a list such as `pingpong,office`, or `none` |
| `Directory__Ldap__Enabled` | optional, `true` to open read-only LDAP |
| `ASPNETCORE_ENVIRONMENT` | `Production` |

> **CAUTION:** Start the host from `src/Platform.Host`, or set the content root there. Started anywhere else it
> finds no `wwwroot`, and every web page answers "The web app is not built into this host".

> **WARNING:** Never give the host the Postgres admin login. It refuses to start outside Development as a
> superuser, a role creator or a database owner, but the admin password must not be on the machine's host
> process at all.

Result: `GET /health` answers 200. The log shows `Database <name>: connected as least-privilege role <name>_app`
five times.

### TASK 20-20-02 Start for production (Compose)

1. Build the images: `$ npm ci && npm run build`, then
   `$ dotnet publish src/Platform.Host -c Release -t:PublishContainer -p:ContainerRepository=platform-host` and the
   same for `src/Platform.Migrate`.
2. Copy `deploy/compose/.env.example` to `.env` and fill it in.
3. `$ docker compose -f docker-compose.yaml -f docker-compose.edge.yaml up -d` in `deploy/compose`.

Result: `postgres` healthy, `migrate` exited 0, `host` up on 127.0.0.1 only, `caddy` on 80, 443/tcp and 443/udp.

> **NOTE:** `docker-compose.yaml` is generated: `aspire publish --project src/Platform.AppHost/Platform.AppHost.csproj -o deploy/compose`.
> Do not edit it by hand. Put changes in the AppHost, or in `docker-compose.edge.yaml`.

### TASK 20-30-01 Run the whole business with no host

1. Set `PLAT_URL=postgres://<host>:5432` and `PLATFORM_DB_SECRET`.
2. Use any `plat` command.

Result: `plat status` prints `binding local: every module runs inside plat, as operator`. Every module's rules
and store run inside the CLI process. Ping pong runs against an in-memory store in this mode (Orleans state is a
binary format and Orleans does not run under Native AOT) and says so.

### TASK 20-40-01 Stop

Stop the host with SIGTERM. A SIGKILL is also safe: every write is committed before the HTTP answer, and grain
state is in Postgres. Sessions of signed-in users live in the host's memory and are lost; users sign in again.

---

## 30 Operating procedures

### TASK 30-10-01 Set up a directory

Need: operator key in `PLAT_KEY`, or a user with `directory.admin`.

1. `$ plat directory ous add corp` and `$ plat directory ous add corp/sales`
2. `$ plat directory users add carol --name "Carol Shaw" --mail carol@example.com --ou corp/sales`
   (the password is read from the terminal or stdin)
3. `$ plat directory groups add sales --ou corp/sales`
4. `$ plat directory groups add-member sales carol`
5. `$ plat directory groups grant sales telesales.agent`
6. `$ plat directory policies set sales-desk --apps telesales,pingpong`
7. `$ plat directory policies link sales-desk corp/sales`

Result: `plat login carol` then `plat status` shows `carol [telesales.agent]`, Telesales and Ping pong lit, and
Directory and Office hidden with the reason `policy sales-desk at corp/sales`.

### TASK 30-10-02 Join a computer

1. `$ plat directory join PC-042 --ou corp/sales --os "Windows 11"`
2. Record the machine secret. It is shown once.

> **WARNING:** Only the SHA-256 of the machine secret is stored. If it is lost, join the computer again.

Result: `plat directory desk PC-042 carol` lists the modules carol sees at PC-042.

### TASK 30-20-01 Request and decide leave

1. `$ plat office leave request grace --from 2027-01-11 --to 2027-01-13 --kind holiday`
2. As a user with `office.approver`: `$ plat office leave approve <id>` (or `decline`).
3. `$ plat office leave out --week 2027-01-11`

Result: grace is listed as out. A second decision on the same request is refused with exit code 3.

### TASK 30-20-02 Hand out and take back an asset

1. `$ plat office assets add LT-001 --kind laptop`
2. `$ plat office assets assign LT-001 carol`
3. `$ plat office assets return LT-001`

Result: an asset has one holder at a time. Assigning an asset that is out is refused until it is returned.

### TASK 30-30-01 Work a lead

Need: role `telesales.agent`.

1. `$ plat telesales leads next`
2. Call the number yourself.
3. `$ plat telesales calls log <lead> --outcome won --seconds 240`
   (outcomes: `no-answer`, `connected`, `callback` with `--callback <time>`, `won`, `lost`)
4. `$ plat telesales panel`

Result: the panel counts the call. If more than 10 minutes passed between steps 1 and 3, step 3 is refused with
exit code 3; take the next lead.

### TASK 30-40-01 Play

1. `$ plat pingpong players ping alice -m hello`
2. `$ plat pingpong players rally alice --hits 50`
3. `$ plat pingpong players list`

---

## 40 Agents (MCP and A2UI)

### 40-10 Description

Two MCP doors serve the same tools:

| Door | Transport | Who |
|---|---|---|
| `/mcp` on the host | Streamable HTTP, stateless | An agent token in `Authorization: Bearer`. The operator key is refused with 403. A request from a foreign browser origin is refused. |
| `plat mcp` | stdio | Whoever `plat` is signed in as, or `PLAT_TOKEN`. The operator key is refused. |

Tools are named `<module>_<verb>` and carry all four MCP annotations (read-only, destructive, idempotent, open
world). A tool list shows only tools of modules in the user's apps, and only tools whose role the user holds.
Calls are checked against roles again on the server.

Each module has one A2UI v1.0 surface, a display-only template for an agent's UI:
`pingpong/leaderboard`, `office/out-this-week`, `telesales/lead-card`, `directory/desk`.

### TASK 40-20-01 Give an agent access

1. Sign in as the user: `$ plat login carol`
2. `$ plat token new my-agent --days 30`
3. Give the token to the agent. It is shown once.
4. To end it: `$ plat token revoke my-agent`

Result: the agent's `tools/list` holds the tools carol can see and use. In the recorded tour that is 11 tools
(Ping pong 4, Telesales 7) where the operator's view holds 29.

---

## 45 Fault isolation

| What you see | Likely cause | Action |
|---|---|---|
| Web page says "The web app is not built into this host" | Host started outside `src/Platform.Host`, or `npm run build` not run. | TASK 20-20-01, CAUTION. |
| Host stops at start: "Module database '<x>' needs Postgres" | A module that needs Postgres is installed but no server is configured. | Set `ConnectionStrings__platform-server` and `PLATFORM_DB_SECRET`, or leave the module out with `Platform__Modules`. |
| Host stops at start: Address already in use | Another host, or an Orleans port (silo 11111, gateway 30000 by default) still bound. | Stop the other process, or set `Platform__Orleans__SiloPort` and `GatewayPort`. |
| Host log: connected as a role that is not least-privilege, then stops | The connection string carries a user, or migrate was not run. | Give the host the address only; run migrate. |
| `plat` exit 3: "The database dropped the connection. Try again" | Postgres restarted and the pooled connections died. The host has already cleared the pool. | Run the command again. Reads are retried once by `plat` by themselves. |
| `plat` exit 4 after the host restarted | Sessions live in the host's memory. | `plat login` again. Agent tokens are stored and survive. |
| `plat` exit 4: "This needs the role <role>" | The user's groups do not grant it. | TASK 30-10-01 steps 4 and 5. Changes apply at once. |
| A module is missing from the switchboard for one user | The user's or the computer's policy `apps` leaves it out. | `plat directory desk <computer> <user>` names the policy and OU. |
| Sign-in refused for a correct password | The account is locked (5 failures in 15 minutes), or disabled. | Wait 15 minutes, or `plat directory users unlock <account>`. The Directory lamp counts locked accounts. |
| Office says "No person with the account <x>" for a Directory user | The account has no mail address or is disabled. | Add the mail address in the Directory, or add the person to Office by hand. |
| `/mcp` answers 403 | The operator key was used, or the request came from a foreign origin. | Issue an agent token (TASK 40-20-01). |
| HTTP/3 not used by browsers | UDP 443 closed in the firewall. | Open UDP 443. Caddy offers h3 with an `Alt-Svc` header on every HTTP/2 answer. |

---

## 50 Servicing

### TASK 50-10-01 Apply new migrations

1. Run migrate again (TASK 20-20-01 step 2, or `docker compose up -d`, which runs it before the host).

Result: `migrate: done, 5 databases, <n> files applied`. Running it with nothing new prints `0 files applied`.
Two migrates at once are safe: one advisory lock covers the whole run.

> **NOTE:** Migrate re-applies grants on every run. A table added by a later migration gets the app role's
> read and write rights without a line in the migration. A right a migration takes away (Office has no DELETE)
> stays taken away.

### TASK 50-20-01 Back up

1. `$ deploy/backup/backup.sh` (from anywhere; it reads `deploy/compose/.env`)
2. Copy `deploy/backup/dumps/<time>` off the machine.

Result: one folder with a `.dump` per database. The newest 14 folders are kept.

> **WARNING:** A backup on the same disk is not a backup.

### TASK 50-20-02 Restore

1. `$ deploy/backup/restore.sh deploy/backup/dumps/<time>`

Result: the host is stopped, every database is restored, migrate runs again, the host starts.

> **CAUTION:** The script refuses to restore while the host still runs. Grains cache state in memory; restoring
> under a running host would serve stale data.

### TASK 50-30-01 Rotate secrets

| Secret | How |
|---|---|
| `PLATFORM_DB_SECRET` | Change it in `.env`, then `docker compose up -d`. Migrate sets every app role's new password before the host starts. |
| `PLATFORM_API_KEY` | Change it in `.env`, restart the host. |
| A user's password | `plat directory users password <account>` |
| An agent token | `plat token revoke <label>`, then `plat token new`. |

---

## 60 Testing and checks

| Check | Command | What it proves |
|---|---|---|
| Unit, property and Postgres tests | Build, run migrate against a test server, then run each suite: `tests/Platform.Tests`, `tests/Platform.Quality`, `modules/*/tests/*` | 350 tests. Rules, stores against real Postgres, role isolation, HTTP, CLI, MCP. |
| Quality gates | `tests/Platform.Quality` | No comments in C#; cyclomatic complexity at most 4 in Core and 6 elsewhere; every Core method compiles alone; Core uses no clock, randomness, I/O or network; no module references another. Writes `docs/COMPLEXITY.md`. |
| Web | `npm test`, `npx tsc --noEmit` | Pages, A2UI payloads, one event stream per browser. |
| Recorded tour | `scripts/tour-all.sh` | Every door against Postgres in Production, kill -9 and a database restart. Writes `docs/TOUR-ALL.md`. |
| Containers | `scripts/smoke-compose.sh` | The Compose stack with Caddy: every module, HTTP/3, restart, backup and restore. |
| HTTP/3 | `scripts/http3-check.sh` | A QUIC-only client through Caddy to the host. |
| Screenshots | `scripts/screenshots-all.sh` and one per module | Real pages, light and dark, in `docs/screenshots`. |
| Benchmarks | see `docs/BENCH.md` | Scalar against SIMD where the data is a column of numbers. |
| Native AOT | `dotnet publish src/Platform.Cli -c Release -warnaserror` | `plat` with every module inside it compiles to one native file with no trim or AOT warning. |

---

## 70 What this system is not

- **Not a domain controller.** No Kerberos, no NTLM, no SMB or NETLOGON, no DNS, no replication. A Windows PC
  cannot join it and Windows cannot log on against it. "Join" and "logon" are the platform's own calls, made by
  `plat` or an agent. For a real Active Directory domain controller on Linux, use Samba AD DC.
- **LDAP is read-only and clear text.** It is for this machine or an SSH tunnel.
- **Not HTTP/3 in Kestrel.** HTTP/3 is served by Caddy at the edge. Kestrel stays on HTTP/1.1 and HTTP/2 behind
  it. Kestrel's own HTTP/3 needs libmsquic and IPv6, and gains nothing behind a proxy on the same machine.
- **No Redis yet.** One host keeps role lookups in an in-process cache. Redis or Valkey becomes the second level
  when there is a second host.
- **No dialer.** Telesales tells an agent whom to call. The agent places the call.
- **No payroll, no accounting.** Office is people, leave and assets, as simple as possible.
