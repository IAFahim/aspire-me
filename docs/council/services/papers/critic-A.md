# Critic A: architecture conformance and elegance

Reviewed: `docs/services/PLAN.md` against `docs/ARCHITECTURE.md`, `docs/PLAN.md`, `docs/council/DEBATE.md`,
`spikes/modular-host/` and `src/PingPong.*` on `claude/platform-base` (HEAD `be2b19e`). Facts checked in the code,
in the ConsoleAppFramework 5.8.1 README in the local NuGet cache, in `Orleans.Runtime.dll` 10.4.2, and in the Vite and
Tailwind v4 docs.

12 findings: 2 blockers, 7 should-fix, 3 nice-to-have.

---

## Blockers

### B1. `svc-pingpong` is not "one folder". The platform's riskiest work is hidden inside a service branch (sections 1, 5, 9.2)

What the plan says: every `svc-*` branch is `platform-base` plus one folder and one line in three files. The base
host has no Orleans. PingPong's branch "adds the silo".

What actually lands in `svc-pingpong`:
- the Orleans packages and `AddPlatformSilo` in the host;
- the `platform` clustering database;
- `db/orleans/` and Orleans scripts in Migrate;
- the `ServiceId` decision;
- the host switching from AOT to JIT;
- the move of `src/PingPong.*`;
- frozen grain ids.

That is ARCHITECTURE section 13 step 3, the step the rulebook calls risky and says to prove with "old players still
read back". The plan never mentions that proof. Two specific traps:

- **Grain ids.** No grain has a `[GrainType]` today (`grep` in `src/PingPong.Domain`), so stored rows are keyed by the
  default type name. Adding `[GrainType("pingpong.player")]` changes the key, and every existing player is orphaned
  unless a migration rewrites the rows or the old name is kept.
- **ServiceId.** Today `SiloSetup.cs` defaults `ServiceId` to `"pingpong"`. A new "platform" `ServiceId` hides all
  stored state (ARCHITECTURE section 5).

Two more problems follow from the layout:
- `platform-base` contains no module at all, so nothing proves the kernel, Migrate or the AppHost wiring until a
  service branch exists.
- `platform-all` inherits the Orleans changes through a merge instead of from base.

**Instead:** make `platform-base` equal ARCHITECTURE step 3, the platform with PingPong as module number 1.
- Have the grain module bring its own silo: `PingPong.Module.AddServices` calls an idempotent
  `builder.AddPlatformSilo()` from a small `Platform.Orleans` library that only grain modules reference.
- `AddOrleans`/`UseOrleans` reuse one silo builder across calls (`OrleansBuilderMarker` is in `Orleans.Runtime`
  10.4.2), so a second grain module composes cleanly.
- With this shape, `Platform:Modules=office` runs **no silo at all**.
- `svc-pingpong` then becomes `base + modules/PingPong/web/`, a true one-folder diff like the other three.
- The host stays JIT, as the rulebook says. Drop departure 9.2, and show AOT through the rulebook's extraction-ready CI
  job (publish a non-Orleans module alone as an AOT host, the shape the spike already has) rather than by changing
  the product host's mode per branch.

### B2. Swapping the people port changes whose ids the data points at (section 7)

Office's tasks, leave and assets refer to "people". Telesales leads have an "owner" agent. In the single-service
branches those are local rows with local ids. In `platform-all` the port is re-implemented by a Directory adapter,
which means:
- every stored reference now points into a different identity space;
- there is no foreign key across databases;
- existing rows are orphaned, or silently mean someone else.

There is a second effect. A port with a "default local implementation" means that in `platform-all`,
`Platform:Modules=office` without Directory quietly falls back to local people. That is the opposite of the
rulebook's ruling 6 (a missing dependency refuses to start). The fallback may be fine, but it has to be chosen on
purpose and written down.

**Instead:** fix the identity before writing any table.
- Every module stores people by a stable natural key: the account name (`alice`), unique per module.
- Office keeps its own `people` table, because role and team are Office's facts, with an `account` column.
- In `platform-all` the adapter only resolves and validates accounts and supplies display names. Alternatively, an
  explicit `plat office people sync --from-directory` copies them over through the facade.
- Then the same rows mean the same person in both branches.

---

## Should-fix

### S1. "One folder plus one line in three files" is not true, and the merge will not be mechanical (section 1)

Count what `svc-office` actually touches:
- `modules/Office/**`
- `Platform.slnx`
- `Platform.Host.csproj` and `Program.cs` (2 lines)
- `Platform.Cli.csproj` (the Contracts reference) and `Program.cs`
- the AppHost: today PingPong needs about 4 resources per database (admin database, app password parameter, app
  connection string, migrate environment variable)
- the web shell's module list and its colours (section 8)
- the architecture test's assembly list
- CI and `deploy/compose`

That is about 10 files. Four branches that each append a line at the same spot conflict in every one of them, so
`platform-all` is a four-way hand merge.

**Instead:** use globs wherever composition happens at compile time, and keep explicit lines only where the plan wants
them visible.
- `ProjectReference` globs: `..\..\modules\*\*.Contracts\*.csproj` in the CLI and `..\..\modules\*\*.Module\*.csproj`
  in the host. Migrations are already globbed.
- An AppHost helper, `platform.AddModuleDatabase("office")`, that creates all the per-database resources in one line.
- `[RegisterCommands]` in the CLI (S2).
- That leaves exactly two explicit lines per module (`AddModule`, `MapModule`) and one web import.
- Also write down the branch flow: base-level fixes are made **only on base** and merged forward into every `svc-*`.
  Never fix them in a service branch, or the same fix is made four times and conflicts four times.

### S2. The CLI can nest verbs, but the plan's command tree breaks "one registration line" (sections 2, 6)

What ConsoleAppFramework supports (checked in the 5.8.1 README): nested paths separated by spaces, either
`app.Add<T>("directory users")` or `app.Add("foo bar", ...)`. So `plat directory users list` works.

The problem: Directory alone needs users, groups, ous, computers, policies and logon. That is 6 `Add` lines in
`Platform.Cli/Program.cs` for one module, not one.

**Instead:**
- Put `[RegisterCommands("directory users")]` on each command class inside `modules/Directory/cli/`. It is source
  generated at compile time (no run-time reflection, so it fits the plan's own principle), and the module owns its
  whole command tree with zero lines in `Program.cs`.
- Verify one nested path under Native AOT before relying on it; the README shows only single-segment
  `RegisterCommands` examples.
- Also name the shared CLI plumbing the plan leaves out: one API client (`PLAT_API_URL`, `PLAT_API_KEY`, bearer
  header, Problem Details turned into field errors), generalised from PingPong's `ApiErrorFilter` and typed client.
  Every module's `cli/` code needs it.

### S3. Compiling `modules/*/web` into a Vite app outside its root breaks module resolution and styling (sections 2, 8)

Files under `modules/X/web/` sit outside `src/Platform.Web`. Three things go wrong:
- **Packages are not found.** Bare imports (`react`) are resolved by walking up from the *importing file's* folder,
  which never reaches `src/Platform.Web/node_modules`. TypeScript type resolution behaves the same way. Result:
  "cannot find module 'react'" in the editor, in `tsc`, and very likely in Vite.
- **Styles go missing.** Tailwind v4 scans from the current working directory by default, so classes used only in
  module files are not generated. Those files must be registered with `@source`.
- **The dev server may refuse files.** Vite's `server.fs.allow` falls back to the project root unless a `package.json`
  has a `workspaces` field (or a `pnpm-workspace.yaml` exists), so files under `modules/` may get a 403.

**Instead:** use npm workspaces at the repo root.
- `"workspaces": ["src/Platform.Web", "modules/*/web"]`, so `node_modules` is hoisted to the root and resolution,
  TypeScript and Vite's workspace detection all work.
- Each `modules/X/web` exports one `WebModule` object (`name`, `title`, `accent`, `routes`): the TypeScript mirror of
  `IModule`.
- The shell imports each module explicitly, one line each, like the host and the CLI.
- The CSS gets `@source "../../../modules/*/web";`.
- Move the module accent colours out of the shell's tokens (section 8) into each module's `WebModule`. Otherwise
  `platform-base` hard-codes four products it does not contain.

### S4. The web app fires an existing trigger the plan ignores: generated clients for another language (sections 2, 9)

`docs/PLAN.md` section 2 says to add "committed `openapi.json` + generated clients" when there is "a consumer ... in
another language". TypeScript is such a consumer. Without this, the plan implies hand-written TypeScript copies of
every Contracts record and route. A renamed DTO field then breaks the web app at run time, not at build time, which
is the exact failure PLAN.md introduced Contracts to prevent.

**Instead:**
- Generate the OpenAPI document with .NET 10's `Microsoft.AspNetCore.OpenApi`, at build time or from a Development
  endpoint.
- Generate TypeScript types from it (`openapi-typescript`, optionally with `openapi-fetch`).
- Commit the document and the generated types, and have CI fail when they drift.
- Spike the build-time step once with the silo and the LDAP listener registered, to confirm generation never starts
  hosted services.

### S5. `AddModuleDatabase` brings back the key string ARCHITECTURE section 4 rejected, and puts Npgsql in the kernel (sections 2, 3)

What the plan proposes: a **keyed** `NpgsqlDataSource` wrapped by an internal `XDb`. The keyed data source is still in
the container, so any module can write `[FromKeyedServices("office")] NpgsqlDataSource`. The rulebook says each
module reaches only its own database "rather than a key string anyone can type".

Two more problems:
- Putting the helper in `Platform.Modules` gives the package-free kernel ("one interface and two extension methods")
  an Npgsql dependency.
- Section 2 mentions an `IModule.Database` member that section 3 never defines. The plan is inconsistent with itself.

**Instead:**
- Use `builder.AddModuleDatabase(OfficeModule.Name, ds => new OfficeDb(ds))`. It builds the data source (pool max 4,
  min 0, GSS off) and registers **only** the internal wrapper type, so there is nothing anyone else can name.
- Put it in a small `Platform.Postgres` project that only SQL modules reference.
- Drop "+ IModule.Database".

### S6. Put the `/api` prefix and authentication in the host; give routes one source of truth; stop the SPA fallback from swallowing `/api` (sections 3, 5)

- **Route prefix and auth.** The spike's `MapModule` extends `WebApplication` and maps `"/" + Name`. Change it to
  extend `IEndpointRouteBuilder` (read config from `endpoints.ServiceProvider`). Then the host writes
  `var api = app.MapGroup("/api").RequireAuthorization(); api.MapModule<OfficeModule>();`.
  - The kernel stays unchanged and knows nothing about `/api`.
  - Every module is behind auth by construction; `/api/session` is the one anonymous route.
- **Route strings.** Today a prefix is written in Contracts' `Routes` as well as in the kernel. Put the module name in
  Contracts (`OfficeApi.Name = "office"`, with `OfficeModule.Name => OfficeApi.Name`) and derive every route from it.
- **SPA fallback.** A `MapFallbackToFile("index.html")` fallback also matches unknown `/api/...` paths. That includes
  every route of a module switched off by `Platform:Modules`, which would return 200 HTML that the CLI then fails to
  parse. Add a fallback on the `/api` group that returns a 404 Problem Details.
- **Auth handler.** Use one authentication handler that accepts the bearer header or the session cookie, rather than
  two schemes plus a selector.
- **Directory-backed admin sign-in (section 7).** It inherits Directory's lockout. Anyone who can reach the sign-in
  page can lock the admin out, so the operator key must remain as break-glass access.

### S7. Departures from the rulebook that section 9 does not list

1. **Roles.** The rulebook (section 5) has three roles per module and a `db/platform/` provisioning script. The plan
   has two roles (no `<m>_migrate` login) and does provisioning inside Migrate. That may well be more elegant (one AOT
   binary, no shell script), but it is a departure and must say so.
2. **PingPong's public interface breaks.** `/players` becomes `/api/pingpong/players`. `X-Admin-Key` and
   `PINGPONG_API_URL` / `PINGPONG_ADMIN_KEY` go away. The AppHost's `seed`/`reset` dashboard commands hard-code
   `/players` and `/ops/reset-all`. The Compose files change.
3. **A non-HTTP listener in the host.** LDAP on port 3890 is new process surface. Caddy cannot front it, the Compose
   port and Aspire endpoint need deciding, and it costs memory against the budget.
4. **The rulebook's section 10 checklist is skipped.** It asks for an ADR per module, a module README, a `BUDGET.md`
   line (a rule from module #2, so it applies now), and a backup line plus restore drill. Plan section 10's
   verification list has none of these.
5. **`Platform:Modules` is never mentioned**, although it is the rulebook's own way to "see each one alone" inside
   `platform-all`. The web rail should render from a `/api/modules` list of enabled modules, not a fixed list of four.

---

## Nice-to-have

### N1. The LDAP listener: how to build it

- **Don't** have the module call Kestrel's `Listen(...)` in code. Endpoints configured in code override
  `ASPNETCORE_URLS` (Kestrel logs "Overriding address(es)"), which would drop the HTTP port Aspire assigned. Use a
  hosted service with a `TcpListener`, or Kestrel endpoints from configuration.
- Parse BER with the in-box `System.Formats.Asn1` (`AsnReader` with `AsnEncodingRules.BER`): no package, AOT safe.
- PBKDF2 at 600k iterations takes tenths of a second per bind on 1 vCPU. Unauthenticated binds can therefore saturate
  the box before lockout triggers. Rate-limit per source address *before* hashing.

### N2. Telesales "next lead": hand out a lease, not a held lock

`FOR UPDATE SKIP LOCKED` must claim the lead in a short transaction (`UPDATE ... SET claimed_by, claimed_until ...
RETURNING`). Holding the row lock for the length of a call would also hold a connection from a pool capped at 4 (the
rulebook's connection budget), so at most 4 agents could work at once and the rest of the module would starve.

### N3. Say how the web app gets into the host

- **Dev:** the plan should have Vite proxy `/api` to the host, so the cookie is same-origin and there is no CORS
  (production has one origin; dev should too).
- **Publish:** state how `dist/` reaches the host's `wwwroot`: an MSBuild publish target that runs the npm build, or
  Aspire's JavaScript hosting with container files. The Compose image build then needs Node, which the plan should
  also state.

---

## Verdict on elegance

The plan's central idea is genuinely elegant:
- a module owns one folder, and the host, CLI, web app and Migrate each compile in what that folder offers;
- one name (`IModule.Name`) serves as route, database, CLI verb and web route.

It is a faithful and tasteful extension of the rulebook. Where it falls short of "the most elegant way", it does so by
accepting irregularity for the sake of the branch picture:
- one branch (PingPong) is secretly a platform migration;
- AOT-ness becomes a property of the branch rather than of the process;
- a port swap changes data identity;
- the "one line" claim is really ten files.

The fix is mostly subtraction:
- the base is the rulebook's step 3, so it includes PingPong and the host stays JIT;
- every service branch, including PingPong's web app, is exactly one folder;
- people are keyed by account name everywhere;
- composition is by compile-time glob except the two explicit host lines;
- the kernel stays one interface and two methods, with database and Orleans helpers in their own small libraries.

Do that, and the branch diff really does demonstrate that a service is a folder.
