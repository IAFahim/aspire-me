# Additions: the second and third councils and the ruling

Date: 2026-12-05. Plan under review: the draft of [ADDITIONS.md](papers/ADDITIONS-draft.md), now rewritten as
[ADDITIONS.md](../../services/ADDITIONS.md),
and Dev's third round of asks. Seven critics read them against the code on `claude/platform-base`. Their papers,
unedited:

- Round 2, the additions: [F identity and security](papers/critic-F.md), [G elegance and scope](papers/critic-G.md),
  [H protocol correctness](papers/critic-H.md), [I data, ids and realtime](papers/critic-I.md),
  [J experience](papers/critic-J.md).
- Round 3, Dev's third asks: [K a framework-free core](papers/critic-K.md),
  [L performance, transport, caching](papers/critic-L.md). Both ran experiments; every number below is theirs,
  measured on this machine (Intel Sapphire Rapids, 4 vCPU, AVX-512, .NET 10.0.15).

"Adopted" means the design now does what the critic asked. "Changed" means it does something else, with the reason.
ADDITIONS.md was rewritten from this ruling.

## Dev's third asks, and what each one became

| Ask | Ruling |
|---|---|
| "Not depend on any framework. Logic fully separated. Run the whole business in the CLI or MCP and throw out the rest." | **Adopted (K).** Each module's logic is `<X>.Core`: BCL only, Native AOT, no ASP.NET, Orleans or Npgsql. It holds one operation interface `I<X>` and its implementation `<X>Ops`. Every door (HTTP, CLI, MCP, web) calls `I<X>`. `plat` binds `I<X>` either to the host over HTTP (`PLAT_URL=https://…`) or straight to the database (`PLAT_URL=postgres://…`, no host). `plat mcp` serves the same operations over stdio MCP. A differential test proves both bindings return equal results. |
| "QUIC/HTTP/3 ready. Look up GenHTTP." | **Adopted at the edge (L).** Caddy, already the plan's TLS edge, serves HTTP/3; proved with `curl --http3-only` → `HTTP/3 200 … server: Kestrel`. Kestrel HTTP/3 cannot run here (no IPv6 in this kernel; `libmsquic` is in neither aspnet:10.0 image). The exact Kestrel settings are recorded with the trigger "the host is exposed with no proxy". **GenHTTP not adopted:** its Kestrel engine measured 147k req/s against plain Kestrel's 161k, its own engine needs IPv6, and the core is framework-free already, so the HTTP layer is replaceable without it. |
| "Cache Redis." | **Changed (L).** On one machine Valkey saves 57 µs a lookup against Postgres; an in-process HybridCache hit saves 96 µs. So: HybridCache in-process now, for role lookups only (30 s, tag-removed on every membership, OU or policy write). Logon and password checks never hit a cache. Redis (or Valkey) as the second level is added when there is a second host; the packages and versions are recorded. |
| "Full validation." | **Adopted.** All validation lives in `<X>.Core` as `Rules` that return errors (never throw), so no door can skip it. Errors map once per door: HTTP 400/404/409/403 (RFC 9457 problem details with per-field `errors`), CLI exit codes 3/2/3/4, MCP `isError` with the errors as structured content. |
| "As simple as possible, no comments." | **Adopted with one exception (K).** No comments in C#: a test scans every file's trivia. Intent goes into names and test names; the "why" goes into the manual. The exception is `///` in `cli/`: ConsoleAppFramework reads help text and option aliases only from it (verified: without it `-m` is "not recognized"). It is generator input, guarded by a `--help` test. MCP tools use `[Description]` attributes. Vendored SQL (the Orleans scripts) is left as shipped. |
| "Lowest cyclomatic complexity." | **Adopted (K).** CA1502 as a build error: at most 4 in `<X>.Core`, at most 6 in adapters and doors, tests exempt. Verified that the analyzer needs no package, only `CodeMetricsConfig.txt`. A test prints complexity and maintainability for every method into `docs/COMPLEXITY.md`. Below 4 the code splinters into one-line methods, which makes the next rule worse. |
| "Take any method into another program: it must compile, given the methods it relies on." | **Adopted as a test (K).** The transplant test compiles each Core method together with the Core symbols it uses, and nothing else, against the BCL. Zero errors required. It caught a hidden `global using` in K's experiment. Banned in Core by RS0030: `DateTime(Offset).Now/UtcNow`, `Guid.NewGuid/CreateVersion7`, `Random`, `Console`, `Environment`, `System.IO`, `System.Net`. Time and ids are passed in, so every Core method is a function of its arguments. |
| "Mathematically correct." | **Adopted as properties, stated honestly.** Each module states its invariants and CsCheck checks them on random inputs against a small reference model (for example: membership over random cyclic group graphs equals BFS reachability; no two agents ever hold one lead). That is evidence over millions of cases, not a proof; the manual says so. |
| "Bench it. Not one clock cycle. SIMD-able. Use modern hardware." | **Adopted where it measures (L).** `bench/Platform.Bench` (BenchmarkDotNet 0.15.8) into `docs/BENCH.md`, stamped with the commit and CPU. SIMD only on columns of numbers, where it measured: dashboard sums (`TensorPrimitives`, 12× faster) and the "out this week" overlap scan (`Vector256`, 3.5× faster). Each SIMD method has a scalar twin and a property test that they agree. Everything else waits on a 98 µs database round trip, and SIMD there would be decoration. PBKDF2 (120 ms, deliberate) caps one host near 16 logons a second; that goes in BUDGET, not in a profiler. |
| "Every service should have those fundamental things." | **Adopted.** One module checklist, enforced by an architecture test: Core, store adapter, HTTP endpoints, CLI commands, MCP tools, one A2UI surface, roles, change events, migrations, property tests, a bench where there is a hot path, and a manual chapter. |
| "Documents written like an aircraft engine manual." | **Adopted.** `docs/manual/` follows the shape of an aircraft maintenance manual: numbered chapters and tasks, Simplified Technical English (one instruction per sentence, active voice, at most 20 words), WARNING (people or data at risk), CAUTION (equipment or data at risk), NOTE. Each task lists its preconditions, its steps and how to check the result. |

## Round 2 blockers (F to J)

| # | Finding | Critics | Ruling |
|---|---|---|---|
| 1 | `/mcp` is outside the `/api` gate, the gate builds no `ClaimsPrincipal`, and the MCP SDK's `[Authorize]` reads `HttpContext.User`. | F, H | **Adopted.** The gate becomes one ASP.NET authentication scheme that reads Bearer or the session cookie and builds the principal. A fallback policy requires a signed-in user everywhere except `POST /api/session`, `/health` and static files. `MapMcp("/mcp").RequireAuthorization()`, `AddAuthorizationFilters()` once, in the host. |
| 2 | MCP must refuse a foreign `Origin` (spec 2025-11-25: MUST, 403). The SDK checks only `Accept`. | H, F | **Adopted.** A small middleware on `/mcp`: an `Origin` that is present and not ours is 403. `AllowedHosts` is set. MCP runs stateless. |
| 3 | The operator key in an agent's config is a confused deputy: it holds every role, and any text the model reads can steer it. | F, H | **Adopted.** `/mcp` refuses the operator key. Agents use per-user tokens (`plat token new`): random, stored as SHA-256, revocable, carrying the account name, re-reading roles. Identity-changing operations (passwords, membership, role grants, join secrets) are not MCP tools at all. Static Bearer instead of OAuth is recorded as a departure; 401 answers `WWW-Authenticate: Bearer`. |
| 4 | `?agent=alice` lets any agent act as anyone once real users exist. | F | **Adopted.** The agent is the caller. `?agent` / `--agent` is honoured only for the operator or `telesales.lead`, and every use is audited. `Rules.Can` in Core decides, so all doors enforce it. |
| 5 | `apps` cannot be a security boundary: a browser cannot prove which PC it is on. | F, G | **Adopted.** Roles authorize; `apps` only shapes the switchboard and `plat` help. The web sign-in has no computer field; a `device` exists only in a Directory logon made with a machine secret. SSE and MCP filter by role. |
| 6 | Visibility was defined three ways, one with no source; member roles existed only to show an app. | G, J | **Adopted G's fix.** `apps` applies to users as well as computers (it merges down the user's OU path, as software assignment does in AD). Visible = what the process runs ∩ the user's effective `apps`. The desk shows PC ∩ user. Roles gate actions only; `office.member` and `pingpong.player` are cut. The operator sees every module, with a banner that says so and links to the desk. |
| 7 | "Empty board that says why" has no why; web hides while CLI greys. | J | **Adopted.** `GET /api/platform` returns `modules` and `hidden: [{module, reason, source}]`. Web and CLI both show hidden modules dimmed, with the reason and one next step. `Platform:Modules` accepts an explicit `none`; an unknown module name stops the host at startup. |
| 8 | Directory sign-in reverses the first ruling's cut without saying so. | G, J | **Adopted.** Recorded as a departure: Dev asked for users and roles. It is built first and alone, with critic B's checks run again. |
| 9 | Login CSRF and account enumeration on the new sign-in. | F | **Adopted.** Origin checked on `POST /api/session`; a fresh token is always minted and the presented one revoked; JSON-only body; one identical 401 for a bad key, an unknown account, a wrong password, a locked or disabled account; a dummy PBKDF2 for unknown accounts so timing reveals nothing. |
| 10 | TypeID makes the directory's id what other modules store, reversing ruling 6 (people by account name) and the frozen PingPong keys. | G, I | **Changed: TypeID cut (G).** UUIDv7 `uuid` primary keys inside a module, generated in the shell and passed into Core; plain UUID strings on the wire. Names are the human handle in URLs and the CLI (`plat directory user alice`). Across modules people are keyed by account name; account names are immutable, so there is nothing to orphan. If renames are ever wanted, the uuid becomes the cross-module key then. Lists order by `(created_at, id)`, because UUIDv7 is not ordered within a millisecond (I measured 100,009 out-of-order pairs in 200k). |
| 11 | Lost invalidations are silent: drop-oldest, the reconnect gap and a restart all lose events; after a restart the stream gets 401 and the tab sits dead. | I, J | **Adopted.** Per subscriber a dirty set of topics, not a queue, so nothing important is dropped. Every stream opens with `hello` and the host's epoch; a new epoch means "refetch everything". A 401 on reconnect sends the page to sign-in. A live / reconnecting lamp is always visible. Heartbeat `event: ping` every 15 s, `X-Accel-Buffering: no`. |
| 12 | Six tabs freeze the app: HTTP/1.1 allows six connections per origin and each tab's EventSource holds one. | I | **Adopted.** One stream per browser: the tab holding a `navigator.locks` lock owns the EventSource and fans events out by `BroadcastChannel`. HTTP/3 at Caddy removes the limit in production as well. |
| 13 | No live-region policy; one event per rally hit floods screen readers. | J | **Adopted.** One event per rally, not per hit. Lamps change silently; only a result the user asked for is announced. Rows never reorder under the pointer. |

## Round 2 should-fix, adopted

- Streams are keyed by session: signing out ends them, and a membership change re-filters open streams (I).
- Publish after commit through one helper; grains publish after `WriteStateAsync` (I).
- Clients debounce invalidation for 200 ms (I). The `/health` result is cached for 5 s (I).
- Roles: `IModule` gains a `static virtual` `Roles` with an empty default, so modules without roles change nothing (G).
- A role comes from a grant on a group's id, never from a group's name (F).
- MCP: all four tool annotations set; `[McpMeta]` is not copied into results, so `_meta.ui.resourceUri` is set by
  hand; A2UI templates are display-only and checked with `@a2ui/agent`'s `validatePayload`; zod stays on 3; no
  Markdown renderer; the web strip reads `GET /api/<module>/agent/<surface>` (H).
- A2UI: one surface per module, not two (G).
- No LISTEN/NOTIFY now: it reaches only one database's listeners and would cost a pool slot per module. Trigger:
  a second host (I).

## What was not adopted, and why

- **A2A and AG-UI.** The platform is a tool server, not an agent. Trigger: an agent of our own that talks to others.
- **GenHTTP.** Measured slower here and adds a second HTTP layer (above).
- **Redis now.** Measured: the win on one machine is in-process (above).
- **SIMD on policy merge, LDAP filters, the lead queue and the leaderboard.** Each waits on I/O or takes nanoseconds.
- **PingPong standalone reading grain-stored players.** Orleans storage is a binary format and Orleans is not AOT.
  `plat` without a host plays PingPong against an in-memory store and says so.

## Departures from ARCHITECTURE.md added by this ruling

1. Directory accounts sign in to the platform (reverses the first ruling's cut; Dev's ask).
2. A module is now Core + store adapter + Module, not Contracts + Module. `<X>.Contracts` merges into `<X>.Core`.
3. `plat` may bind to the database directly (operator only, with the database secret), not only to the host.
4. Static Bearer tokens for MCP instead of OAuth with protected resource metadata.
