# aspire-me: foundation plan

Status: phases 0 to 3 are built and verified as the **PingPong** reference app (section 13), 2026-12-05. Every "unverified" item from the first draft has been spiked; the results are written into the sections below and marked **Verified 2026-12-05**. Decided 2026-12-04 after a two-round debate between three reviewers (a pragmatist, an architect and a skeptic), each attacking the others' proposals.

This repo is meant to be the **foundation every future project starts from**. So each decision below is tagged:

- **UNIVERSAL**: do this in every project.
- **PROJECT**: depends on the project. Each one has a *trigger*, the moment it becomes worth adding.

The single idea behind all of it: **decoupling lives in contracts and dependency rules, not in repos, executables or processes.** Seams in code are nearly free; extra repos, binaries and processes cost something on every change.

---

## 1. Verified versions (checked 2026-12-04 on NuGet and official docs)

| Thing | Version | Note |
|---|---|---|
| .NET | 10 (LTS) target; 11.0.0 SDK fine | .NET 11 released 2026-11-10 (STS) |
| Microsoft.Orleans.* | 10.4.2 | ships net10.0 and net8.0 builds, **no net11.0 build** |
| Aspire | 17.0.1 | 17.0.0 released 2026-11-17. Aspire.Hosting.Orleans is net10-only |
| ConsoleAppFramework | 5.8.1 | Cysharp, source-generated; needs .NET 8+ and C# 13 |

Aspire 17 marks the `Aspire.AppHost.Sdk` project SDK obsolete (warning ASPIRE012). New style: `Microsoft.NET.Sdk` + `Aspire.Hosting.AppHost` + `Aspire.Hosting.Dotnet`, and `AddDotnetProject(...)` instead of `AddProject<Projects.X>`.

**Verified 2026-12-05** (built with the .NET 10.0.115 SDK):
- The first build of an Aspire 17 AppHost downloads the Aspire CLI bundle (DCP + dashboard) with `dnx aspire.cli@17.0.1` into `~/.aspire`. It needs nuget.org access; no workload, no global tool. `dotnet run` on the AppHost hands over to `aspire run`.
- xunit.v3 4.x runs on Microsoft.Testing.Platform only. On the .NET 10 SDK, `dotnet test` needs `"test": { "runner": "Microsoft.Testing.Platform" }` in `global.json` (VSTest mode errors out). Run tests with `dotnet test --solution <Product>.slnx`.
- Companion versions used: Npgsql 10.0.4, OpenTelemetry 1.21.0, Microsoft.Extensions.ServiceDiscovery / Http.Resilience 10.11.1, xunit.v3 4.0.4.

---

## 2. Starting point and layout

**UNIVERSAL**
- Start with `dotnet new sln --format slnx`, **not** `aspire new`. Aspire is one swappable part, so it must not be the root. Aspire also churns fast (its AppHost SDK was just made obsolete).
- Target the **current LTS** (`net10.0`), pinned with `global.json`. Move to the next LTS on purpose, once key dependencies ship builds for it. Building with the .NET 11 SDK is fine.
- Root files: `global.json`, `Directory.Build.props` (nullable, warnings as errors), `Directory.Packages.props` (central versions: every Orleans package on one version, every Aspire package on one version), `.editorconfig`, and a CI workflow that builds and tests.
- Name projects `<Product>.<Role>`. Use the product's name, never a tool's name (not `Aspire.*`, not `Orleans.*`).

**UNIVERSAL day-one skeleton: 4 projects + 1 test project**

```
<repo>/
  global.json  Directory.Build.props  Directory.Packages.props  .editorconfig
  <Product>.slnx
  src/
    <Product>.Contracts/   HTTP request/response DTOs. Base library only, no packages.
    <Product>.Domain/      grain interfaces, grain state, grains. Orleans SDK + Orleans.Runtime.
    <Product>.Host/        the one process: silo + HTTP API endpoints. Composition root.
    <Product>.Cli/         ConsoleAppFramework CLI. Talks HTTP only.
  tests/
    <Product>.Tests/       grain tests (Orleans test cluster) + the architecture test
  docs/
```

Why exactly these four (this was the hardest-fought point):
- **Contracts separate** so the CLI and any other front end can share request/response types and a renamed field breaks the build, instead of silently turning into null at runtime.
- **Domain separate from Host** so the compiler enforces the rule *"stored grain state never uses Contracts types"*. Domain does not reference Contracts at all. If HTTP DTOs leak into stored state, renaming an API field breaks stored data, and that costs a data migration to undo.
- **Host** wires everything together and picks the adapters (clustering, storage). It hosts the HTTP API in the same process as the silo: one process suits a 1-2 core machine.
- **Cli** has no Orleans reference.
- **Verified 2026-12-05:** Domain needs `Microsoft.Orleans.Runtime` as well as `Microsoft.Orleans.Sdk`, because `IPersistentState<T>` and `[PersistentState]` live there. Still no hosting or storage provider packages in Domain; those stay in Host.

**PROJECT, each with its trigger**

| Add | When |
|---|---|
| `<Product>.AppHost` + `<Product>.ServiceDefaults` (Aspire, new 17 style) | A second process or container appears (usually phase 1, with Postgres). |
| `<Product>.Migrate` (one-shot console app, see section 5) | The first database appears. Decided 2026-12-05: a tiny Npgsql app, not a wrapped tool, so Aspire (`WaitForCompletion`) and Compose (`service_completed_successfully`) can both wait on it. |
| `<Product>.Domain.Abstractions` (grain interfaces only) | A second Orleans client appears, e.g. a separate API host. |
| `<Product>.Api.Client` (typed HttpClient) | A second in-repo HTTP consumer appears (e.g. the MCP server). Until then the client lives inside Cli. |
| Separate `<Product>.Api.Host` (Orleans client process) | The API must scale, deploy or crash separately from the silo. CLI changes: zero. |
| `<Product>.Mcp` | An AI agent needs to use the app. |
| Committed `openapi.json` + generated clients | A consumer outside this repo or in another language. |

---

## 3. Repos: one repo per product

**UNIVERSAL**: one repo per product. "Swap in and out" comes from the contract boundaries above (HTTP API + OpenAPI, Contracts, dependency rules). A new front end talks to the API; a new back end implements the same API. Neither needs a separate repo.

**PROJECT**: move a part into its own repo only when it gets its own release cadence, its own language, or an outside consumer. Do it with `git subtree split` (keeps history), and publish Contracts as a versioned NuGet package.

The "bloat" worry: the Orleans dashboard, Aspire and so on are NuGet package references, not code in the repo. A handful of small projects is not bloat. Use solution filters if you only want to open one part.

---

## 4. CLIs and MCP

The owner's two wishes conflict: "the Orleans part has its own CLI folder" vs "CLI and Orleans are never connected directly, there is a middle layer". The second wins, and the first is kept in a cheap form.

**UNIVERSAL**
- Every CLI and every MCP server is an **HTTP client of the API**. None is an Orleans client. An Orleans-client CLI would need the membership database credentials and network reach to silo gateway ports on every machine it runs from, would have to match grain builds exactly, and would skip the API's auth.
- **Each part owns its own commands** in its own folder (`Commands/Users`, `Commands/Shop`, `Commands/Ops`), mounted as a command group (`users ...`, `ops ...`) in one executable. Ops commands go through admin endpoints behind an admin key.
- **One executable per audience / credential set**, not one per component. Decoupling comes from what a CLI depends on, not from how many binaries exist.
- **Never wrap tools that exist**: `psql`, `pg_dump`, `dotnet ef`, `aspire`.
- `aspire resource <resource> <command> --arg value` (custom `WithCommand` commands) is for **dev chores only** (seed, reset). It only works against a running AppHost.

**PROJECT**
- A second executable when a part needs different credentials or dependencies.
- A part's *logic* moves into its own class library when it needs dependencies the rest don't; its thin command class stays in Cli and calls into it.
  - **Verified 2026-12-05:** ConsoleAppFramework 5.8.1 **cannot** mount a command class from another assembly: `app.Add<OtherAssembly.Commands>()` fails with `CAF014: cannot register type/method in another project outside the SourceGenerator referenced project`. So command classes always live in the executable that runs them. If a part truly needs its commands elsewhere, that is a second executable.
- Verified 2026-12-05: command constructors can take dependencies without a DI container package by setting `ConsoleApp.ServiceProvider` to a small `IServiceProvider`. Use that until the CLI has enough services to justify Microsoft.Extensions.DependencyInjection.

---

## 5. Database

**UNIVERSAL**
- **Nothing writes Orleans storage tables except Orleans.** Grains cache state in memory; editing rows underneath them causes ETag conflicts or stale data.
- Schema lives in versioned SQL files in the repo (including the Orleans ADO.NET scripts), applied by a **one-shot migrate step** that the host waits on (e.g. a Compose service with `depends_on: service_completed_successfully`). Never by two hosts at once.
- Backups: scheduled `pg_dump` kept off the machine, plus a **restore drill that has actually been run**. Restores happen only with silos stopped.
- Never expose the database port publicly. Reach it on the server or through an SSH tunnel.
- **Verified 2026-12-05: Orleans 10.4.2 does not create its ADO.NET tables.** A host pointed at an empty database aborts at startup with `42P01: relation "orleansquery" does not exist`. So the migrate step is mandatory, and copies the official scripts (`PostgreSQL-Main.sql`, `-Clustering.sql`, `-Persistence.sql` from the dotnet/orleans tag that matches the package version) unchanged as numbered migrations. They are not shipped inside the NuGet packages.
- **Fixed 2026-12-05: two Postgres logins, and one row per grain.** The host used to connect as the `postgres` superuser in Compose, CI and the Aspire dev run. Now only the migrate step gets the admin login: it creates `pingpong_owner` (owns every object, cannot log in) and `pingpong_app` (password from `PINGPONG_APP_PASSWORD`), hands objects an older version created to the owner, applies migrations after `SET ROLE pingpong_owner`, and grants the app read/write on data only (no DDL, no role changes, no writes to `OrleansQuery`, the SQL Orleans runs, or `schema_migrations`). The host connects as `pingpong_app` and refuses to start outside Development as a superuser, role creator or database owner. Separately, the stock `OrleansStorage` table had no unique key, so two overlapping first writes of a grain both reported version 1 and left two rows, one silently lost; migration `0004` adds a unique index (Postgres 15+), so the second write now fails instead.
- Migrate step design (decided 2026-12-05): apply `db/migrations/*.sql` in file-name order, each in its own transaction, recorded in a `schema_migrations` table, under a Postgres advisory lock so two concurrent runs never apply the same file twice (verified by running two at once). Retries the connection for 30 s because a database container reports "started" before it accepts connections.
- **Grain storage serializer is set explicitly** (decided 2026-12-05) to the Orleans binary serializer (`OrleansGrainStorageSerializer`), because it honours the stable `[Id]`s on stored fields: renaming a property never breaks stored state. JSON (`UseSystemTextJsonGrainStorageSerializer`) would make rows readable in psql but ties stored data to property names.

**PROJECT**: a `<Product>.Db.Cli` only once the app has its own tables with migration and restore logic beyond a short script, and then with the guards above (refuses to restore while silos are active, never touches grain-state tables).

---

## 6. Hosting and failover

**UNIVERSAL**
- **Exactly one live writer per data set, one source of truth.**
- **One Orleans cluster, in one place**, by default.
- The Aspire AppHost is a **dev and publish tool**. `aspire publish` produces Docker Compose files; read them, strip secrets, commit them, and deploy from them. The AppHost never runs in production, and the Aspire dashboard is never exposed publicly (it shows environment variables and secrets).
- **Startup guard**: in production the host refuses to start if it is configured with development clustering or in-memory storage. (Otherwise every silo forms its own one-node cluster: split brain.) Implemented as: no database connection string means localhost clustering + memory storage, which is allowed only in `Development` or with an explicit `PingPong__AllowDevelopmentClustering=true` override for a throwaway node.
- **Verified 2026-12-05, what `aspire publish` gets wrong for Compose and how the AppHost fixes it** (with `PublishAsDockerComposeService`, so a re-publish keeps the fixes):
  - In run mode Aspire creates the database itself; in the published Compose file nothing does. The AppHost sets `POSTGRES_DB` on the Postgres service.
  - Postgres gets a `pg_isready` healthcheck and the migrate step waits for `service_healthy` instead of `service_started`.
  - The host's port is published on `127.0.0.1` only, for a reverse proxy on the same machine; services get `restart: unless-stopped`.
  - The Compose environment is added with `WithDashboard(false)`, so the published stack has no dashboard to expose.
  - `aspire publish` writes a `.env` with generated secrets. It is never committed; `deploy/compose/.env.example` is.
- Npgsql tries GSS (Kerberos) encryption by default and logs `Cannot load library libgssapi_krb5.so.2` on every connection in the slim .NET images. The host and migrate step turn GSS off unless the connection string asks for it.
- Deploys are reproducible: committed Compose file or a self-contained `dotnet publish` run as a service. No Kubernetes for one or two machines.

**PROJECT**
- *Where* it runs. Default recommendation: the always-on VPS (public IP), with the home PC as the dev machine.
- A **VPS reverse proxy in front of home** (TLS, stable address, home IP hidden) only if the app must run at home. It is a new single point of failure: if the VPS is down, the app is unreachable even with home healthy.
- Failover only as a **manual, rehearsed cold standby**: the same Compose file on the second machine, started by hand, never both running. If failover is ever automated, it needs fencing first (e.g. a lease row in the database that the live node must keep renewing).
  - **Verified 2026-12-05, the stale membership row:** a silo that restarts on the *same* address and port rejoins at once (Orleans marks its older self dead: "Detected older version of myself"). A silo on a *different* address, which is what a standby on another machine is, waits for the hard-killed silo's row to be declared dead: measured **about 107 s** before the host was healthy and served its first ping. The failover drill must plan for that wait (or have the operator confirm the old node is really off before starting the standby). Do not edit membership rows by hand to skip it.

### Why "home primary, VPS fallback, keep both synced" was rejected (for now)
- **One Orleans cluster across home and VPS**: every silo needs two-way TCP to every other silo (verified in Orleans docs), so home's NAT needs a VPN. Silos probe each other every 10 s and a silo is declared dead after roughly 15 s, so a flaky home link gets silos killed and restarted. Grain placement also puts many grains on the VPS, so "home does the processing" stops being true.
- **Two clusters sharing one database (e.g. Neon)**: both can activate the same grain at once. That is split brain by design.
- **Automatic fallback silo on the VPS**: if the tunnel dies while home is still alive, both serve requests. Rejected by all three reviewers, including the architect who proposed it.
- **Home processing with a cloud database**: every grain write crosses the internet, and when home's internet is down, home can't reach the database anyway.
- **"Keep both fully synced"** across two databases is active-active replication, the hardest problem on the list. With one shared database, "synced" only means the same build and config on both nodes, plus stable `[Id]`s on every stored field.

---

## 7. Making it a reusable foundation

**UNIVERSAL**: the foundation is a **real, building, CI-tested repo** (this one), marked as a GitHub template, with this plan as its rulebook. Never a shared "Common" NuGet framework that every project depends on: one change there would ripple into every project.

**PROJECT**: add `.template.config/template.json` (so `dotnet new` renames namespaces for you) when the second real project starts. Use a unique `sourceName` token so it doesn't rewrite unrelated words, and add a CI job that instantiates the template and builds the result.

---

## 8. Architecture test

**UNIVERSAL**: one small test on day one, over the *compiled* assemblies (not by parsing `.csproj` files, which misses transitive references):
- `Contracts` references no packages.
- `Cli` (and later `Mcp`) references no `Orleans.*` assembly.
- `Domain` does not reference `Contracts`.

**PROJECT**: add rules as new parts appear.

---

## 9. Phases

| Phase | What | Done when |
|---|---|---|
| 0 | Skeleton above. Host with localhost clustering + in-memory storage. One `UserGrain`. `POST/GET/DELETE /users`. Grain test + architecture test. CI. | `dotnet test` green in CI; curl works. |
| 1 | CLI: `users create/get/list/remove` over HTTP, base URL from an environment variable. | CLI works against a local host. |
| 2 | AppHost (Aspire 17 style) + Postgres container. ADO.NET clustering and storage, explicit storage serializer, migrate step. Startup guard. Dev `WithCommand` buttons (seed, reset). | Data survives restarts; dashboard shows traces. |
| 3 | Deploy to one machine from committed Compose files. TLS reverse proxy. Scheduled `pg_dump` + one real restore. | Deploy = pull + `compose up -d`; restore drill done. |
| 4 | Real domain (shop grains). OpenAPI published. MCP server if wanted. | |
| 5 (optional) | Manual cold standby on the second machine + written failover drill (including the stale membership row). | Drill run once end to end. |

---

## 10. Rejected alternatives

| Alternative | Why rejected |
|---|---|
| `aspire new` as the root | Makes one swappable, fast-moving tool the root. (Verified 2026-12-05: the 17.0.1 templates do use the new `Microsoft.NET.Sdk` + `AddDotnetProject` style, so lag is no longer a reason; the root argument stands.) |
| Target .NET 11 | STS; Orleans 10.4.2 has no net11 build; Aspire.Hosting.Orleans is net10-only. |
| Repo per project | Version skew; one interface change needs ordered commits in several repos; drift fails at runtime, not at compile time. Adds no swappability. |
| Git submodules | Detached HEADs, forgotten `--recursive`, two commits per feature, PRs that can't span repos. |
| Shared "Common" NuGet framework across all projects | Couples unrelated projects; freezes early abstractions. |
| Each consumer keeps its own DTO copies (in-repo) | Renamed fields fail silently at runtime. |
| CLI as an Orleans client | Needs membership DB credentials and gateway ports; ties front ends to Orleans; skips API auth. |
| One executable per component by default | N installs, N configs, version skew, no added decoupling. |
| Hand-written DB CLI on day one | Reinvents psql; risk of writing grain state underneath live grains. |
| Clean Architecture (Domain/Application/Infrastructure/Api) per service | Ceremony; grains already hold the domain logic. |
| gRPC as the middle layer | Fine all-.NET, but HTTP/JSON + OpenAPI is the universal, curl-able contract. |
| Kubernetes for 1-2 machines | Control plane overhead outweighs the app. |
| Running the AppHost in production | Not its job; publish Compose output instead. |
| Event sourcing by default | Only when history is a real requirement. |
| Automatic home/VPS failover | Split brain or forced silo eviction during a partition (see section 6). |

---

## 11. Known weak spots (honest)

- **The owner's home-first goal is not met yet.** The plan deliberately runs in one place and defers failover to a manual, rehearsed standby. Automatic home-to-VPS failover needs fencing and is not designed here.
- **Co-hosting**: the API and the silo scale and crash together until the API is split out.
- **Boilerplate**: the HTTP layer duplicates grain operations as DTOs and endpoints. Accepted as the price of decoupling.
- **Templates drift**: projects copied from the foundation don't receive later fixes automatically. Keep the shared surface small and the rules in this document.
- **Aspire 17's new AppHost style** (`AddDotnetProject`) is new; expect upgrade work on each Aspire major version.
- **ConsoleAppFramework** is a single-vendor library. Keep command classes thin so it can be swapped.
- **Contracts versioning** (breaking DTO changes) is unsolved until there is an outside consumer; add versioned routes then.
- **Spiked 2026-12-05** (details in the sections above): a cold-standby silo stalls about 107 s on a stale membership row (section 6); Orleans 10.4.2 does not create its ADO.NET tables (section 5); ConsoleAppFramework cannot mount commands from another assembly (section 4); the `aspire new` 17.0.1 templates use the new AppHost style (section 10).
- **Minimum VPS size, measured not official:** the PingPong host (silo + API, Release build) used about 160 MB RSS after 1,000 grain writes; Postgres about 52 MB. 1 vCPU and 1 GB RAM is enough for this shape; keep the 2 GB estimate for a real domain with more grains. Measure again in phase 4.

---

## 12. Open decisions for the owner

- **Product name** for the `<Product>.*` prefix (not "Aspire" or "Orleans"). The reference app uses **PingPong**; a real product renames it (phase 7's `dotnet new` template will do this).
- **Where it runs first**: VPS (recommended) or home behind a VPS proxy.
- **Database**: Postgres on the same machine via Compose, or hosted (e.g. Neon). Either way, one source of truth. The committed Compose file implements the first; for a hosted database, drop the Postgres service and set the connection string.

---

## 13. Reference implementation: PingPong (phases 0 to 3)

A deliberately tiny domain so the foundation itself is what you look at. A player pings, the server answers "pong" and counts hits; a leaderboard grain ranks players.

| Project | Role | Rule it demonstrates |
|---|---|---|
| `PingPong.Contracts` | `PingRequest`, `PongResponse`, `RallyRequest`, `PlayerResponse`, `LeaderboardResponse`, `Routes` | No package references |
| `PingPong.Domain` | `PlayerGrain`, `LeaderboardGrain`, their state with stable `[Id]`s and `[Alias]`es | Never references Contracts |
| `PingPong.Host` | Silo + HTTP API + `/ops/*` admin endpoints (`X-Admin-Key`) + startup guard | Composition root; picks localhost/in-memory or ADO.NET Postgres from config |
| `PingPong.Cli` (`pingpong`) | `players ping/rally/get/list/remove`, `ops info/reset-all`; `PINGPONG_API_URL`, `PINGPONG_ADMIN_KEY` | HTTP only, command groups in `Commands/<Part>/` |
| `PingPong.Migrate` | One-shot migrate step over `db/migrations/*.sql` | The only thing that writes schema |
| `PingPong.ServiceDefaults` | OpenTelemetry (incl. Orleans meters and traces), health checks, resilience | Exports only when `OTEL_EXPORTER_OTLP_ENDPOINT` is set |
| `PingPong.AppHost` | Postgres container, migrate, host, `seed`/`reset` dashboard commands, Compose publishing | Dev and publish tool only |
| `PingPong.Tests` | Grain tests (in-process test cluster), API tests that drive the real host with the CLI's own client, startup guard, architecture tests | Architecture test reads compiled assemblies transitively |

HTTP API: `POST /players/{player}/ping`, `POST /players/{player}/rally`, `GET /players/{player}`, `DELETE /players/{player}`, `GET /players?top=N`, `GET /ops/info`, `POST /ops/reset-all`, `GET /health`, `GET /alive`.

### What was run to verify it (2026-12-05)

- `dotnet build PingPong.slnx` with warnings as errors, and `dotnet test --solution PingPong.slnx`: 22 tests green. The architecture test was checked to fail when Domain is made to use a Contracts type.
- Host alone (localhost clustering, in-memory), driven with curl and the CLI.
- `scripts/smoke-postgres.sh`: migrate twice (second run is a no-op) and concurrently, host in `Production` against Postgres, CLI game, host restart, data still there. Also run in CI.
- Added 2026-12-05 to `scripts/smoke-postgres.sh`: the Postgres tests as `pingpong_app` (cannot create or drop tables, create roles, or change `OrleansQuery`/`schema_migrations`; one row and a unique violation under two overlapping first writes), and the host must refuse the admin login in `Production`. All of these failed against the old setup and pass now. The upgrade path was run too: a database made by the old migrate step (everything owned by `postgres`, one stored grain) is handed to `pingpong_owner` by the new one with the grain intact.
- AppHost via `dotnet run --project src/PingPong.AppHost`: Postgres container, migrate finished with exit 0, host healthy; `aspire resource host seed` and `reset` worked; `aspire otel traces host` showed one trace from `POST /players/{player}/ping` through `IPlayerGrain/Ping` to `ILeaderboardGrain/Record`.
- `aspire publish -o deploy/compose`, then `scripts/smoke-compose.sh`: builds both images with `dotnet publish -t:PublishContainer`, starts the committed Compose stack, CLI game, host restart, data still there, then a **real restore drill**: `deploy/backup/backup.sh`, five more hits, `deploy/backup/restore.sh` (stops the host first, refuses if it is still running), and the extra hits are gone. Also run in CI.
- Found while verifying: the published Postgres service uses scram-sha-256 even on its local socket, so `pg_dump`/`pg_restore` inside the container hang waiting for a password unless it is passed in. The backup scripts pass `$POSTGRES_PASSWORD` from the container's own environment.

### Run it

```bash
# Everything, with the Aspire dashboard (needs Docker):
dotnet run --project src/PingPong.AppHost

# Or just the host, no database:
dotnet run --project src/PingPong.Host        # http://localhost:5103, admin key dev-admin-key

# Play:
dotnet run --project src/PingPong.Cli -- players ping alice -m hello
dotnet run --project src/PingPong.Cli -- players rally alice -n 50
dotnet run --project src/PingPong.Cli -- players list
PINGPONG_ADMIN_KEY=dev-admin-key dotnet run --project src/PingPong.Cli -- ops info
```

Deploy on a server: build and push the two images, copy `deploy/compose/` there, fill `.env` from `.env.example`, `docker compose up -d`. A server deployed before 2026-12-05 needs `PINGPONG_APP_PASSWORD` added to its `.env` first: without it the migrate step stops with "role pingpong_app does not exist yet" and the host does not start. Schedule `deploy/backup/backup.sh` and copy `deploy/backup/dumps/` off the machine.

Not done yet: the TLS reverse proxy (needs the real domain and server, so it can't be verified here), the cron/timer that runs the backup and the off-machine copy (depends on where it runs, section 12), phase 4 (OpenAPI, MCP, real domain), phase 5 (standby drill) and the `dotnet new` template (section 7).

