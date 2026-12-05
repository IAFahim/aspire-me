# Spike: modular host

Proves the module shape in [docs/ARCHITECTURE.md](../../docs/ARCHITECTURE.md) section 3 by running it. Not part of `PingPong.slnx`; CI's `native-aot` job runs it.

```
src/Platform.Modules/     IModule (static abstract members) + AddModule/MapModule + the Platform:Modules switch
src/Platform.Host/        composes Shop and Office explicitly; Native AOT (no Orleans module here)
src/Platform.Cli/         one `plat` CLI; compiles modules/*/cli/**/*.cs; references only *.Contracts
modules/Shop/             Contracts (DTOs, IShopCatalog facade, JSON context), Module (internal Catalog), cli/
modules/Office/           Contracts, Module (uses IShopCatalog only; no reference to Shop.Module), cli/
scripts/smoke.sh          publishes both as Native AOT with warnings as errors, then checks the claims below
```

What `scripts/smoke.sh` checks (all passed 2026-12-05, .NET SDK 10.0.115):

| Claim | Result |
|---|---|
| Static-abstract module composition, keyed/facade DI, Request Delegate Generator, source-generated JSON publish as Native AOT with zero warnings | Host 10 MB, CLI 6.5 MB |
| A module owns its CLI commands although ConsoleAppFramework can't register commands from another assembly (CAF014) | `plat shop list`, `plat office expense paddle -q 2` work |
| Office reaches Shop only through the facade in Shop.Contracts | `2 x paddle = 49.80`; unknown SKU returns a validation problem |
| `Platform:Modules=shop` runs Shop alone | `/office/*` returns 404, Shop still serves |
| A module whose dependency is switched off fails at startup, not at the first request | `Platform:Modules=office` aborts naming `IShopCatalog` |
| Memory | host RSS 19 MB with both modules |

Two things it caught that a zero-warning publish did not:
- Module libraries that map endpoints need `<EnableRequestDelegateGenerator>true</EnableRequestDelegateGenerator>` themselves.
- A slim-builder Native AOT host needs `AddProblemDetails()`; without it `TypedResults.ValidationProblem` throws `NotSupportedException` at run time.

Run: `spikes/modular-host/scripts/smoke.sh` (needs the .NET 10 SDK and clang for Native AOT).
