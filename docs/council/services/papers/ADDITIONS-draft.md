# Additions: agents, identity, per-PC apps, IDs, realtime (draft for the council)

Dev's second round of asks, on top of PLAN.md. Every item reuses something the plan already has; nothing here is a
second way of doing a thing the platform already does.

## A1. One operation, four doors (HTTP, CLI, web, agents)

- Each module already has one set of operations behind `/api/<module>`. **MCP** is a fourth projection of the same
  operations, not a new feature set: a module adds a `<X>Tools` class (`[McpServerToolType]`) in its `.Module`
  assembly whose methods call the same internal services its endpoints call. Tool names `<module>_<verb>`
  (`office_request_leave`, `telesales_next_lead`, `pingpong_rally`). Read-only and destructive hints set on each tool.
- **Transport**: MCP Streamable HTTP at `/mcp` on the host (ModelContextProtocol.AspNetCore 2.4.1), behind the same
  sign-in as `/api` (Bearer). Tools the caller's roles do not allow are not listed and are refused if called.
- **A2UI v1.0 over MCP** (the "Serve A2UI layouts from an MCP server" pattern in the A2UI docs): each module ships
  one or two layout templates as MCP resources `a2ui://<module>/<surface>` (`application/a2ui+json`: `createSurface`
  + `updateComponents`, Basic Catalog v1, data bound with `{"@path": ...}`). The matching tool returns
  `_meta.ui.resourceUri` plus an embedded `updateDataModel`. Templates live in `modules/<X>/agent/*.a2ui.json`,
  embedded in the module assembly, validated in a test against the v1.0 rules we can check offline (version "1.0",
  one `root`, ids UAX#31-ish `[A-Za-z_][A-Za-z0-9_]*`, every child id exists, no `theme`).
  Planned surfaces: `pingpong/leaderboard`, `office/out-this-week`, `telesales/lead-card`, `directory/logon-result`.
- The web app renders the same templates with `@a2ui/react` 0.17 in the wiring strip ("what an agent sees"), so the
  templates are proved by our own renderer, not only by a schema.
- **Not adopted**: A2A and AG-UI. The platform is a tool server, not an agent; MCP is the door agents use. Recorded
  as a departure with the trigger to revisit (an agent of our own that talks to other agents).

## A2. Identity: Directory is the source, ASP.NET claims are the contract

- Kernel gains one port, `IIdentityProvider` (sign in with account + password [+ computer]; refresh a principal by
  id). The host uses it if a module registers one; without it only the operator key exists (as today).
- Sign-in result becomes a `ClaimsPrincipal` on `HttpContext.User`: `sub` (the user's TypeID), `name`, `role`
  claims, `app` claims, optional `device` (computer TypeID). Modules use plain ASP.NET authorization
  (`.RequireAuthorization("office.approver")`); no custom auth in modules.
- **Roles** are declared by modules: `IModule` gains `static abstract IReadOnlyList<ModuleRole> Roles` (name +
  one-line description), e.g. `office.approver`, `office.member`, `telesales.agent`, `telesales.lead`,
  `pingpong.player`, `directory.admin`. The host registers one authorization policy per role.
- In Directory, **security groups carry role grants**; a user's roles = grants of every group they are in,
  transitively (nesting already cycle-safe). The operator key holds every role (break-glass, audited).
- Roles are re-read at most every 30 s per session and immediately on a change event (A5), so removing someone from a
  group takes effect without signing them out.
- Web: the sign-in page takes the operator key **or** account + password. CLI: `plat login <account>` (prompts,
  no echo) stores a session token in `~/.config/plat/session` (0600); `PLAT_KEY` still wins.

## A3. All or none per PC: apps are a Group Policy setting

- The plan's simplified Group Policy gains one typed setting, `apps` (list of module names, or `*`). It merges down
  the OU path like every other setting, nearer OU wins, and the effective value shows which OU it came from.
- **What a session sees** = modules the process runs ∩ the computer's effective `apps` (if signed in from a joined
  computer) ∩ modules the user holds at least one role in. Operator key: everything the process runs.
- `GET /api/platform` returns that list plus `me` (name, kind, roles, device). The web switchboard draws only those
  jacks (none: an empty board that says why); `plat` hides commands of modules not in the list (help shows them
  greyed with the reason).
- Two levels, both explicit: `Platform:Modules` = what a *process* runs (install); `apps` policy = what a *PC or OU*
  is given (assignment).
- **The desk**: a Directory page and `plat directory logon PC-042 alice` show the logon result as a PC desktop: the
  apps that PC gives that user, the effective policy, the groups. Switch OU or policy, watch the desk change live.

## A4. IDs: UUIDv7 in the database, TypeID on the wire

- Every entity id is a UUIDv7 (`Guid.CreateVersion7()`, time-ordered, good B-tree locality) stored as Postgres
  `uuid`. Natural keys stay unique columns (account name, computer name), never primary keys.
- On the wire, in the CLI and in URLs ids are **TypeIDs** (`usr_01h455vb4pex5vsknk084sn02q`: type prefix +
  Crockford base32 of the UUID, the jetify TypeID spec). The prefix makes a pasted id self-describing and lets the
  API refuse a computer id where a user id is expected. Kernel: one `TypeId` struct (parse, format, prefix check).
  Prefixes: `usr`, `grp`, `ou`, `pc`, `pol`, `person`, `leave`, `asset`, `camp`, `lead`, `call`.
- **Across modules** nothing joins: a module stores the other module's TypeID plus a display snapshot (name), and
  resolves through a port when it needs fresh data. Directory's ids are the identity everyone else stores (`sub`).

## A5. Realtime: one SSE stream of "something changed"

- `GET /api/events` (Server-Sent Events, built into .NET 10 `TypedResults.ServerSentEvents`). Events carry only
  `{module, topic, id, at}`; the web app invalidates the matching TanStack Query keys and refetches through the
  normal, authorized API. No data in events means no second authorization path.
- Kernel: an in-process `PlatformEvents` hub (bounded channel per subscriber, drop-oldest, heartbeat every 15 s).
  Modules publish after their transaction commits. Single host per machine today; multi-host would bridge through
  Postgres `LISTEN/NOTIFY` (recorded, not built).
- Events are filtered by the caller's visible modules (A3).
- `plat events` tails the same stream in a terminal.

## A6. Databases (restating the rule Dev asked about)

One server, one database per module created by Migrate (`CREATE DATABASE`), roles `<m>_owner` / `<m>_app`, password
derived from one secret, migrations embedded from `modules/<X>/db/migrations`, app login has DML only and cannot
connect to any other module's database (proved by a test matrix).

## A7. Fun, within the floor

- Switchboard lamps light live as events arrive; a lamp pulses once when its count rises (off under reduced motion).
- PingPong: a live rally line; the ball crosses the table on each hit as SSE events arrive.
- Telesales: a won deal rings a small bell on the panel (visual; sound off by default, toggle remembered).
- Office: "who's out this week" as a strip of faces with initials.
- Directory: the desk (A3).
- `plat` prints a one-line ASCII lamp board for `plat status`.
