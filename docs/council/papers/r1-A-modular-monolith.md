# Critic A: MONOREPO MODULAR MONOLITH

**Thesis.** PLAN.md already said it: *decoupling lives in contracts and dependency rules, not in repos, executables or processes.* That rule does not stop being true at service number two. Shop, Office and PingPong become **modules** in one platform repo, compiled into **one host process per machine**, with boundaries the compiler and the database enforce. Polyrepo + microservices for one person on a 1 vCPU / 1 GB VPS is suicide by arithmetic: one silo+API measured ~160 MB RSS and Postgres ~52 MB (FACTS). Five separate silos is ~800 MB before any real data (extrapolated, unverified), five membership tables or one shared cluster anyway, five deploy pipelines, five Aspire/Orleans upgrade PRs. You pay a distributed-systems tax for isolation that nobody but you will ever use.

## Layout

```
platform/                         (rename of aspire-me)
  global.json  Directory.Build.props  Directory.Packages.props   one version of Orleans/.NET for all
  Platform.slnx   Shop.slnf  PingPong.slnf                         filters to open one module
  src/
    Kernel/Platform.Kernel/       IModule, IEventBus, EventEnvelope. Hard cap ~300 lines.
    Modules/
      PingPong/  PingPong.Contracts  PingPong.Domain  PingPong.Module  cli/  db/
      Shop/      Shop.Contracts      Shop.Domain      Shop.Module      cli/  db/
      Office/    ...
    Hosts/
      Platform.Host/              silo + API, references every *.Module
      Platform.Cli/               one `plat` executable
      Platform.Migrate/           applies platform + every module's db/
      Platform.AppHost/  Platform.ServiceDefaults/
  tests/  Platform.ArchitectureTests/  Modules/Shop.Tests/ ...
  docs/   PLATFORM.md  adr/  modules/<name>/README.md
```

Per module: `X.Contracts` (HTTP DTOs, integration events, and an in-process query facade interface such as `IShopCatalog`; no packages); `X.Domain` (grains, state, all `internal` except grain interfaces it needs); `X.Module` (minimal-API endpoints, facade implementation, registration). Registration is explicit, no assembly scanning, using C# 11+ static abstract members:

```csharp
public interface IModule {
    static abstract string Name { get; }               // "shop" = schema = route prefix = CLI group
    static abstract void AddModule(IHostApplicationBuilder b);
    static abstract void MapModule(IEndpointRouteBuilder e);  // under /shop
}
// Platform.Host/Program.cs
builder.AddModule<PingPongModule>().AddModule<ShopModule>().AddModule<OfficeModule>();
```

`Platform__Modules=shop,pingpong` selects which modules a host process enables. That one switch is the extraction path later.

## Q1 Repos
**One repo for everything the owner builds.** Rule: a module leaves the repo only when it gets an **outside consumer, another language, a separate licence/owner, or a different release cadence that has actually hurt twice**; then `git subtree split` and publish its Contracts as a NuGet package. A cross-module contract change today is one atomic commit and one red build, not three ordered PRs with runtime drift (the reason PLAN.md §10 rejected repo-per-project, which applies with more force across products).

## Q2 CLIs
**One executable (`plat shop orders list`, `plat pingpong players ping`), module-owned command source.** CAF014 forbids mounting command classes from another assembly, so each module keeps its commands as source in `Modules/Shop/cli/*.cs` and Platform.Cli compiles them in: `<Compile Include="../../Modules/*/cli/**/*.cs" />`. The generator sees them as its own source (should satisfy CAF014; **unverified**, spike it). An architecture test asserts code under `cli/Shop` only touches `Shop.Contracts`. HTTP only, as now. A second executable only for a different audience/credential set (e.g. a customer-facing `shop` CLI), built from the same globbed sources.

## Q3 Databases
**One Postgres server, one database `platform`, one schema per module** (`pingpong`, `shop`, `office`), plus schema `orleans` for the Orleans ADO.NET tables, **owned by the platform host, not by any module**. Each module gets its own login role with `USAGE` on its own schema only; cross-schema joins are then a permission error, not a code-review hope. Module relational data (read models, reports, inbox tables) lives in its schema; grain state lives in `orleans.orleansstorage`, isolated by grain type, written only by Orleans. Migrations: `Modules/<X>/db/NNNN_*.sql`, `schema_migrations(module, file)`, applied by the one Platform.Migrate under the existing advisory lock. One backup, one restore drill, ~52 MB instead of N×52 MB. A DB per module is a trigger-only move (module extracted to another machine).

## Q4 Cooperation while decoupled
- **Queries:** module A calls B's **facade interface from `B.Contracts`**, resolved from DI: a plain in-process call, no serialization. On extraction the same interface gets an HTTP implementation; callers don't change.
- **Facts:** **integration events** (`record OrderPlacedV1(...)` in `Shop.Contracts`) through `IEventBus` in the Kernel. Durability without a broker: the grain-state outbox. The grain appends the event to `PendingEvents` in its state, `WriteStateAsync`, publishes, clears on ack; on activation it republishes leftovers. Consumers are idempotent by `EventId`. Same-transaction guarantee comes from grain state itself, since ADO.NET grain storage cannot share a transaction with an outbox table.
- **Never:** referencing another module's `Domain`, calling its grains directly, reading its schema.
- **No MassTransit** (v9 commercial), **no Wolverine** (AOT incomplete, FACTS). In-process needs no broker at all.

## Q5 Versioning
In-process consumers live in the same commit, so breaking a facade is a compile error you fix today. Events are persisted (pending lists, inbox tables), so they get Orleans-style stability: `[GenerateSerializer, Alias("shop.order-placed.v1")]`, `[Id(n)]` on every field, **additive only**; a breaking change is a new `V2` type, published alongside V1 for one release until no stored V1 remains. HTTP: unversioned routes until an outside consumer exists; then `/shop/v1`, plus a committed `openapi/shop.json` diffed in CI.

## Q6 Aspire
**One AppHost** (`Platform.AppHost`): one Postgres, Migrate, Host, `WithCommand` seed/reset per module. Per-module AppHosts make no sense when there is one process. Module isolation in dev comes from **module tests with a TestCluster that registers only that module**, plus `Platform__Modules=shop` for a slim run.

## Q7 Native AOT
- **Host (silo+API): JIT**, ReadyToRun + workstation, non-concurrent GC and a `GCHeapHardLimit` for the 1 GB box. Orleans has no AOT support claim and the one production case needed ~1,500 rd.xml entries; EF AOT is "highly experimental" (FACTS). Advantage of one host: you make this call **once**, not N times.
- **CLI: AOT** (CAF + source-generated JSON + HttpClient).
- **Migrate: AOT** (raw Npgsql `NpgsqlSlimDataSourceBuilder`).
- **Gateway: none in .NET.** Caddy as reverse proxy/TLS.
- **Extracted API host:** AOT only if it talks HTTP to the silo; an Orleans client has the same AOT problem as a silo.

## Q8 Adding service N+1
1. `dotnet new plat-module -n Office` (in-repo template) creates the three projects, `cli/`, `db/0001_schema.sql` (schema + role), tests, `docs/modules/office/README.md`.
2. Add `.AddModule<OfficeModule>()` to Host; add projects to the slnx.
3. Architecture tests apply automatically (rules are written over `*.Domain` / `*.Contracts` name patterns).
4. Write an ADR only if Office consumes another module's facade or events (that's a new edge in the dependency graph).
5. Same deploy: rebuild one image, `compose up -d`.

## Q9 Docs
Split PLAN.md: `docs/PLATFORM.md` = the living rulebook (UNIVERSAL rules only); `docs/adr/NNNN-*.md` = immutable decisions, superseded by new ADRs, never edited (today's PLAN sections become ADR-0001..0012); `docs/modules/<x>/README.md` = purpose, owned data, events published/consumed, facade. A test generates `docs/events.md` from the Contracts assemblies and fails CI on drift, so the module graph doc can't lie.

## Extraction triggers (measured, not felt)
A module moves to its own process when one of these is **observed**: it consumes >50% of host CPU for a week; it crashed or leaked and took other modules down twice; it needs a runtime the host can't have (full AOT edge service); or it needs a different machine. First step is the same binary with `Platform__Modules=office` as a heterogeneous silo in the same cluster (**unverified** with ADO.NET clustering here, so spike it first). The fallback is its own ServiceId and HTTP through the facade.

## The 3 strongest attacks on my position
1. **Shared blast radius and lockstep.** One process means a deadlock, an OOM or an unhandled hot loop in Office kills Shop; every deploy restarts every module; every module is pinned to one .NET/Orleans version forever. I concede this is real. Mitigations (per-module tests, grain isolation, extraction triggers) reduce it; they don't remove it.
2. **Boundaries erode under deadline.** One repo + one DB make the cheat (`ProjectReference` to `Shop.Domain`, a cross-schema join) one line away. Arch tests and DB roles catch most of it, but they are rules you can also delete at 2 a.m.
3. **Unrelated products don't belong together.** A shop and an office suite may need different customers, licences, on-prem installs or open-sourcing. One repo and one cluster then leak (one ServiceId, one CI, one changelog). The module-set switch and `subtree split` answer this only once it happens, and the homemade grain-state outbox is extra code I am asking a solo dev to own.
