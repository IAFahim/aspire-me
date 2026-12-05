# Critic G: elegance and scope

Read against ADDITIONS.md, PLAN.md, the ruling, ARCHITECTURE section 3 and the kernel code on `claude/platform-base`.
The draft says "nothing here is a second way". Three items are second ways, and the kernel grows by four things
where the rulebook allows one interface.

## Blockers

1. **TypeID reverses ruling blocker 6 and the frozen PingPong keys.** Problem: A4 makes `usr_…` the `sub` that
   "everyone else stores", and says natural keys are "never primary keys". The ruling keys people by account name
   (`alice`) in every module, and PingPong's grains are keyed by player name. Why: that gives two cross-module
   identities, a kernel struct (about 150 lines plus tests) whose prefix list names every module's nouns, and a
   parse step on every route, CLI argument and web link. The only gain is a nicer error when someone pastes the
   wrong id. Route shape already gives that: `/users/{id}` only takes users. Smallest fix: UUIDv7 `uuid` primary
   keys inside a module (one call, `Guid.CreateVersion7()`), plain UUID strings on the wire, and account and
   computer names as the human handle in URLs and the CLI (`plat directory user alice`). `sub` = account name.
   Cut TypeID. If renames are ever wanted, that is when the uuid becomes `sub`, and the change is on the wire only.

2. **Visibility is defined three ways, and one of them has no source.** Problem: what you can see = process ∩ the
   PC's `apps` ∩ "holds a role". A browser session cannot prove which computer it is on. Only a machine with a join
   secret can, so the `device` claim exists only in the simulation. The role rule then forces roles whose only job
   is to show an app (`pingpong.player`, `office.member`). Why: three mechanisms for one question. Smallest fix: Group
   Policy already merges down a **user's** OU path, so let `apps` apply to users too (in real AD, software can be
   assigned to users as well as computers). Then visible = what the process runs ∩ the user's effective `apps`, the
   desk shows PC ∩ user, and roles only gate actions. Drop `device` from sessions and drop the member roles.

3. **A2 brings back a feature the ruling cut and doesn't say so.** Directory sign-in was cut ("One operator key").
   The owner has now asked for it, which is reason enough, but the ruling's reversal has to be written down as a
   departure with its reason. This is the **riskiest addition**: about 700 lines in 10+ files (port, session rework,
   policies, grant tables, `plat login`, the sign-in form). It sits on the request path of every module, and MCP
   filtering, event filtering and visibility all depend on it. Build it first, alone, and run B's checks again.

## Should-fix

- **`IIdentityProvider`**: it has one implementer, so keep it to about 15 lines (sign in, principal). Drop "refresh
  by id" and the change-event path. A 30-second re-read is enough for the demo, and it is one way, not two.
- **`Roles` on `IModule`**: a `static abstract` member forces every module to declare roles and changes the
  interface the plan says is unchanged. Instead, have modules register `ModuleRole` records in DI from `AddServices`
  (kernel gains one record, the interface stays the same). Alternatively, use a `static virtual` member that
  defaults to `[]`.
- **MCP "calls the same internal services"**: there are none. PingPong's validation and its rally loop live inside
  the endpoint handlers. Give each operation one internal function that both doors call; otherwise MCP copies the
  validation. Register tools explicitly (`WithTools<PingPongTools>()` from `AddServices`), never from an assembly
  scan, and check that `AddMcpServer()` can be called once per module. About 450 lines over 6–8 files.
- **"None" works by accident**: `Platform:Modules=none` runs nothing only because no module is named `none`, and a
  typo like `ofice` also runs nothing, silently. Make `none` an explicit word and refuse unknown names at startup.
- **Rally ball per SSE hit**: 1,000 hits produce 1,000 events and up to 1,000 refetches through a drop-oldest queue.
  Animate from the rally response, publish one `rally` event, and coalesce invalidations on the client.
- **Events hub**: about 80 lines is fine, but put it beside `ModuleInfo` as one interface (`Publish`), not as a
  "hub" concept. Leave LISTEN/NOTIFY unbuilt and noted: notifications are per database, so bridging them would mean
  N listeners.

## Cut or defer

- TypeID (blocker 1), saving about 400 lines that touch every route.
- **A2UI down to one surface**: `pingpong/leaderboard`, rendered in the wiring strip. Directory's desk is the next
  candidate. The owner named A2UI, so it stays, but four templates for one idea is decoration. The renderer
  (`@a2ui/react` 0.17) and the docs' v1.0 samples are unproven together: the recipe sample is still v0.9. Drop the
  hand-written C# v1.0 validator. Rendering the template in a web test is the proof the draft already claims;
  vendor the official schema if a check is wanted on the .NET side. About 150 lines instead of about 550.
- The Telesales bell's sound and its remembered toggle: keep the visual, cut the setting.
- `plat events` until something other than the web app consumes the stream.

## Keep

- MCP as a fourth projection of the same operations: the right shape, and A2A/AG-UI declined with a stated trigger
  to revisit.
- `apps` as a Group Policy setting. It is faithful reuse, and the desk makes it visible.
- SSE events that carry only `{module, topic, id, at}`, refetched through the normal API, so there is no second
  authorization path. About 300 lines.
- A6 as a plain restatement. Office's face strip, which is a rendering of an existing page, not a feature, so Office
  stays "as simple as possible".

**Minimum the owner can see**: switch `Platform:Modules` between `none`, `office` and all, and watch the board; move
alice into "Leave approvers" and watch Approve appear within 30 s; switch the PC's OU and watch the desk change; ask
an MCP client for the leaderboard and get the A2UI card; see lamps light without a reload.
