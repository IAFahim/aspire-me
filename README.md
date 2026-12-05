# aspire-me

A reusable foundation for .NET projects built on Microsoft Orleans, with Aspire for local development and a ConsoleAppFramework CLI.

**Status:** phases 0 to 3 of [docs/PLAN.md](docs/PLAN.md) are built and verified as **PingPong**, a deliberately tiny reference app: players ping, the server pongs and counts hits, a leaderboard ranks them. See [section 13 of the plan](docs/PLAN.md#13-reference-implementation-pingpong-phases-0-to-3) for what was run to verify it.

**Many services:** how a shop, office software and more join PingPong (one platform monorepo of modules, a database per module, one Native AOT CLI) is decided in [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md), with the debate that produced it in [docs/council/DEBATE.md](docs/council/DEBATE.md) and a runnable proof in [spikes/modular-host](spikes/modular-host).

## Run it

```bash
# Everything, with the Aspire dashboard (needs Docker): Postgres, migrate step, host
dotnet run --project src/PingPong.AppHost

# Or just the host, no database (localhost clustering, in-memory storage)
dotnet run --project src/PingPong.Host            # http://localhost:5103

# Play
dotnet run --project src/PingPong.Cli -- players ping alice -m hello
dotnet run --project src/PingPong.Cli -- players rally alice -n 50
dotnet run --project src/PingPong.Cli -- players list
PINGPONG_ADMIN_KEY=dev-admin-key dotnet run --project src/PingPong.Cli -- ops info

# Test
dotnet test --solution PingPong.slnx
```

The CLI reads `PINGPONG_API_URL` (default `http://localhost:5103`) and `PINGPONG_ADMIN_KEY` for `ops` commands.

## Layout

| Path | What |
|---|---|
| `src/PingPong.Contracts` | HTTP DTOs and routes. No packages. |
| `src/PingPong.Domain` | Grains and their stored state. Never references Contracts. |
| `src/PingPong.Host` | The one process: Orleans silo + HTTP API + startup guard. |
| `src/PingPong.Cli` | `pingpong` CLI. HTTP only. |
| `src/PingPong.Migrate` | One-shot migrate step for `db/migrations/*.sql`. |
| `src/PingPong.ServiceDefaults` | OpenTelemetry, health checks, resilience. |
| `src/PingPong.AppHost` | Aspire 17 AppHost (dev and publish only). |
| `tests/PingPong.Tests` | Grain, API, startup guard and architecture tests. |
| `deploy/compose` | Compose files from `aspire publish`, committed without secrets. |
| `deploy/backup` | `backup.sh` and `restore.sh` for the Compose stack. |
| `scripts` | Smoke tests CI runs against real Postgres and the Compose stack. |

## The plan in one minute

- **One repo per product.** Parts are swappable because of contracts and dependency rules, not separate repos or submodules.
- **Day one is 4 projects:** `Contracts` (HTTP DTOs, no packages), `Domain` (grains), `Host` (silo + HTTP API, one process), `Cli` (HTTP only), plus one test project.
- **Every CLI or MCP server talks to the HTTP API**, never to Orleans directly. Each part owns its own command group.
- **Aspire is a dev and publish tool**, not a production supervisor. Deploy from committed Docker Compose files.
- **One live writer, one place.** Failover is a manual, rehearsed cold standby.
- **Target .NET 10 LTS.** Orleans 10.4.2, Aspire 17.0.1, ConsoleAppFramework 5.8.1.

Each decision in the plan is marked **UNIVERSAL** (every project) or **PROJECT** (with the trigger for adding it), with rejected alternatives and known weak spots.
