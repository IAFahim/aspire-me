# Critic E: scope, simplicity and "will it hold" for one person

Plan reviewed: `docs/services/PLAN.md` on `claude/platform-base` (commit be2b19e), read against `docs/ARCHITECTURE.md`,
`docs/council/DEBATE.md`, `src/`, `tests/`, `scripts/`, `.github/workflows/ci.yml` and `spikes/modular-host/`.

Facts checked in this sandbox while reviewing (2026-12-05):
- `ldapsearch` is **not installed**; `psql`, `docker`, `node` 22 are. Only `postgres:17.6` and `postgres:18.6` images are local.
- `docker manifest inspect mcr.microsoft.com/playwright:v1.57.0-noble` **resolves**: the registry that hosts the
  Playwright image (browsers baked in) is reachable from here. The image was not pulled (about 2 GB), so a pull and a
  run are still unproven.
- The branch named `claude/platform-base` today still holds `src/PingPong.*`; the platform shape the plan's base
  describes does not exist yet. Every CI job (`postgres-smoke`, `compose-smoke`, the restore drill in
  `scripts/smoke-compose.sh`) proves things only through PingPong.
- The grains have no `[GrainType]` today, so their ids are Orleans' implicit ones (`PlayerGrain` -> `player`,
  `LeaderboardGrain` -> `leaderboard`).

Ranking: **blocker** (do not start coding before it is settled), **should-fix** (settle before the branch it touches),
**nice-to-have**.

---

## Findings

### 1. BLOCKER: a base "with no product module" cannot prove anything, and the PingPong move is not "one folder"

Section 1 says each `svc-*` branch differs from base by one folder plus one line in three files. For PingPong that is
false: its branch also brings the Orleans packages and `AddPlatformSilo`, the `platform` clustering database,
`db/orleans/`, the four existing migrations, `deploy/compose`, `deploy/backup/*.sh`, and the three CI jobs that are
today the repo's only end-to-end proofs (least-privilege login, unique-index race, restore drill). Strip PingPong
from base and base's CI proves only that it compiles: the role rules of ARCHITECTURE section 5 (the hardest-won
results of the debate) stop being tested on the branch everyone else is cut from.

Fix:
- Base carries a **test-only fixture module** (in `tests/`, not `modules/`): one table, one endpoint, one migration.
  Base's CI runs `Platform.Migrate --all` on it and keeps every existing role assertion (app login cannot DDL, cannot
  `CREATE ROLE`, cannot connect to another module's database). That keeps the proofs alive with no product in base.
- Put the silo setup **inside `PingPong.Module.AddServices`** (`builder.UseOrleans(...)` is an extension on
  `IHostApplicationBuilder`, which `IModule.AddServices` already receives). Then the host csproj never changes per
  branch, the Orleans packages arrive transitively with the module, and the plan's "host gains Orleans" edit, a
  guaranteed merge conflict, disappears. Rule of two: move it to the kernel when a second grain module exists.
- Say in the plan that `svc-pingpong` also owns `db/orleans/`, the compose stack and the PingPong CI jobs, and that its
  diff is larger for that reason.

### 2. BLOCKER: base will change under four parallel branches unless the plan forbids it

Four helpers building four modules at once will each discover what the kernel and UI kit lack (a table, a dialog,
inline field errors, the API client helper, `AddModuleDatabase` options, auth edge cases). If each fixes base files in
its own branch, `platform-all` turns into a four-way conflict in shared code, and the "one folder" claim is lost.

Fix, in order:
1. **Pathfinder first.** Build Office (the smallest) end to end on base. Every kernel or UI-kit gap it finds is fixed
   **in base**. Then tag `platform-base-v1` and cut the other three branches from the tag.
2. **Path guard as a test, not a hope.** A script in base (`scripts/check-module-diff.sh`) fails when
   `git diff --name-only platform-base-v1...HEAD` touches anything but `modules/<X>/**` and the reserved
   registration slots. Run it in each `svc-*` branch's CI. "The diff *is* the demonstration" then becomes checked.
3. **Reserved slots.** Base ships the registration lines for all four modules as separate commented blocks with an
   unchanged line between each (host `AddModule`/`MapModule`, CLI `app.Add<...>`, AppHost database and secret,
   Migrate's module list). Git merges insertions separated by unchanged lines without conflict, so `platform-all`
   merges cleanly instead of "one-line conflicts".
4. A kernel fix needed later goes to base first, then `git merge platform-base` into each `svc-*`. **Merge, never
   rebase**: the branches are pushed and Dev is looking at them.
5. **No module adds a package version.** Base's `Directory.Packages.props` and `package.json` declare everything any
   module may use. A second `package-lock.json` edit in two branches is the worst conflict in this whole plan.

### 3. BLOCKER: the proposed grain-type names orphan every existing PingPong player

Section 6 freezes the grain types as `pingpong.player` and `pingpong.leaderboard`. Today they are implicitly `player`
and `leaderboard`. ARCHITECTURE section 4 already notes that the storage key includes the grain type; changing it makes
every stored row unreadable, exactly like the `ServiceId` finding in the debate. ARCHITECTURE step 3 also says
"Prove old players still read back", and the plan's verification section omits it.

Fix: freeze **today's** names, `[GrainType("player")]` and `[GrainType("leaderboard")]`: zero migration, nothing
to prove beyond a test. If namespaced names are wanted, that is a data migration with its own test. Either way,
`svc-pingpong`'s definition of done includes: a database dumped from the current branch with players in it, restored
under the moved code, `plat pingpong players get <name>` returns the old counts. Also: clustering moves to `platform`,
so the old clustering tables in `pingpong` become dead; say so in the module README rather than leave a mystery.

### 4. BLOCKER: Dev will most likely read "Directory" as a real Active Directory

His words were "a pc active directory domain controller". The plan is honest in one bullet at the end of the Directory
section ("a Windows PC cannot join it"), but the UI and CLI then say "domain join", "logon", "Group Policy",
`dc=corp,dc=example`. Without care he will try to join his Windows PC, or believe GPO is enforced on something.

Fix, all cheap:
- The module's name in the UI and README is **"Directory (an AD-style model)"**. The README's first paragraph, the
  TOUR's first paragraph and an always-visible line in the Directory page header say: *Windows cannot join this. It
  models AD's objects (OUs, users, groups, computers, policies) and answers LDAP reads. There is no Kerberos, SMB,
  DNS SRV records or policy enforcement on any machine.*
- One sentence pointing to the real thing for when he wants it: a **Samba AD DC** (runs in a container) is an actual
  domain controller Windows can join; this module is for seeing how the pieces work.
- `computers join` output says "recorded a join (simulated)", and `logon` output says "this is what a DC would hand the
  workstation", so no transcript he pastes elsewhere overclaims.
- The same honesty for Telesales ("no telephony: dial starts a timer") belongs in that page's header, not only in the plan.

### 5. SHOULD-FIX: Telesales' "exactly one agent" is wrong as written

`FOR UPDATE SKIP LOCKED` holds the row only until the transaction ends. If "next lead" is one HTTP request that
commits, the lead is free again the moment the response leaves, and the next agent gets the same lead. The concurrency
test would pass (no overlap inside a transaction) while the product hands out duplicates.

Fix: a **lease**. `claimed_by`, `claimed_until` columns; `UPDATE leads SET claimed_by=@a, claimed_until=now()+'15 min'
WHERE id = (SELECT id FROM leads WHERE campaign_id=@c AND status IN (...) AND (claimed_until IS NULL OR claimed_until <
now()) ORDER BY callback_due_first..., id FOR UPDATE SKIP LOCKED LIMIT 1) RETURNING ...`. Logging the call clears the
claim; an agent holds at most one claim (asking again returns the held lead, which also makes a double click
harmless). The race test: 20 agents x N requests, then `SELECT lead_id, count(*) ... HAVING count(*) > 1` returns
zero rows, and an expired lease is handed out again. Also decide **whose "today"**: "calls today" and "callbacks due"
need one configured office time zone, not the server's UTC; the sandbox and the VPS are both UTC and Dev is not.

### 6. SHOULD-FIX: the web shell compiling `modules/*/web` will break on module resolution and on Tailwind

The CLI trick is proven; the web version of it is not, and it has three known traps:
- A `.tsx` file in `modules/Office/web/` that imports `react` resolves `node_modules` by walking up from
  `modules/Office/web`, never reaching `src/Platform.Web/node_modules`. `tsc` and Vite both fail. Use one **npm
  workspace at the repo root** (one `node_modules`, one lockfile), or explicit `resolve.alias`/`paths` for every shared
  dependency.
- **Tailwind v4 does not scan files outside its project** by default: classes used only in `modules/*/web` are
  silently missing from the CSS. Add `@source "../../../modules"` in the shell's CSS, and a check that a class used
  only in a module appears in the built CSS.
- Vite needs `server.fs.allow` for the modules folder in dev.
Also: use **`import.meta.glob('/modules/*/web/index.tsx', { eager: true })`** for the web side. It is resolved at
build time (same spirit as "nothing discovered at run time"), so the web needs no registration line and has one less
conflict point. And the host's SPA fallback must not swallow `/api/*`: an unknown API path returns a 404 Problem
Details, not `index.html` with 200 (a common bug that makes the CLI print HTML).

### 7. SHOULD-FIX: Office is still too big for "as simple as possible"; cut Tasks

People + Tasks + Leave + Assets is four entities and four pages. Tasks is the most generic (every todo app has it), and
its three-column board is the most UI work in the whole plan if done properly (drag and drop with keyboard support).
Leave and Assets are what makes it *office* software, and each shows one honest database idea: Leave a conditional
state change (`UPDATE ... SET status='approved' WHERE id=@id AND status='pending'`, so a double approve is one
decision) and a date-range overlap query for "who's out this week"; Assets an assignment history (who had laptop X
when).

Recommendation: **People, Leave, Assets.** If Tasks stays, no drag and drop: a "move to" button.
Also settle **who owns people** now, because section 7 swaps the source in `platform-all`: Leave and Assets rows point
at people. If people "come from the directory" there, foreign keys to a local table break and existing rows orphan.
Simplest: Office always owns its `people` table; in `platform-all` the adapter only fills a nullable `directory_user`
column and offers "import from directory". Same for Telesales' agents.

### 8. SHOULD-FIX: Directory, keep the story, shrink the protocol

Worth keeping, because they are the story a DC tells: OUs, users, groups, computers, join, logon, effective policy
(one recursive CTE down the OU path with "inherited from": cheap and the most instructive screen of all four modules),
and lockout (one column, and it is what a DC does).
Shrink:
- **LDAP**: keep it, as the one thing standard tools can talk to, but implement BER with the in-box
  **`System.Formats.Asn1`** (`AsnReader`/`AsnWriter` with `AsnEncodingRules.BER`: no package, AOT safe), and cap the
  subset at bind, search with base/sub scope, `&`, `|`, `!`, equality and presence. Substring and one-level scope are
  the first cuts. Make LDAP the **last** Directory phase, behind a cut line, so the rest ships without it.
- **Nested groups**: either cut (flat groups), or reject cycles on insert and test it; a cycle in a recursive
  `memberOf` query otherwise hangs a request.
- **Lockout must be one atomic `UPDATE ... RETURNING`**; a read-count-then-write lets 20 concurrent bad binds through
  before the lock. Test it with a race, like Telesales.
- **PBKDF2 600k on 1 vCPU** is a few hundred ms of CPU per bind. Any unauthenticated LDAP client can burn the CPU by
  spraying binds across accounts (lockout is per account). Keep 600k in production, make iterations configurable so
  tests run fast, bind to localhost by default (the plan does), and write the limit down.
- `ldapsearch` is not installed here: the proof runs it from a container (`docker run --rm --network host` with an
  image that has `ldap-utils`). Plan that, or the LDAP proof is "trust me".

### 9. SHOULD-FIX: define "see if it holds" as six scripted checks, not adjectives

Dev's "see if it holds" deserves concrete, repeatable answers. One script per branch (`scripts/hold-<x>.sh`), each
check printing what it did and what it saw:
1. **Restart:** write data, `kill -9` the host mid-write, start it, counts match what the API acknowledged.
2. **Database down:** stop Postgres for 20 s under traffic. `/health` reports unhealthy, the API answers 503 Problem
   Details (no stack traces, no hang past a timeout), and it recovers **without** restarting the host when Postgres is back.
3. **Race:** the module's own race (Telesales lease, Directory lockout, Office double approve, PingPong concurrent
   first write), with the SQL that proves zero duplicates.
4. **Load:** a fixed small load (e.g. 50 concurrent clients for 60 s on a read and a write endpoint). Record requests,
   errors, p50/p99, host RSS, and `SELECT count(*) FROM pg_stat_activity` per database staying within the pool limit
   (4). The numbers go into `docs/BUDGET.md`, dated, labelled "sandbox, not the VPS".
5. **Restore:** the existing PingPong drill, generalised: back up one module database, change data, restore, old state back.
6. **Isolation:** `office_app` cannot connect to `telesales`, cannot DDL in its own database.
In `platform-all`, run all six with all four modules in one process, which is the real question behind "does it hold
together".

### 10. SHOULD-FIX: proof artifacts must be generated, not written

Each module gets `modules/<X>/TOUR.md`: what it is (and is not), how to run it, then **real transcripts**: CLI
commands with their output, `curl` of one API call, `psql` on its database (`\dt`, `\dp` for grants, a row count),
`ldapsearch` output for Directory, the hold-script output. Generate the transcripts with a script
(`scripts/tour-<x>.sh > modules/<X>/TOUR.out.md`) and stamp them with the commit hash and date, so they are
reproducible and nobody is tempted to tidy an output by hand. A transcript that was edited is worse than none.
Seeded demo data comes only from `plat <x> seed`, and every page shows when data is seeded, so dashboard numbers are
never mistaken for real.
Add a top-level `docs/services/TOUR.md` that answers Dev's literal questions in one page: how each service works, how
to drive it from the CLI, where the web, the API and the database meet, with a diagram, and links to each module's TOUR.

### 11. SHOULD-FIX: screenshots, try the container before giving up, and never fake them

The Playwright npm browser download is blocked, but the `mcr.microsoft.com/playwright` image manifest resolves here
(checked). Try: pull the image whose tag matches the `@playwright/test` version, run it with `--network host`, and
take screenshots of the running app into `docs/screenshots/<branch>/`. If the pull fails, write that down in TOUR.md
in one line and ship without images. Do not substitute mockups, HTML drawings or "what it would look like" images.
The fallback proof of the UI is behaviour, not looks: Vitest + Testing Library tests in jsdom for each page (renders
the empty state, shows a field error from a 400, confirms a destructive action), plus the exact command for Dev to open
it himself (`aspire run`, then the URL). Note that a cloud browser in the chat cannot open `localhost` either.

### 12. NICE-TO-HAVE: drop the parts that only add risk

- **Host Native AOT in the `svc-*` branches** (departure 2): two host build modes, and a claim that rots unless CI
  publishes and runs each native host. The demo does not need it. Keep `IsAotCompatible` on non-Orleans modules (the
  analyzers keep the door open) and keep AOT where it is proven: the CLI and Migrate.
- **Platform sign-in through Directory accounts** in `platform-all`: security-sensitive, PBKDF2 on the login path, and
  not asked for. One cross-module link (Office people from Directory users) already shows modules meeting.
- **The Telesales hourly chart**: three numbers (calls today, connects, conversion) and the callbacks-due list carry
  the panel. If a chart stays, hand-roll 24 SVG bars; no chart library (see finding 2 on lockfiles).
- **Dark theme**: keep the tokens, ship light only.
- **Windows**: Dev may run this on his PC. The README should say Docker Desktop is needed for Postgres, and that
  `dotnet run` works without the C++ toolchain Native AOT needs on Windows.

---

## Recommended cut list (cut from the top when time runs short)

1. Platform sign-in through Directory accounts (`platform-all`).
2. Host Native AOT in the `svc-*` branches.
3. Dark theme.
4. Telesales hourly chart, then the per-agent leaderboard (keep the three numbers and callbacks due).
5. Office Tasks (if not already cut by finding 7).
6. Directory nested groups (go flat).
7. LDAP substring filters and one-level scope.
8. Telesales agents from Directory in `platform-all` (keep Office people as the one cross-module link).
9. The LDAP listener as a whole (join, logon and effective policy over HTTP and CLI still tell the story; say so in TOUR).

**Never cut:** the Telesales lease and its race test, Directory join/logon/effective policy, the "what this is not"
text, PingPong's old-data read-back, the hold scripts, the generated TOUR transcripts, the path guard.

---

## Definition of done per branch

Common to every branch: builds with warnings as errors; all tests green; CI green; README and TOUR committed with
generated transcripts stamped with the commit hash; nothing claimed in a doc that a script did not show.

**`claude/platform-base`** (tagged `platform-base-v1` after the Office pathfinder):
fixture module proves `Migrate --all` creates the database and roles, the app login cannot DDL, `CREATE ROLE` or connect
to another module's database; auth: no key 401, wrong key 401, Bearer works, cookie is HttpOnly + SameSite=Strict and
works; unknown `/api/*` path is a JSON 404, any other path serves `index.html`; web shell builds with a class used only
in a module present in the CSS; `check-module-diff.sh` and the reserved registration slots exist.

**`claude/svc-pingpong`**: every existing proof still green after the move (unit, API, the Postgres role tests, compose
smoke, restore drill); grain types frozen at today's names; a pre-move dump restored and old players read back; web
leaderboard + player page + rally; hold script; TOUR.

**`claude/svc-directory`**: OUs, users, groups, computers through web and CLI; join and logon (simulated, said so);
effective policy with "inherited from", tested over a three-level OU tree; atomic lockout with a race test; LDAP
bind + search answered by `ldapsearch` from a container, transcript committed (or the cut stated); the "not a real AD"
text in README, TOUR and the page header; hold script; path guard passes.

**`claude/svc-office`**: People, Leave (request, approve, decline, double-approve is one decision, who's out this week),
Assets (assign, return, history); web and CLI for each; hold script; path guard passes.

**`claude/svc-telesales`**: campaigns, leads, agents; next lead with a lease; the 20-agent race returns zero
duplicates and an expired lease is reissued; log call moves the status; panel with today's numbers in the office time
zone; "no telephony" stated in the header; hold script; path guard passes.

**`claude/platform-all`**: produced by merges only, with no conflict in the reserved slots (any manual resolution is
listed in the merge commit); all four modules in one host, the web shell's rail shows four; Office people can be
imported from Directory through a port, with neither module referencing the other (architecture test); all six hold
checks run with four modules in one process; `docs/BUDGET.md` records host RSS and Postgres connections for that run.
