# Critic D: frontend, design and CLI experience

Scope: PLAN.md sections 2, 5, 6 and 8, the CLIs in `src/PingPong.Cli` and `spikes/modular-host/src/Platform.Cli`,
measured against fd.md and wig.md. Facts checked locally: ConsoleAppFramework 5.8.1 README and generator
(`~/.nuget/packages/consoleappframework/5.8.1`), WCAG contrast computed for every colour in the plan, Tailwind v4 docs
on source detection, Fontsource page for Schibsted Grotesk (`tnum` present, variable wght 400-900).

Twelve findings, ranked.

---

## Blockers

### 1. Bare imports and Tailwind classes from `modules/*/web` will not resolve as laid out

`src/Platform.Web` owns `node_modules`; `modules/Office/web/Board.tsx` is not under it. Vite resolves a bare import
(`react`, `@tanstack/react-query`) from the importing file's own directory upward, so it walks
`modules/Office/web -> modules/Office -> modules -> repo root` and never sees `src/Platform.Web/node_modules`. Result:
"Failed to resolve import 'react'", or, if some other copy is found, two Reacts and "invalid hook call". TypeScript
does the same walk, so types fail too. Tailwind v4 scans from the working directory and skips `node_modules` and
gitignored paths, so classes used only in `modules/*/web` are missing from the production CSS (the dev server may hide
it), and if the process starts at the repo root it scans C# and Markdown too.

Fix (the elegant one, mirrors `Directory.Packages.props`): **one `package.json` and one lockfile at the repo root**
(the JS equivalent of central package management); `node_modules` at the root resolves for every folder. Module web
folders carry no `package.json`, so adding a module does not touch the lockfile and the `platform-all` merge stays
conflict-free. Then:
- `src/Platform.Web/vite.config.ts`: `root` = that folder, `resolve.alias { '@plat/ui': <path> }`,
  `resolve.dedupe: ['react','react-dom']` as a guard. `server.fs.allow` already covers the repo once the root has the
  `package.json`.
- CSS: `@import "tailwindcss" source(none);` then explicit `@source "../src";` `@source "../ui";`
  `@source "../../../modules/*/web";`. Deterministic, no accidental scan of `docs/`.
- `tsconfig.json` in Platform.Web: `include` both trees, one `paths` entry for `@plat/ui`, `moduleResolution: bundler`.
(npm workspaces with a package per module also works, but every branch then edits the lockfile.)

### 2. The colour plan fails the plan's own accessibility floor

Contrast (WCAG 2.x), computed:

| Colour | on paper #F3F5F7 | white text on it | on a dark surface (#151E2E) |
|---|---|---|---|
| Directory #0B7A75 | 4.74 ok | 5.18 ok | **3.23 fail** |
| Office #B7791F | **3.33 fail** | **3.64 fail** | 4.59 |
| Telesales #C2255C | 5.18 ok | 5.66 ok | **2.95 fail** |
| PingPong #E8590C | **3.28 fail** | **3.58 fail** | 4.67 |
| line #D5DBE3 | 1.27 | | |

- Brass and orange cannot be text, links or filled buttons with white labels in light mode; teal and raspberry cannot
  be text in dark mode. "Dark theme from the same tokens" does not work: each accent needs a separate light and dark
  value.
- `#D5DBE3` is fine for table rules but fails WCAG 1.4.11 (3:1) as an **input border**; inputs need their own darker
  edge colour.
- **The module colours collide with status colours.** Teal reads as success, brass and orange as warning, raspberry
  as danger. A raspberry "Won" badge in Telesales or an orange PingPong button next to a warning can't be read by
  colour.
  Rule: module colours mark only that module's jack and the top line; they never go on buttons, badges or status.
  Primary buttons are ink. Status always has a word and an icon; red is the only status colour.

---

## Should-fix

### 3. The brief asks to *see how it works*; nothing in section 8 shows that
Dev wants to see "how each works, if I can control with cli, how things are like web and db". The design's one bold
element should do that job, not decorate. Add a **Wiring strip** on every page, opened from a button or a shortcut
(`` ` ``): the `plat` command that does what this view shows (with its current filters), the HTTP call
(`GET /api/office/leave?status=pending`) and the tables it reads or writes. After an action it updates to show the
command for that action. Each route declares `wiring: (state) => {cli, http, tables}`. A test parses `plat --help`
output so a command shown in the UI can't drift from the real CLI. This shows Dev the architecture in the product
itself, and it is specific to this brief, which fd.md asks for.

### 4. The concept is generic as specified: slate defaults and a decorative rail
- `#F3F5F7 / #0E1726 / #D5DBE3` are Tailwind's slate-100 / slate-900 / slate-300 in all but name: the most default
  admin palette there is. A colour-per-workspace icon rail plus an accent bar on top is Slack's or Discord's chrome.
- Make the switchboard *functional*. On a real switchboard a lamp lights when a line is waiting. So each jack is
  unlit (an outline) until its module has something waiting for you, and then it fills with the module colour and
  shows a count: locked accounts in Directory, pending leave or overdue tasks in Office, callbacks due in Telesales,
  a rally running in PingPong. That gives "state at a glance", the primary job, and it is the only place module colour
  appears. Each module's web export provides `signal()`, a query to its own existing endpoint, so the kernel is
  unchanged. The one motion moment: a lamp lighting (opacity and scale, off under `prefers-reduced-motion`).
- Drop **Source Serif 4**. A back office has almost no long text, so it is a third voice and a second font download
  for a handful of policy descriptions. Keep Schibsted Grotesk (a good, uncommon choice; it has `tnum`). Use the system
  monospace stack only for literal identifiers: DNs, sAMAccountName, LDAP filters and Wiring-strip commands. Those are
  code, so this is not fd.md's "mono for data labels" tell.
- In `platform-all`, draw the section-7 ports as patch cords: "People patched from Directory" on Office's people
  page. That makes the cross-module wiring visible (nice to have).

### 5. Composition: `import.meta.glob` contradicts the plan's own rule, and the UI kit needs a boundary
Section 2 says "one explicit registration line, nothing discovered". The host and CLI are explicit, but the web uses
a glob. A glob returns a loosely typed record, so route types and the module contract are lost. Use
`src/Platform.Web/src/modules.ts` with one `import directory from '@modules/directory'` line per module, the
same one-line merge conflict as the host and CLI. Each module exports one typed object:
`WebModule = { name, title, accent, routes /* lazy */, signal?, wiring }`. Each module is then a lazy chunk, and the
Network tab shows `directory-*.js` loading only when you open Directory, which demonstrates the module boundary.

UI kit without a "Common" dumping ground: `src/Platform.Web/ui` (alias `@plat/ui`) with **one `index.ts` that
is the whole public API**. Deep imports are banned (an ESLint `no-restricted-imports` rule), and one module may not
import another module's web folder (the same lint rule, mirroring the C# architecture tests). A component is
promoted into the kit only when two modules need it **and** its name contains no domain word. Starting kit: `Button`,
`Field` (label, hint, inline error), `DataTable` (sortable, tabular figures, empty state), `Badge`, `Stat`,
`EmptyState`, `ConfirmDialog` (native `<dialog>`), `PageHeader`, `FilterBar`, `useSearchState`, the `api` client
(fetch, Problem Details to field errors, 401 handling), `fmt` (`Intl` wrappers), `BarChart` (about 40 lines of SVG).
The kit must not import from the shell. The shell imports the modules and the kit, and the modules import only the
kit. That keeps the graph acyclic.

### 6. Right-size the dependencies
Keep: `react`, `react-dom`, `react-router` v7 in **data mode** (`createBrowserRouter`, `lazy` routes), not framework
mode, which brings its own build and SSR conventions that fight the module registry; `@tanstack/react-query`
(PingPong's 2 s poll is just `refetchInterval`, it pauses when the tab is hidden, and invalidation after mutations);
`lucide-react` with named imports (tree-shaken, about 15 icons); `@fontsource-variable/schibsted-grotesk` (one woff2,
latin subset, preloaded).
Avoid: a chart library (one hourly bar chart and a few sparklines; Recharts adds ~100 KB and a generic look), shadcn
or any component kit (it *is* fd.md's SaaS-card tell), date-fns/dayjs (`Intl`), axios, zod and react-hook-form on
the client (the server validates and Problem Details carries the field errors), Redux/Zustand (server state lives in
Query, UI state in the URL), framer-motion (one motion moment, done in CSS). Budget: under ~150 KB gzip for the
first load, enforced in CI by checking the size of the build output.

### 7. URL state, and *who* the Telesales agent is
- All view state lives in the URL, as wig.md asks: filters, tabs, sort and page in the query string (a
  `useSearchState(key, parse)` hook in the kit, `replace` while typing, `push` on commit); detail views are routes
  (`/directory/users/alice`, `/office/leave?status=pending`), not modal-only state.
- **Gap:** auth is one operator key, so the panel has no agent identity, yet "next lead" is per agent. Add an
  "Acting as" agent picker held in the URL (`/telesales?agent=sam`) and `--agent` in the CLI. Two browser windows
  side by side as two agents, each handed a different lead, *is* the SKIP LOCKED demo.
- Reloading in the middle of a call must restore the claimed lead from the server (`GET .../agents/sam/current`), not
  from client state. Otherwise a refresh strands a claimed lead.
- The agent panel is used all day, so it is keyboard-first: `N` next lead, `D` dial or hang up, `1`-`5` outcome,
  `Enter` save, shown with `aria-keyshortcuts` and a visible key hint. The task board needs a "Move to" control on
  each card; drag and drop is optional and never the only way.

### 8. Web sign-in: the details that break it
- ASP.NET cookie auth by default answers an unauthenticated API call with a **302 to `/Account/Login`**. `fetch`
  follows it, the SPA fallback returns `index.html` with 200, and the client fails parsing HTML as JSON. Override
  `OnRedirectToLogin` and `OnRedirectToAccessDenied` to return 401/403 for `/api/*`. The kit's `api` client
  redirects once to `/sign-in?next=<path>`.
- The sign-in form is a password field labelled "Operator key", `autocomplete="current-password"` with a hidden
  `username=operator`, so password managers store it. Add a Sign out item at the foot of the rail. In `platform-all`
  the same form takes a directory user and password, so design it with both fields now and hide the username until
  that branch.
- Cookie: HttpOnly, SameSite=Strict, Secure outside development, sliding expiry. As a second CSRF guard, accept
  cookie-authenticated mutations only with `Content-Type: application/json` (or check `Sec-Fetch-Site`).
- Under Aspire the Vite proxy makes `/api` same-origin, so the cookie works in dev unchanged. Say so in the plan so
  no one adds CORS.

### 9. CLI verb tree and global options (CAF 5.8.1 supports both; verified in its README)
- Multi-word prefixes are supported: README "Nested command": `app.Add<MyCommands>("foo")` with paths separated by
  spaces, so `app.Add<UserCommands>("directory users")` works, and aliases via `|` (`"directory|dir"`). Use
  `plat <module> <noun> <verb>`:
  `plat directory users list --ou Staff`, `plat directory users unlock alice`, `plat directory policies effective --computer PC-042`,
  `plat office leave approve 42`, `plat office tasks move 17 doing`, `plat telesales next --agent sam`,
  `plat telesales log 812 --outcome won --duration 3m`, `plat pingpong rally alice -n 50`.
  Add one top-level `plat status`: URL, signed in or not, each module's health, database reachability and version. It
  is the "does it hold" command Dev will run first.
- `ConfigureGlobalOptions` (README "GlobalOptions") gives `--json` and `--url` on every command without repeating
  parameters. Check experimentally where CAF accepts them (before or after the command path) and document it.
- Environment: one prefix that matches the binary, **`PLAT_URL`** and **`PLAT_KEY`** (the spike uses `PLAT_API_URL`,
  PingPong uses `PINGPONG_API_URL`/`PINGPONG_ADMIN_KEY`, and the plan says `PLATFORM_API_KEY`; pick one).
- Secrets never as arguments, because they end up in shell history and `ps`. `logon` and `set-password` read
  `--password-stdin` or prompt with no echo. `computers join` prints the one-time machine secret once, on stdout only.
- Option: `[RegisterCommands("directory users")]` on the module's class removes the Program.cs line entirely (it is
  generated at compile time, not reflection). Either keep explicit lines everywhere (host, CLI, `modules.ts`) or
  discover at compile time everywhere. Don't mix. I recommend explicit everywhere.

### 10. CLI output contract: stdout is polluted today; define exit codes
- **Verified in the 5.8.1 generator:** `ConsoleApp.LogError` defaults to `Log`, which is `Console.WriteLine`, so
  **errors go to stdout**, and an unhandled exception prints `ex.ToString()` (a stack trace). PingPong's
  `ApiErrorFilter` and its "has not played yet" path both write to stdout today. With `--json | jq` that corrupts the
  pipe. Set `ConsoleApp.LogError = m => Console.Error.WriteLine(m)` in `Program.cs`, and keep **one** shared
  `ApiErrorFilter` in Platform.Cli. Today the spike's Office command does its own `Console.Error` handling, a third
  style.
- `--json`: copy the API response body to stdout unchanged. It is AOT-safe (no reflection serializer), exactly the
  API contract, and needs no second set of DTO formatters. Tables: one shared `TableWriter` in Platform.Cli (header,
  right-aligned numbers, truncation to terminal width), with no colour when `NO_COLOR` is set or output is
  redirected. This replaces the `PadRight` code each module copies.
- Exit codes, mapped once in the filter from HTTP status: `0` ok, `1` error (network, 5xx, bad arguments: CAF uses 1
  for parse failures), `2` not found (keeps PingPong's precedent), `3` rejected (400/409 validation or conflict, field
  errors printed one per line), `4` not signed in or not allowed (401/403), `130` cancelled (built into CAF). Document
  them in the CLI README.

### 11. Keep the web on the compiler too: generate TS types from the API
ARCHITECTURE says "inside the repo the compiler is the versioning tool". That holds for C# callers but stops at
`fetch`. Expose `Microsoft.AspNetCore.OpenApi` per module (`/openapi/<module>.json`, dev only) and generate
`modules/<X>/web/api.gen.ts` with `openapi-typescript` (types only, no runtime). Commit the output; CI regenerates and
fails on a diff. Rename a DTO field and the web build breaks, as the CLI build already does. If build-time generation
is awkward for the Orleans host, generate from a test that boots the host in memory.

---

## Nice-to-have

### 12. Screenshots that will convince Dev, with seed data you can reproduce
Seed through the CLI (`plat <module> seed`, or a `--seed` flag on Migrate) with believable names under
`corp.example`, so the screenshots can be reproduced and double as an end-to-end test. Each screenshot shows the web
view **next to a terminal doing the same thing**:
1. The rail with three lamps lit (2 locked accounts, 3 leave requests, 5 callbacks due), light theme, with the
   Aspire dashboard behind it showing all resources green.
2. Directory: OU tree, a user's detail page with the effective policy table ("inherited from Workstations"), and a
   terminal with `ldapsearch` and `plat directory logon` returning the same groups.
3. Telesales mid-call: running timer, lead card, outcome keys, hourly chart; and a second window as another agent
   holding a different lead.
4. Office: task board plus the "who's out this week" strip, Wiring strip open showing `plat office leave approve 42`,
   the HTTP call and `office.leave_requests`.
5. PingPong leaderboard reordering during `plat pingpong rally alice -n 500`.
6. One dark-theme shot, one at 390 px wide (the rail becomes a bottom bar), one inline validation error, one empty
   state.
7. `plat status` and `plat directory users list --json | jq '.[0]'` in a terminal.

---

## Revised design tokens

Concept kept (switchboard), made literal: telephone-exchange enamel instead of slate, ink for every action, and
module colour **only** on a lit lamp or jack (contrast ratios computed).

| Token | Light | Dark | Use | Contrast |
|---|---|---|---|---|
| Exchange (page) | `#ECEEE9` | `#121614` | background: cool grey-green equipment enamel, not slate, not cream | |
| Card | `#F8F9F6` | `#1A201C` | tables, raised surfaces | |
| Ink | `#161C18` | `#E6EAE4` | text; **primary buttons** (ink fill, page-colour label) | 14.8 / 15.0 |
| Muted | `#4F5A52` | `#A3ADA5` | secondary text | 6.2 / 7.9 |
| Edge | `#707A72` | `#7D877F` | input and control borders (rules stay `#CDD3CB`, decorative only) | 3.8 / 4.9 (needs 3:1) |
| Danger | `#B42318` | `#FF8A7A` | the only status colour, always with an icon and a word | 5.6 / 8.0 |

Module lamps (lit jack fill + top line; text-safe both ways, labels on the lamp in white / night ink):
Directory `#0A6B66` / `#4CC2B8` (5.4 / 8.4), Office `#85570A` / `#E2A84C` (5.3 / 8.6),
Telesales `#AD1F4D` / `#F27BA1` (5.8 / 7.1), PingPong `#B2440A` / `#F7955C` (4.8 / 8.2).
Telesales is close in hue to Danger; acceptable only because module colour never appears on status.

Type, one family:
- **Schibsted Grotesk Variable** (self-hosted, latin subset). Display 700 at 48-56 px with slightly tight tracking,
  for the dialer timer and the one KPI per page. Page title 600 at 28. Section 600 at 20. Body 400 at 16 (line-height
  1.5). UI and table text 400/500 at 14 (line-height 1.45). Caption 13. `font-variant-numeric: tabular-nums` on every
  number column, stat and timer.
- **System monospace stack** (`ui-monospace, "Cascadia Code", "SF Mono", Menlo, monospace`), zero bytes, only for
  literal identifiers and commands (DNs, LDAP filters, sAMAccountName, the Wiring strip).
- Sentence case throughout (fd.md; wig.md's Title Case advice conflicts with it, so pick one), no all-caps labels, `…`
  in loading states, `Intl` for every date and number.
