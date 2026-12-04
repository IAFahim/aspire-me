# aspire-me: foundation plan

Status: plan only. No code yet. Decided 2026-12-04 after a two-round debate between three reviewers (a pragmatist, an architect and a skeptic), each attacking the others' proposals.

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
    <Product>.Domain/      grain interfaces, grain state, grains. Orleans SDK only.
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

**PROJECT, each with its trigger**

| Add | When |
|---|---|
| `<Product>.AppHost` + `<Product>.ServiceDefaults` (Aspire, new 17 style) | A second process or container appears (usually phase 1, with Postgres). |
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
- A part's commands move into their own class library when they need dependencies the rest don't. (Mounting ConsoleAppFramework commands from another assembly is unverified; spike it first.)

---

## 5. Database

**UNIVERSAL**
- **Nothing writes Orleans storage tables except Orleans.** Grains cache state in memory; editing rows underneath them causes ETag conflicts or stale data.
- Schema lives in versioned SQL files in the repo (including the Orleans ADO.NET scripts), applied by a **one-shot migrate step** that the host waits on (e.g. a Compose service with `depends_on: service_completed_successfully`). Never by two hosts at once.
- Backups: scheduled `pg_dump` kept off the machine, plus a **restore drill that has actually been run**. Restores happen only with silos stopped.
- Never expose the database port publicly. Reach it on the server or through an SSH tunnel.

**PROJECT**: a `<Product>.Db.Cli` only once the app has its own tables with migration and restore logic beyond a short script, and then with the guards above (refuses to restore while silos are active, never touches grain-state tables).

---

## 6. Hosting and failover

**UNIVERSAL**
- **Exactly one live writer per data set, one source of truth.**
- **One Orleans cluster, in one place**, by default.
- The Aspire AppHost is a **dev and publish tool**. `aspire publish` produces Docker Compose files; read them, strip secrets, commit them, and deploy from them. The AppHost never runs in production, and the Aspire dashboard is never exposed publicly (it shows environment variables and secrets).
- **Startup guard**: in production the host refuses to start if it is configured with development clustering or in-memory storage. (Otherwise every silo forms its own one-node cluster: split brain.)
- Deploys are reproducible: committed Compose file or a self-contained `dotnet publish` run as a service. No Kubernetes for one or two machines.

**PROJECT**
- *Where* it runs. Default recommendation: the always-on VPS (public IP), with the home PC as the dev machine.
- A **VPS reverse proxy in front of home** (TLS, stable address, home IP hidden) only if the app must run at home. It is a new single point of failure: if the VPS is down, the app is unreachable even with home healthy.
- Failover only as a **manual, rehearsed cold standby**: the same Compose file on the second machine, started by hand, never both running. If failover is ever automated, it needs fencing first (e.g. a lease row in the database that the live node must keep renewing).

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
| `aspire new` as the root | Makes one swappable, fast-moving tool the root. Template output may lag the Aspire 17 SDK change (unverified). |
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
- **Unverified, needs a spike before relying on it**: how long a cold-standby silo's join stalls on a stale membership row; whether Orleans 10.x auto-creates ADO.NET tables (assume not); mounting CLI commands from another assembly; the `aspire new` template's AppHost style; minimum VPS size (estimate: 1-2 vCPU and about 2 GB RAM for one silo + API, not official).

---

## 12. Open decisions for the owner

- **Product name** for the `<Product>.*` prefix (not "Aspire" or "Orleans").
- **Where it runs first**: VPS (recommended) or home behind a VPS proxy.
- **Database**: Postgres on the same machine via Compose, or hosted (e.g. Neon). Either way, one source of truth.
