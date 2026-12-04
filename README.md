# aspire-me

A reusable foundation for .NET projects built on Microsoft Orleans, with Aspire for local development and a ConsoleAppFramework CLI.

**Status:** plan only. No code yet. Read [docs/PLAN.md](docs/PLAN.md).

## The plan in one minute

- **One repo per product.** Parts are swappable because of contracts and dependency rules, not separate repos or submodules.
- **Day one is 4 projects:** `Contracts` (HTTP DTOs, no packages), `Domain` (grains), `Host` (silo + HTTP API, one process), `Cli` (HTTP only), plus one test project.
- **Every CLI or MCP server talks to the HTTP API**, never to Orleans directly. Each part owns its own command group.
- **Aspire is a dev and publish tool**, not a production supervisor. Deploy from committed Docker Compose files.
- **One live writer, one place.** Failover is a manual, rehearsed cold standby.
- **Target .NET 10 LTS.** Orleans 10.4.2, Aspire 17.0.1, ConsoleAppFramework 5.8.1.

Each decision in the plan is marked **UNIVERSAL** (every project) or **PROJECT** (with the trigger for adding it), with rejected alternatives and known weak spots.
