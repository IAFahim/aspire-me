# Critic B: POLYREPO MICROSERVICES

**Thesis.** The owner said "all separate", "none clashes". The only separation that cannot be eroded by one tired evening is a repo boundary, a process boundary and a database boundary. Everything else (architecture tests, folder conventions, "we promise not to reference Shop.Domain") is coupling-by-convenience waiting to happen. PLAN.md already says "one repo per product"; shop and office *are* products. I extend that rule, I don't fight it.

## Q1 Repos: one repo per independently deployable service. Exact rule:
- A repo contains **exactly one service** (its Contracts, Domain, Host, Cli, Migrate, AppHost, Tests: the PingPong skeleton unchanged).
- A repo **never** contains two services. A second deployable with its own data = a new repo.
- Two non-service repos exist: `aspire-me` (the GitHub template, already built) and `platform` (reusable CI workflows, Caddy + Postgres-server Compose, backup scripts, the service catalog, cross-service ADRs).

```
github.com/<owner>/
  aspire-me/        template (dotnet new + GitHub template)
  platform/         .github/workflows/dotnet-service.yml, deploy/, catalog.yaml, docs/adr/
  pingpong/         PingPong.{Contracts,Domain,Host,Cli,Migrate,AppHost,Tests}
  shop/             Shop.{Contracts,Domain,Host,Cli,Migrate,AppHost,Tests}
  office/           ...
```

Making it cheap for one person: each service's `ci.yml` is ~6 lines calling `uses: <owner>/platform/.github/workflows/dotnet-service.yml@v1` (reusable workflows, unverified for exact syntax); Renovate/Dependabot opens the Orleans/Aspire bump PRs in every repo (unverified cost); `dotnet new aspire-me-service -n Shop` (PLAN section 7) stamps the repo.

## Q2 CLIs: one executable per service, plus a dispatcher with zero compile-time knowledge.
CAF014 (verified) settles it: command classes must live in the executable that runs them. One "god CLI" would therefore have to reference every service's API client: the monolith reintroduced at the edge. Instead: `pingpong`, `shop`, `office`, each Native AOT, HTTP only (unchanged from PLAN section 4). The umbrella `dev` is git/kubectl-plugin style: `dev shop orders list` looks up `shop` on PATH and `exec`s it with the remaining args; `dev ls` reads `catalog.yaml`. It never references a service assembly, so it never needs a rebuild when service N+1 appears.

## Q3 Databases: one Postgres *server* per machine, one *database* per service.
- 52 MB per Postgres instance (measured) makes N servers silly on 1 GB. So `platform` runs one server; `platform/scripts/provision-db.sh shop` creates database `shop` and role `shop_owner` (no rights on any other database).
- Each service's `<Svc>.Migrate` owns everything inside its database, **including its own copy of the Orleans ADO.NET tables**. Each Orleans service is its own cluster with its own `ClusterId`/`ServiceId` in its own database. FACTS confirms sharing Orleans tables is possible, and it also names the price: one Orleans schema version and one blast radius for everyone. Upgrading pingpong's Orleans must never force shop's.
- No cross-database queries, ever. Reporting gets fed by events into its own database.

## Q4 Cooperation: events first, sync HTTP second, grain calls never.
- **Grain calls across services are impossible by construction** (different clusters). That is the feature.
- **Default: async events via an HTTP feed, no broker.** Each publisher has an `outbox` table and serves `GET /v1/events?after={cursor}&limit=500`. Consumers poll, store the cursor in their own DB, dedupe by `EventId` (at-least-once). No MassTransit (v9 is commercial), no Wolverine (AOT not finished): plain Npgsql + minimal API, AOT-safe.
- Orleans wrinkle (conceded): grain state and outbox don't share a transaction. Rule: the grain appends the event to a `Pending` list inside its own stored state (stable `[Id]`), a reminder flushes it to `outbox` with `ON CONFLICT (event_id) DO NOTHING`, then trims. Idempotent both ends.
- **Sync HTTP** only for queries a user is waiting on, through the publisher's published typed client, with a timeout and a fallback. Never chain three sync calls.
- **Broker trigger**: more than ~5 consumers of one feed or sub-second latency needs, then NATS JetStream in `platform` (footprint unverified).
- **Contracts packaging**: `Shop.Contracts` NuGet (GitHub Packages), base library only, holding DTOs, event records and a source-generated `JsonSerializerContext`. Plus committed `openapi.json` for non-.NET consumers.

## Q5 Versioning
- Contracts package: SemVer. Additive change = minor. Removal/rename = major.
- Routes: `/v1/...`; a breaking change adds `/v2` and keeps `/v1` for one deprecation window listed in `catalog.yaml`.
- Events: type name carries the major (`shop.order-placed.v1`). Within v1, only add optional fields; consumers ignore unknown fields. A v2 is published *alongside* v1 until every consumer in the catalog has moved.
- CI guard: the publisher's build diffs `openapi.json` and the event JSON schemas against the last release tag and fails on breaking change without a major bump (tool such as oasdiff, unverified). Consumers keep contract tests against the published package version they pin.

## Q6 Aspire: one AppHost per service repo, no all-services AppHost.
Each repo keeps PingPong's AppHost. When shop needs pingpong in dev, shop's AppHost runs it as a **released image**: `builder.AddContainer("pingpong", "ghcr.io/<owner>/pingpong-host", "1.4.0")` plus its migrate image. You develop against what is deployed, not someone's dirty working tree. Production composition lives in `platform/deploy/compose.yaml`, which `include:`s each service's committed, `aspire publish`-generated Compose file (Compose `include` unverified for version).

## Q7 Native AOT per process type
| Process | Stance |
|---|---|
| CLI | AOT, always (CAF source-gen, STJ source-gen, HttpClient). |
| Migrate | AOT (`NpgsqlSlimDataSourceBuilder`, raw SQL files). |
| API-only service (no Orleans) | AOT: minimal API + RequestDelegateGenerator + Npgsql slim. No EF Core in production AOT (docs say don't). |
| Orleans silo | **No AOT** (not supported; issue #11526 needed ~1,500 rd.xml entries). ReadyToRun + tuned GC (unverified gains). |
| Gateway | Caddy, not .NET. Nothing to AOT. |

Polyrepo's hidden win: **each service picks its runtime shape**. A CRUD office-booking service doesn't need actors, so it ships as a ~30 MB AOT binary (unverified size) instead of a 160 MB silo. In a shared monorepo with one `Directory.Packages.props` and one host pattern, everyone inherits Orleans.

## Q8 Adding service N+1 (e.g. `office`)
1. `gh repo create <owner>/office --template <owner>/aspire-me`; `dotnet new aspire-me-service -n Office --force`.
2. Delete `Office.Domain`/Orleans if no actors are needed; set `PublishAot=true` on Host.
3. `platform/scripts/provision-db.sh office`; add `office` to `catalog.yaml` (repo, port, DB, events published/consumed, owner docs link).
4. `ci.yml` = reusable workflow `@v1`. First tag publishes `Office.Contracts`, images, and the `office` AOT CLI.
5. Consumers add `PackageReference Include="Shop.Contracts" Version="2.*"` and a feed poller. Nothing else changes anywhere.
6. `platform/deploy/compose.yaml` gains one `include:` line; deploy.

## Q9 Plan docs
- `aspire-me/docs/PLAN.md` becomes **FOUNDATION.md**: only the UNIVERSAL rules, versioned (`Foundation v3`).
- Each service: `docs/PLAN.md` (its domain, phases) starting with "Follows Foundation v3", plus `docs/adr/NNNN-*.md` for its local decisions.
- `platform/docs/adr/` for cross-service decisions (event feed protocol, broker trigger). `catalog.yaml` is the single map of who publishes and consumes what.
- A foundation change = an ADR in `platform` + a template release; services adopt it on their own schedule.

## Attack on the monorepo / modular monolith
- **One `Directory.Packages.props` = lockstep.** Orleans 11 breaks something in shop; pingpong can't upgrade either. That is clashing.
- **Architecture tests are self-policing.** The PR that adds `Office -> Shop.Domain` can also edit the test. A missing NuGet feed entry can't be edited away.
- **One database invites the join.** "Just one quick join to orders" is how modules become a monolith with extra steps.
- **"Compile-time safety" across services is an illusion** unless you deploy everything in lockstep, and lockstep deploy is the tightest coupling of all. Services deployed at different times meet at runtime anyway; versioned contracts are the honest tool.
- **Blast radius**: one red CI, one bad migration, one silo crash takes out every product.

## The 3 strongest attacks on my own position
1. **RAM and ops on 1 GB.** N Orleans silos at ~160 MB each means roughly four or five Orleans services per 1 GB VPS (estimate, unverified). And N repos means N CI pipelines, N bump PRs, N release notes for one person. Mitigation (AOT non-Orleans services, reusable workflows, Renovate) reduces this, but does not remove it.
2. **Cross-cutting change is slow and fails late.** A contract change becomes publish, bump, release, in order, across repos; drift shows at runtime or in contract tests, not at compile time. PLAN section 10 already rejected repo-per-project for exactly this. And template drift (PLAN section 11) multiplies by N.
3. **Premature distribution.** Today there is one service. Outbox, feeds, cursors, idempotency and eventual consistency are a real tax paid before any second service exists, and the event flush-from-grain-state rule is new code nobody has spiked yet.

**Recommendation in one line:** repo per service, CLI per service behind an exec-dispatcher, DB per service on one shared server, Orleans cluster per Orleans service, events over HTTP feeds, a `platform` repo for the shared plumbing, and Orleans only where actors earn their 160 MB.
