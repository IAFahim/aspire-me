# aspire-me: plat

Four small business services on one platform, each usable from a web app, a CLI, an AI agent (MCP) or plain HTTP:

| Module | What it does |
|---|---|
| **Directory** | A directory shaped like Active Directory: OUs, users, nested groups, computers, a small Group Policy, read-only LDAP. It is the identity provider: roles and visible apps come from here. Not a domain controller ([what it is not](docs/MANUAL.md#70-what-this-system-is-not)). |
| **Office** | People, leave (request, approve once, who is out this week) and the laptops and phones they hold. As simple as possible. |
| **Telesales** | Campaigns, leads, a 10-minute lead lease per agent, call outcomes, a live panel. |
| **Ping pong** | The reference module: players ping, the server pongs and counts hits. |

Each module keeps its rules in a framework-free `Core` project, its own Postgres database and its own pair of
least-privilege database roles. No module references another; the host is the only place they meet.

## Branches

| Branch | Holds |
|---|---|
| `claude/platform-all` | All four modules in one host. Start here. |
| `claude/platform-base` | The platform and Ping pong. |
| `claude/platform-web` | The base plus the web app shell. |
| `claude/svc-directory`, `claude/svc-office`, `claude/svc-telesales` | One module each on top of the base and the web shell. |

## Run it

```bash
npm ci
dotnet run --project src/Platform.AppHost        # Aspire: Postgres, migrate, host, web
```

Running by hand, and every other procedure, is in **[docs/MANUAL.md](docs/MANUAL.md)**.

```bash
export PLAT_URL=http://localhost:5100 PLAT_KEY=<operator key>
plat status
plat directory users add carol --name "Carol Shaw" --mail carol@example.com --ou corp/sales
plat office leave request carol --from 2027-01-11 --to 2027-01-13 --kind holiday
plat telesales leads next --agent carol
plat pingpong players rally carol --hits 21
plat mcp                                          # the same business as MCP tools over stdio (as a user, not the operator)

PLAT_URL=postgres://localhost:5432 plat status    # no host at all: every module runs inside plat
```

## See it

| | |
|---|---|
| [docs/TOUR-ALL.md](docs/TOUR-ALL.md) | A recorded run of every door against Postgres in Production, including kill -9 and a database restart. |
| [docs/screenshots](docs/screenshots) | The real pages, light and dark. `all-*` shows the four modules together. |
| [docs/BENCH.md](docs/BENCH.md) | Benchmarks, scalar against SIMD. |
| [docs/COMPLEXITY.md](docs/COMPLEXITY.md) | Cyclomatic complexity of every project, written by a test. |
| [docs/MANUAL.md](docs/MANUAL.md) | The operation and maintenance manual: limits, tasks, fault isolation, servicing. |
| [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md), [docs/services](docs/services), [docs/council](docs/council) | Why it is built this way, and the reviews that shaped it. |

## Check it

```bash
dotnet build Platform.slnx -c Release
scripts/tour-all.sh          # Postgres in Docker, the host in Production, plat, MCP, LDAP, psql
scripts/smoke-compose.sh     # the Compose stack behind Caddy: HTTP/3, restart, backup and restore
npm test && npx tsc --noEmit
```

The test suites are xunit v3 executables; chapter 60 of the manual lists them and what each proves.

## Layout

| Path | What |
|---|---|
| `modules/<X>/<X>.Core` | Records, rules, decisions, operations. Pure: no clock, no randomness, no I/O. |
| `modules/<X>/<X>.Postgres` | The module's store. |
| `modules/<X>/<X>.Module` | HTTP endpoints and wiring. |
| `modules/<X>/<X>.Mcp` | MCP tools and the A2UI surface. |
| `modules/<X>/cli`, `modules/<X>/web` | The module's `plat` commands and web pages. |
| `modules/<X>/db/migrations` | SQL, applied in order by `Platform.Migrate`. |
| `src/Platform.Host` | The one process: Orleans silo, HTTP API, `/mcp`, the web app. `Wiring/` is where modules meet. |
| `src/Platform.Cli` | `plat`, Native AOT. |
| `src/Platform.Migrate` | Creates every database and role, applies migrations, sets grants. |
| `src/Platform.Web` | The switchboard and the shared UI kit. |
| `src/Platform.AppHost` | Aspire 17 (development and `aspire publish` only). |
| `deploy/compose`, `deploy/caddy`, `deploy/backup` | Production: Compose, the HTTP/3 edge, backup and restore. |

The font is Schibsted Grotesk under the SIL Open Font License (`src/Platform.Web/src/fonts/OFL.txt`).
