# Critic C: one shared Orleans cluster, services as grain libraries

**Thesis.** PingPong already runs Orleans. Every new product (shop, office, the next one) should be a grain library loaded into the same cluster. Services talk through small grain-interface projects, not HTTP. One HTTP API host faces the outside. On a 1 vCPU / 1 GB box this is the only design where an idle service costs close to nothing. Grains activate on demand and deactivate when idle, so memory follows active grains rather than the number of services. Five per-service clusters at about 160 MB each (measured for PingPong; the floor per silo is unverified) would use about 800 MB before Postgres. Five HTTP services between them would add JSON, Kestrel, HttpClient, retries and auth to every hop. That buys nothing a grain call doesn't already give: one binary-serialized message, with no socket when the grains share a silo. Grains run single-threaded and keep their state private, which isolates them at runtime. Service boundaries are enforced at compile time.

**Correction to my own brief.** `ServiceId` belongs to `ClusterOptions`, so there is one per cluster, not one per service. Storage isolation instead comes from one **named grain storage provider per service**, each pointing at its own database.

## Q1 Repos: one platform monorepo
The rule: **everything that runs inside the cluster lives in one repo.** Each silo must reference every grain interface in the cluster, and a grain type's implementation must be identical on every silo that hosts it ([heterogeneous silos docs](https://learn.microsoft.com/en-AU/dotnet/orleans/host/heterogeneous-silos)). Splitting repos would only turn compile errors into runtime `OrleansException`s. Code outside the cluster (another language, outside consumers) may live in other repos and talks HTTP/OpenAPI.

```
estate/                       (name TBD)
  Estate.slnx  shop.slnf  office.slnf ...
  src/Cluster/Estate.Host/          silo + HTTP API, the one composition root
             Estate.AppHost/ Estate.ServiceDefaults/ Estate.Migrate/
  src/Services/Shop/Shop.Contracts/          HTTP DTOs, no packages
                    Shop.Grains.Abstractions/ public grain interfaces + [GenerateSerializer] events (Orleans.Sdk only)
                    Shop.Grains/             implementations + private interfaces + state
                    Shop.Api/                MapShop(IEndpointRouteBuilder), AddShop(ISiloBuilder)
                    db/migrations/
  src/Cli/Estate.Cli/Commands/{PingPong,Shop,Office,Ops}/
  tests/Architecture.Tests/  tests/Shop.Tests/ ...
  docs/PLATFORM.md  docs/adr/  docs/services/<name>/
```

The architecture test, run over compiled assemblies and keyed on naming convention, has three rules:
- `X.Grains` may reference only `X.Grains.Abstractions` and other services' `*.Grains.Abstractions`. It never references another service's `Grains`, `Api` or `Contracts`.
- `*.Abstractions` references only Orleans.Sdk.
- Grain state never uses Contracts types (the existing rule).

A service's private grain interfaces sit in its `Grains` project, so other services can't compile a call to them.

## Q2 CLIs: one executable, a command group per service
Because of CAF014, command classes must live in the executable that runs them, so they go in `Estate.Cli/Commands/<Service>/`. Usage looks like `estate shop orders list` and `estate ops info`. The CLI is HTTP-only against the one API host and uses each service's `Contracts` with source-generated JSON. A second executable appears only when a different credential set needs one, for example a separate ops binary.

## Q3 Databases: one Postgres server, a database per service, the cluster owns its own
- `clusterdb` holds the membership and reminder tables. The platform (`Estate.Host`) owns it.
- `pingpongdb`, `shopdb`, `officedb`: each gets the Orleans `Main` + `Persistence` scripts plus that service's own tables. `AddShop()` registers `AddAdoNetGrainStorage("shop", o => o.ConnectionString = cs("shopdb"))`, and grains use `[PersistentState("cart", "shop")]`.
- `Estate.Migrate` applies `src/Services/*/db/migrations` per database (same advisory-lock design as today).
- What this buys: each service can be backed up on its own and dropped on its own, and no service can join across another service's tables.

## Q4 Cooperation: grain calls for queries and commands, an outbox for events, no broker
- **Synchronous:** `IGrainFactory.GetGrain<IInventoryGrain>(sku).Reserve(qty)` through `Inventory.Grains.Abstractions`. Use ProjectReference, not NuGet, while everything is in one repo.
- **Business events that must not be lost:** use an **outbox kept in grain state**. The publishing grain appends `OrderPlaced` to its state's outbox list in the *same* `WriteStateAsync` as the change, so the two are atomic. A timer, with a reminder as a backstop, then delivers to subscribers through an `IEventSink<OrderPlaced>` grain call. Subscribers deduplicate by `EventId`. The subscriber map is plain code in `Estate.Host`. Implicit stream subscriptions don't work with heterogeneous silos (docs), so they aren't used.
- **Lossy notifications** (cache invalidation, live views): Orleans broadcast channels or memory streams.
- Why not persistent ADO.NET streams yet: `Microsoft.Orleans.Streaming.AdoNet` is still prerelease (10.4.2-alpha.1, [NuGet](https://www.nuget.org/packages/Microsoft.Orleans.Streaming.AdoNet)). Swap it in behind `IEventSink` once it ships stable.

## Q5 Versioning
- **Grain interfaces** use `[Version(n)]` with backward-compatible selection ([grain versioning](https://learn.microsoft.com/en-US/dotnet/orleans/grains/grain-versioning/grain-versioning)). Changes are additive: never change a method signature; add `PlaceV2` instead.
- **Events** use `[GenerateSerializer]`, stable `[Id]`s and `[Alias("shop.order-placed.v1")]`. New fields get new Ids, which the Orleans serializer tolerates. A breaking change means a new alias (`.v2`), and the dispatcher publishes both during the transition.
- **HTTP** gets `/v2` routes only once an outside consumer exists.

## Q6 Aspire: one AppHost, because there is one cluster
```csharp
var pg = builder.AddPostgres("pg");
var cluster = pg.AddDatabase("clusterdb"); var shop = pg.AddDatabase("shopdb"); // ...
var migrate = builder.AddDotnetProject("migrate", ...).WithReference(cluster).WithReference(shop);
builder.AddDotnetProject("host", ...).WithReference(cluster).WithReference(shop).WaitForCompletion(migrate);
```
When working on one service, run grain tests in the in-process test cluster rather than a separate AppHost. Publishing still produces Compose files, as it does today.

## Q7 Native AOT
- **Silo + API (one process): JIT**, with ReadyToRun and dynamic PGO. Orleans makes no AOT support claim, and the case study in issue #11526 needed about 1,500 rd.xml entries. Measured 160 MB is acceptable.
- **CLI: AOT** (ConsoleAppFramework + source-generated JSON).
- **Migrate: AOT** (`NpgsqlSlimDataSourceBuilder`).
- **Separate gateway: none.** Splitting one out would make it an Orleans client, which isn't AOT either. Revisit when Orleans claims AOT support.

## Q8 Adding service N+1
1. `dotnet new estate-service -n Office`. This creates the four projects, `db/migrations` with the Orleans scripts copied, `Office.Tests`, and `docs/services/office/README.md`.
2. Add the projects to `Estate.slnx` and create `office.slnf`.
3. In `Estate.Host`, add `silo.AddOffice(cfg)` and `app.MapGroup("/office").MapOffice()`.
4. In the AppHost, add `pg.AddDatabase("officedb")` and wire it to `host` and `migrate`.
5. Add `Estate.Cli/Commands/Office/`.
6. If Office consumes other services' events, register them in the subscriber map and write an ADR.
7. The architecture test picks up the new service by naming convention, with no edits.

## Q9 Docs
- `docs/PLATFORM.md` is today's PLAN.md generalised: the cluster-wide rules.
- `docs/adr/NNNN-title.md` are immutable records, marked "superseded by" when replaced.
- `docs/services/<name>/README.md` covers the service's grains, the events it publishes and consumes, and its database.
- A test generates `docs/services/CATALOG.md` from every `*.Grains.Abstractions` (interfaces, versions, event aliases) and fails CI if the file is stale. The contract map can't drift from the code.

## Attacks HTTP-between-services and per-service clusters can't answer
- Each HTTP hop pays serialization, a socket, retries, timeouts and partial-failure handling twice: once in code, once in operations.
- Per-service clusters multiply the fixed costs: N membership tables with N failure detectors probing, N gateway ports, N thread pools and GC heaps all competing for one vCPU. Cross-service calls then need an Orleans client per cluster or HTTP anyway.
- One cluster pays the runtime overhead once.

## The 3 strongest attacks on my own position
1. **Shared blast radius and coupled deploys.** One process hosts every service. Thread-pool starvation or a memory leak in Shop takes Office down too. With a single silo, every Shop deploy restarts everything (about 107 s worst case on failover), and a restore drill stops the whole cluster. Heterogeneous silos would help but cost RAM, and stateless workers must then exist on every silo.
2. **Orleans everywhere, AOT nowhere on the server.** Simple CRUD office software is forced into grains when minimal API + Npgsql + AOT would be smaller and simpler. Every service also upgrades Orleans in lockstep.
3. **A home-made event pipeline.** The outbox dispatcher (retries, poison messages, ordering, a subscriber map) is custom code that a broker would provide, and persistent ADO.NET streams are still alpha.

My answer: (1) is a deploy-frequency problem for one owner, not a correctness one, and heterogeneous silos are the escape hatch with no code rewrite. (2) is the price of getting location transparency for free. (3) is about 150 lines behind one interface (unverified estimate), replaceable later.
