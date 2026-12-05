# Critic K: a framework-free core

## Decision (the shape)

**Each module is three projects plus two source folders.** Contracts merges into Core, and Domain becomes an adapter.

| Part | What it holds | References |
|---|---|---|
| `<X>.Core` | records (domain and wire), `Rules` (validation that returns errors), pure static decisions (time and ids passed in), `Caller` + `Can`, the operation set `I<X>`, the store port `I<X>Store`, `<X>Ops : I<X>` (validate, decide, store), the JSON source-gen context | BCL only, AOT |
| `<X>.Postgres` (PingPong: `PingPong.Grains`) | the store adapter | Npgsql or Orleans |
| `<X>.Module` | `IModule` and the HTTP endpoints | ASP.NET |
| `cli/` and `mcp/` folders | commands and tools written against `I<X>`, plus `<X>Http : I<X>` | compiled into `plat` and the host |

**One interface per module is the right seam**, with two bindings:

- `PLAT_URL=https://…` binds `I<X>` to `<X>Http`, which talks to the host.
- `PLAT_URL=postgres://…` (with the DB secret, as operator) binds it to `<X>Ops` over the store, with no host. `plat mcp` serves stdio MCP over the same binding.

That is "run the whole business in the CLI or MCP" (verified below). A differential test proves the two bindings agree: random inputs give equal `Result`s locally and over `WebApplicationFactory`.

```csharp
public enum Fault { Invalid, NotFound, Conflict, Forbidden }
public sealed record Error(Fault Fault, string Field, string Code, string Message);
public readonly record struct Result<T>(T? Value, ImmutableArray<Error> Errors) { public bool Ok => Errors.IsDefaultOrEmpty; }

public interface IPingPong { Task<Result<Pong>> Ping(Caller caller, string player, string? message, CancellationToken ct); }
public interface IPlayers { Task<Pong> Hit(string player, string? message, CancellationToken ct); }

public sealed class PingPongOps(IPlayers players) : IPingPong
{
    public async Task<Result<Pong>> Ping(Caller caller, string player, string? message, CancellationToken ct) =>
        Rules.Ping(caller, player, message) is { IsEmpty: false } errors
            ? new(default, errors)
            : new(await players.Hit(player, Game.Normalize(message), ct), []);
}

players.MapPost("/{player}/ping", (string player, PingRequest? body, IPingPong ops, HttpContext http, CancellationToken ct) =>
    ops.Ping(http.Caller(), player, body?.Message, ct).ToHttp());
```

**Errors map once per door, in the kernel:**

| Fault | HTTP (RFC 9457) | CLI exit code |
|---|---|---|
| Invalid | 400 with `errors` by field and a `codes` extension | 3 |
| Conflict | 409 | 3 |
| NotFound | 404 | 2 |
| Forbidden | 403 | 4 |

MCP returns `CallToolResult{IsError=true}` with one text block per error, and the errors as structured content.

**PingPong.** The state classes, their `[Id]`s, the grain types, the aliases and the ServiceId stay byte-identical. A grain method becomes: map `PlayerState` to `Player`, call the total function `Game.Hit(player, msg, now)`, map back, and `WriteStateAsync`. `LeaderboardGrain.Top` calls `Game.Top`.

Two pieces of logic move into `Ops`:

- Validation, which today is duplicated in `PlayerEndpoints.Validate` and in a `throw` in `PlayerGrain.Ping`.
- The rally loop, which today lives in the endpoint.

Core carries no Orleans attributes; the grain interface keeps its own serializable `Pong`. Standalone `plat` uses an in-memory `IPlayers`. It cannot read grain-stored players, because their format is Orleans binary and Orleans is not AOT. Document that.

## Rules

1. **Core is pure.**
   - BCL only. `ImplicitUsings` off, no `global using`.
   - Only records, static classes and interfaces. No mutable fields, nested types or generated code.
   - No DataAnnotations.
   - `BannedSymbols.txt` (RS0030) bans: `Now`/`UtcNow`, `Guid.NewGuid`/`CreateVersion7`, `Random`, `Console`, `Environment`, `N:System.IO`, `N:System.Net`.
2. **Transplant test.** For each method, Roslyn takes the method, plus the closure of the Core symbols it uses, plus their files' usings, and compiles that alone against the BCL. It must compile with zero errors. Reflection tests check that Core references only `System.*`, has no non-initonly fields, and contains only records, static classes and interfaces.
3. **Comments: none, except in `cli/`.**
   - A trivia-scanning test fails on any comment elsewhere. Intent moves into names and test names (`Grain_types_are_frozen_at_player_and_leaderboard`), and the "why" into `docs/modules/<x>.md`, written as a manual.
   - `///` stays in `cli/` because ConsoleAppFramework reads help text *and aliases* only from it (verified). It is generator input, and the `--help` test guards it.
   - MCP tools use `[Description]` attributes instead.
4. **Cyclomatic complexity** is checked by CA1502 as an error, set per project in `CodeMetricsConfig.txt`.
   - Core: `CA1502: 4`. Adapters and doors: `CA1502: 6`. Tests are exempt.
   - A metrics test logs complexity and maintainability index per method.
   - Below 4, the code splinters into tiny methods and the transplant closure grows.
5. **Property tests with CsCheck**, three per module:
   - **PingPong**
     - A valid ping adds exactly 1, and an invalid one changes nothing.
     - `Top` is sorted, ties break ordinally, it is bounded, and it is a subset.
     - A rally of n equals n folded pings.
   - **Directory**
     - Policy merge is a monoid. The effective value comes from the deepest OU that sets it, and its source is on the path.
     - Membership over random cyclic graphs equals BFS reachability, and adding an edge never removes a member.
     - Lockout matches a reference state machine.
   - **Office**
     - Leave reaches at most one terminal state and never leaves it.
     - "Out this week" equals a brute-force day scan in the configured time zone.
     - An asset has at most one holder, and replaying its history reproduces that holder.
   - **Telesales**
     - No two agents hold one lead at once (model test plus `SampleParallel` on the store).
     - Next lead equals the head of a reference sort.
     - Stats sum to the calls, and conversion is in [0,1].

## Conflicts and how to contain them

- **Orleans** needs mutable state classes, generated serializers and `Grain` subclasses, and has no AOT. It is just a store adapter, with mapping at the edge.
- **ASP.NET**: DI, ProblemDetails and auth stay in `Module`. Authentication builds a `Caller` from claims, and `Rules.Can` decides in Core, so every door enforces the same rule. That also closes critic F's `?agent` impersonation.
- **Logging, telemetry and Aspire** stay at the edges. Core returns data.
- **SSE** is a port. Writes made through local `plat` reach the web only on refetch, or later through LISTEN/NOTIFY. Say so.

## Facts verified (`/tmp/critic-K`, SDK 10.0.115)

- **CA1502 works without a package.** Setup: `<AdditionalFiles Include="CodeMetricsConfig.txt"/>` containing `CA1502: 4`, and `dotnet_diagnostic.CA1502.severity = error`. `dotnet build` then gives `error CA1502: 'Complex' has a cyclomatic complexity of '7'. Rewrite or refactor the code to decrease its complexity below '5'.` A value of N allows complexity up to N: with 2, methods at 2 pass and methods at 3 fail.
- **The `Microsoft.CodeAnalysis.Metrics` package fails on Linux.** `dotnet build -t:Metrics` fails with MSB3073 and exit code 126, because `Metrics.exe` is a PE32 .NET Framework binary. Use `CodeAnalysisMetricData.ComputeAsync(c.Assembly, new CodeMetricsAnalysisContext(c, ct))` from `Microsoft.CodeAnalysis.AnalyzerUtilities` 5.6.0 in a test instead. It prints lines like `3  MI  88  Pp.Core.Rules.Name(string)`.
- **RS0030 (BannedApiAnalyzers 5.6.0) fires** on `DateTimeOffset.UtcNow` and on `N:System.IO`.
- **The transplant test catches a hidden dependency.** It passes on the sample Core. With `using System.Linq` moved into a `global using` file, the project still builds, but the test fails with `Top: CS1061 … 'OrderByDescending'`.
- **CsCheck 5.0.2 works with xunit.v3 4.0.4 on net10:** 9 of 9 tests pass (properties, metrics, transplant, reflection).
- **ConsoleAppFramework 5.8.1 without `///`:** help shows no text, `-m` gives `Argument '-m' is not recognized.`, and `[Description]` is ignored.
- **ModelContextProtocol 2.4.1 runs as a stdio server over Core, JIT and Native AOT.** `dotnet publish -c Release -r linux-x64 -p:PublishAot=true` builds an 11 MB binary with 0 warnings. `[Description]` text shows up in `tools/list`, and a 201-character message returns `isError:true`.

## Keep from the current code

- `IModule` with static abstract members (no reflection).
- `Routes`.
- The source-generated JSON context, moved into Core.
- The exit codes in `ApiErrorFilter`, and the problem parsing in `PlatApi`, now producing `Error` values.
- The frozen grain types and the `[Id]` state classes.
- The architecture tests over compiled assemblies.
- `TimeProvider`, used only in the shells.
- The BCL-only rule for Contracts, extended to Core.
