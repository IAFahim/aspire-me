# Module recipe

How to add module `<X>` (lower-case name `<x>`). PingPong is the worked example; copy its shape, not its storage.
[ADDITIONS.md](ADDITIONS.md) says why. This file says where.

## 1. Projects

| Folder | References | Holds |
|---|---|---|
| `modules/<X>/<X>.Core` | `Platform.Core` only. `<PlatformCore>true</PlatformCore>`, `ImplicitUsings` off, `IsAotCompatible` | records, `Rules`, pure decisions, `I<X>`, `I<X>Store`, `<X>Ops`, `<X>Json` |
| `modules/<X>/<X>.Postgres` | Core, `Platform.Sql`, Npgsql | `<X>Store : I<X>Store` over an `NpgsqlDataSource`, plain SQL, no ORM, AOT-safe |
| `modules/<X>/<X>.Mcp` | Core, `Platform.Mcp` | `[McpServerToolType] <X>Tools`, `<X>Surfaces`, `*.a2ui.json` embedded |
| `modules/<X>/<X>.Module` | Core, Postgres, Mcp, `Platform.Modules`, `Platform.Data` | `<X>Module : IModule`: DI, endpoints, `Roles` |
| `modules/<X>/cli` | compiled into `src/Platform.Cli` | `<X>Commands` (`[RegisterCommands("<x> …")]`), `<X>Cli : ICliModule`, `<X>Http : I<X>` |
| `modules/<X>/db/migrations` | embedded by `src/Platform.Migrate` | `0001_<what>.sql`, … run as `<x>_owner` |
| `modules/<X>/tests/<X>.Tests` | all of the above, `Platform.Host`, `Platform.Cli`, CsCheck | properties, doors agree, Postgres, architecture |

## 2. Wiring (one line each)

- `src/Platform.Host/Program.cs`: `builder.AddModule<<X>Module, WebApplicationBuilder>();` and `api.MapModule<<X>Module>();`
- `src/Platform.Cli/Program.cs`: `.Module<<X>Cli>()`; `Platform.Cli.csproj`: the `cli/**/*.cs` compile glob and references to
  `<X>.Core`, `<X>.Postgres`, `<X>.Mcp`.
- `src/Platform.Migrate`: picks up `modules/<X>/db/migrations/*.sql` by folder; check `MigrationSet.Load` lists `<x>`.
- `src/Platform.AppHost/AppHost.cs`: nothing new unless the module needs a resource of its own.
- `Platform.slnx`: the new projects.

## 3. Storage

- Host: `builder.UseModuleDatabase("<x>", source => new <X>Store(source));` then
  `builder.Services.AddSingleton<I<X>Store>(s => s.GetRequiredService<<X>Store>());`.
- CLI local binding (`PLAT_URL=postgres://host:port`, `PLATFORM_DB_SECRET`): `new <X>Store(s.Source("<x>"))`.
- Keys `uuid` from `IIds` (UUIDv7), times `timestamptz` from `IClock`. Both are parameters of Core; Core never reads them.
- Lists order by `(created_at, id)`. Account names are the cross-module key.
- The app login can only `SELECT/INSERT/UPDATE/DELETE`; grants are in the migration.

## 4. Doors

- HTTP: `endpoint → ops.Verb(http.Caller(), …).ToHttp()`. Bodies are records in `<X>Json`. No body on a POST that
  needs none (the message goes in the query): a POST without a content type would not match a body endpoint.
- MCP: tool name `<x>_<verb>`, all four annotations, `[McpMeta("role", …)]` on tools that need a role (they are
  hidden from callers without it; the operation still checks).
- A2UI: one surface `a2ui://<x>/<surface>`; tool uses `.ToSurface(json, surface)`; `GET /api/<x>/agent/<surface>`.
- Changes: `IChanges.Changed("<x>", topic, subject)` after the store returns.

## 5. Gates

`tests/Platform.Quality` runs on every source file: no comments (except `///` help on CLI commands), complexity
≤ 4 in Core and ≤ 6 elsewhere, Core files compile alone with the BCL and what they name, no mutable static state.
Core builds with RS0030 bans on clocks, randomness and I/O.
