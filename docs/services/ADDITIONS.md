# Additions as ruled: one core, four doors

Dev's second and third rounds of asks, on top of PLAN.md, after two councils
([ruling](../council/services/RULING-2.md); the draft they reviewed is
[papers/ADDITIONS-draft.md](../council/services/papers/ADDITIONS-draft.md)). Where this file and PLAN.md differ,
this file wins.

## B1. The module shape

```
modules/<X>/
  <X>.Core/        BCL only, Native AOT. The whole business of the module.
  <X>.Postgres/    the store adapter (Npgsql). PingPong: PingPong.Grains (Orleans).
  <X>.Module/      IModule, HTTP endpoints, MCP tools, A2UI surface. ASP.NET.
  cli/             commands written against I<X>, plus <X>Http : I<X>. Compiled into plat.
  db/migrations/   SQL, embedded by Migrate.
  web/             the module's pages. Compiled into Platform.Web.
  tests/<X>.Tests/ properties, endpoints, store, doors agree.
  README.md        what it is; the manual chapter is in docs/manual.
```

`<X>.Core` holds, and only holds:

| Part | Shape |
|---|---|
| Records | domain and wire records (`sealed record`), immutable |
| `Rules` | `static` validation, returns `ImmutableArray<Error>`, never throws |
| Decisions | `static` pure functions; time (`DateTimeOffset now`) and new ids (`Guid id`) are parameters |
| `Can` | role checks over `Caller` |
| `I<X>` | the operation set: every method is `Task<Result<T>> Verb(Caller, args…, CancellationToken)` |
| `I<X>Store` | the store port |
| `<X>Ops : I<X>` | validate, decide, store; takes `I<X>Store`, `IClock`, `IIds` |
| `<X>Json` | source-generated `JsonSerializerContext` |

Kernel types every Core uses live in `src/Platform.Core` (BCL only):

```csharp
public enum Fault { Invalid, NotFound, Conflict, Forbidden }
public sealed record Error(Fault Fault, string Field, string Code, string Message);
public readonly record struct Result<T>(T? Value, ImmutableArray<Error> Errors);
public sealed record Caller(string Account, ImmutableArray<string> Roles, bool IsOperator);
public interface IClock { DateTimeOffset Now { get; } }
public interface IIds { Guid Next(); }
```

## B2. Four doors, one operation

| Door | Binding | Errors |
|---|---|---|
| HTTP `/api/<x>` | endpoint → `I<X>` (= `<X>Ops` over the store) | 400 (`errors` by field), 404, 409, 403 as RFC 9457 |
| `plat <x> …` | `PLAT_URL=https://…` → `<X>Http`; `PLAT_URL=postgres://…` → `<X>Ops` over the store, no host | exit 3, 2, 3, 4 |
| MCP | host `/mcp` (Streamable HTTP, stateless) and `plat mcp` (stdio); tools call `I<X>` | `isError` + errors as structured content |
| Web | calls HTTP | the same problem details, shown per field |

A differential test runs random inputs through `<X>Ops` directly and through `<X>Http` against the test host and
requires equal results.

Local binding: `plat` with `PLAT_URL=postgres://host:port` and `PLATFORM_DB_SECRET` derives each module's app login
(as the host does) and acts as the operator. PingPong has no local store for grain data (binary Orleans state); its
local binding is in memory, and `plat` says so.

## B3. Identity and roles

- One authentication scheme (`Platform`) reads `Authorization: Bearer <token>` or the `plat_session` cookie
  (`Path=/api`, HttpOnly, SameSite=Strict) and builds a `ClaimsPrincipal`: `name` (account), `role` claims, and an
  `operator` claim. A fallback policy requires it everywhere except `POST /api/session`, `/health` and static files.
- Tokens: the operator key (break-glass, every role, audited, refused on `/mcp`), session tokens (sign-in, in
  memory), agent tokens (`plat token new`, stored as SHA-256 in the directory database, revocable).
- `IIdentityProvider` (kernel port): `SignIn(account, password)` and `Roles(account)`. Directory provides it.
  Without a provider only the operator key exists and the sign-in page shows only the key field.
- Roles are declared by modules (`static virtual IReadOnlyList<ModuleRole> Roles` on `IModule`, default empty) and
  granted to Directory groups by group id. A user's roles = grants of every group they reach, transitively.
  Role lookups are cached in-process (HybridCache, 30 s, removed by tag on any membership, grant, OU or policy
  write). Logon and password checks never touch the cache.
- Roles: `directory.admin`, `office.approver`, `office.admin`, `telesales.agent`, `telesales.lead`,
  `pingpong.admin`. Reading is open to any signed-in user of a module they can see.
- Sign-in: Origin checked, a fresh token every time, the presented token revoked, one identical 401 for every
  failure, a dummy PBKDF2 for unknown accounts.
- Telesales `?agent`: only the operator or `telesales.lead`, audited.
- `/mcp`: Bearer only, never the operator key, a foreign `Origin` gets 403. No identity-changing tools.

## B4. What a session sees

- `Platform:Modules` = what the process runs (`*`, `none` or a list; an unknown name stops startup).
- Group Policy setting `apps` (`*`, or a list) merges down the OU path of users and of computers.
- Visible to a user = process ∩ user's effective `apps`. The operator sees everything, with a banner: "You see every
  module as operator. Open the desk to see what a PC shows."
- The desk (`plat directory desk PC-042 alice`, and a Directory page): installed → PC's `apps` → user's `apps`,
  each step with the OU it came from.
- `GET /api/platform` → `{ me, modules, hidden: [{ module, reason, source }] }`.

## B5. IDs

UUIDv7 `uuid` primary keys, made by the shell's `IIds` and passed into Core. Plain UUID strings on the wire. Names
are the handle in URLs and the CLI (account, computer, OU path, group). Account names are immutable and are the
cross-module key. Lists order by `(created_at, id)`. PingPong keeps its frozen name keys.

## B6. Realtime

`GET /api/events`, `TypedResults.ServerSentEvents`. Events are hints only: `{ module, topic, subject }`. Per
subscriber a dirty set of topics. Each stream opens with `hello` and the host epoch; heartbeat `event: ping` every
15 s; `X-Accel-Buffering: no`. Filtered by role and visibility; ended on sign-out; re-filtered on membership change.
Publishing happens after commit through one helper. The browser holds one stream (`navigator.locks` and
`BroadcastChannel`), debounces refetch by 200 ms, shows a live lamp, and goes to sign-in on 401. One event per
rally. `plat events` tails the stream.

## B7. Databases

Unchanged from PLAN section 4: one database per module, created by Migrate; `<m>_owner` / `<m>_app`; password
HMAC-SHA256(secret, "login:" + m); DML-only app login; the isolation matrix test. New tables use `uuid` keys and
`timestamptz`.

## B8. Agents: MCP and A2UI

- Tools named `<module>_<verb>`, each with all four annotations (`readOnly`, `destructive`, `idempotent`,
  `openWorld` false) and a role requirement where the operation needs one.
- One A2UI v1.0 surface per module, a display-only template `a2ui://<module>/<surface>` (`application/a2ui+json`,
  Basic Catalog v1, `{"@path": …}` bindings). Its tool sets `_meta.ui.resourceUri` and embeds `updateDataModel`.
  Surfaces: `pingpong/leaderboard`, `office/out-this-week`, `telesales/lead-card`, `directory/desk`.
- `GET /api/<module>/agent/<surface>` gives the web strip the same payload, rendered with `@a2ui/react` and checked
  with `@a2ui/agent`'s `validatePayload` in the web tests.

## B9. Transport and cache

Kestrel on HTTP/1.1 and HTTP/2 behind Caddy; Caddy serves HTTP/3 (open UDP 443). HybridCache in-process for roles.
Redis or Valkey only with a second host; the package versions are in critic L's paper.

## B10. Quality gates (every module)

- No comments in C# outside `cli/` (test). `///` in `cli/` only.
- CA1502 as an error: Core ≤ 4, everything else ≤ 6. `docs/COMPLEXITY.md` is written by a test.
- RS0030 bans in Core: clocks, `Guid.NewGuid`/`CreateVersion7`, `Random`, `Console`, `Environment`, `System.IO`,
  `System.Net`. `ImplicitUsings` off in Core.
- Transplant test: each Core method compiles alone with its closure.
- Reflection test: Core references only `System.*` and `Platform.Core`; no mutable fields.
- CsCheck properties against a reference model, at least three per module.
- A bench where there is a hot path: `bench/Platform.Bench` → `docs/BENCH.md`.

## B11. Fun, within the floor

Switchboard lamps light live and pulse once when a count rises (off under reduced motion). PingPong draws the rally
as one animation per rally event. Telesales rings a visual bell on a won deal. Office shows who's out this week as a
strip of initials. Directory's desk animates the funnel from installed to usable. `plat status` prints a lamp board.
