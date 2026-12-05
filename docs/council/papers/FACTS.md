# Fact sheet for the architecture council (checked 2026-12-05)

Context: repo IAFahim/aspire-me, branch claude/ping-pong-server, checked out at /home/claude/aspire-me.
Read /home/claude/aspire-me/docs/PLAN.md (the current plan, 273 lines) before arguing. It already decided:
one repo per product, 4-project skeleton (Contracts / Domain / Host / Cli), HTTP-only CLIs, one Orleans
cluster in one place, Postgres with a one-shot migrate step, Aspire as dev+publish tool only, Compose deploys,
no shared "Common" NuGet framework, architecture test over compiled assemblies.

The NEW question from the owner (Dev): there will be many services, not one: ping pong today, then a shop,
office management software, and "many many other things". How to keep them modular, fully decoupled,
non-clashing, very fast, Native AOT where possible, best modern C#/.NET practice. Open questions:
1. Separate repos or one?  2. Separate CLIs or one?  3. Separate databases or one?
4. How do services work together while staying decoupled (contracts, messaging, versioning)?
5. How do plan docs change as this evolves?  Also: how to add service N+1; Aspire composition; AOT stance.
Constraint from the plan: target hardware is small (1-2 machines, a VPS with 1 vCPU / 1-2 GB, home PC). One person.

## Verified versions / facts
- .NET 10 is LTS (target). .NET 11 released 2026-11-10 (STS). Orleans 10.4.2 ships net10.0/net8.0, no net11.0 build.
- Aspire 17.0.1. Aspire.AppHost.Sdk obsolete (ASPIRE012); new style Microsoft.NET.Sdk + Aspire.Hosting.AppHost + AddDotnetProject.
  Aspire 13.6 (2026-10-06) made the Aspire *dashboard* Native AOT. Nothing about AOT for user services.
  No first-class "multi-repo AppHost" feature found in Aspire docs; Microsoft's own multi-repo story (Windows 365 blog,
  2025-11-17) composes resources/emulators per repo. Multiple AppHosts in one solution is a community pattern.
- ConsoleAppFramework 5.8.1: source-generated, AOT friendly. VERIFIED in this repo: cannot mount a command class from
  another assembly (CAF014). So command classes must live in the executable that runs them.
- Orleans + Native AOT: NOT officially supported. Orleans 10.4.0 release notes list NativeAOT "building blocks"
  (UnsafeAccessor codecs, preserved activation ctors, smoke tests) but no support claim. PR #11513 (merged 2026-10-17)
  says explicitly "without claiming end-to-end AOT support"; Orleans.Core/Runtime still have trimming/AOT warnings.
  A user case study (issue #11526, 2026-10-17) ran a production silo AOT on 10.4 with ~1,500 rd.xml entries, a custom
  codec/service provider, trimmer roots; startup 1.6-3.4 s -> ~0.5 s, ~15-20% less peak memory. No maintainer reply.
- EF Core Native AOT: Microsoft docs say "highly experimental ... recommend against deploying EF NativeAOT applications
  in production". Reports on EF Core 10: parameterized queries throw UnreachableException under AOT precompile.
  Query precompilation WITHOUT AOT (dotnet ef dbcontext optimize --precompile-queries) is usable for startup.
- Npgsql: AOT supported via NpgsqlSlimDataSourceBuilder (since 8.0). Raw Npgsql/ADO.NET is the AOT-safe data path.
- ASP.NET Core Native AOT: supported for minimal APIs (partial: needs RequestDelegateGenerator, source-gen JSON),
  gRPC, health checks, JWT auth, rate limiting, output caching. NOT supported: MVC, Blazor Server, SignalR (partial), Session.
- Messaging libraries: MassTransit v9 is commercial (Massient, license key required); v8 is the last OSS line.
  Wolverine 6.0: AOT foundation only, "full per-file annotation pass still landing"; needs codegen pre-generation +
  TypeLoadMode.Static.
- Orleans ADO.NET schema facts (from this repo's migrations): OrleansMembershipTable keyed by DeploymentId (=ClusterId);
  OrleansStorage has a serviceid column. So several Orleans clusters CAN share one Postgres database/tables, separated
  by ClusterId/ServiceId, but every service then shares one schema version of the Orleans scripts and one blast radius.
- Orleans silos need two-way TCP between all silos; failure detection ~10 s probes, death after ~15 s (from PLAN.md).
- Measured: PingPong host (silo + API) ~160 MB RSS after 1,000 writes; Postgres ~52 MB.

## Unverified (do not state as fact)
- Exact per-silo memory floor for N separate silos on one 1 GB VPS (estimate only from the 160 MB measurement).
- Whether Orleans 10.4 heterogeneous silos (different grain sets per silo in one cluster) work cleanly with ADO.NET clustering
  in this repo (documented feature in Orleans generally, not tested here).
