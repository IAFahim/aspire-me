# Telesales

Telesales hands out leads to agents and records their calls. A team lead sets up campaigns and leads. An agent asks for the next lead, calls it, and logs the outcome. The day's panel shows how the team is doing.

**There is no telephony.** Nothing in this module places, records or listens to a phone call. "Dial" (`plat telesales calls dial`) is only a timer and an outcome form: it prints the number, you call it yourself on your own phone, you press Enter when you hang up, and it logs the outcome with the measured seconds. Every lead card carries the same notice.

## Concepts

- **Campaign**: a name and an on/off switch. Agents get no leads from a campaign that is off.
- **Lead**: a person's name, an optional company, a phone number, a campaign and a status: `new`, `contacted`, `callback`, `won` or `lost`.
- **Agent**: an account name. There is no separate agent table.
- **Lease**: `next` holds a lead for one agent for 10 minutes. Nobody else gets it while the lease lasts.
- **Call**: an outcome (`no-answer`, `connected`, `callback`, `won`, `lost`), a duration in seconds, notes, and a callback time when the outcome is `callback`.

### Next lead

One SQL statement picks and leases the lead, with `FOR UPDATE SKIP LOCKED`, so two agents asking at the same moment never get the same lead.

- An agent who already holds a live lease gets that lead back. Nobody holds two leads.
- Callbacks that are due come first, earliest first. A callback that is not yet due stays out of the queue.
- After that come leads never called, then the ones called longest ago, then the oldest.
- Only open leads (`new`, `contacted`, `callback`) in active campaigns are handed out.
- The lease time comes from the platform clock (`IClock`). The store compares lease times with the time it is given, never with the database clock.

### Log a call

You can log a call only on a lead you hold. If your lease ran out, or someone else holds the lead, the answer is 409 Conflict (CLI exit 3).

- A `callback` outcome needs a callback time in the future. Any other outcome must not have one.
- The lead's status follows the outcome:

| Outcome | Status after |
|---|---|
| no-answer | contacted |
| connected | contacted |
| callback | callback |
| won | won |
| lost | lost |

Logging a call ends the lease, so the next `next` gives the agent a new lead.

### Panel

The panel for one UTC day shows:

- calls, connects (every call that was not `no-answer`), wins and conversion (wins divided by connects);
- callbacks due that day;
- a row per agent;
- calls per hour, in 24 buckets.

The sums are computed in `Telesales.Core` twice, once with a plain loop (`ScalarSums`) and once with `System.Numerics.Vector` (`SimdSums`). A CsCheck property checks that both always agree. The host uses the SIMD version. `bench/RESULTS.md` has the timings.

## Roles

| Role | Lets you |
|---|---|
| `telesales.agent` | take leads and log calls as yourself |
| `telesales.lead` | manage campaigns and leads, read the audit, and act as another agent |

The operator holds every role. Any signed-in caller can read campaigns, leads, calls and the panel.

### Acting as another agent

A team lead can take a lead, read a card or log a call on behalf of another agent:

- `?agent=<name>` over HTTP,
- `--agent <name>` on the CLI,
- an `agent` argument on the MCP tools.

Only the operator or a holder of `telesales.lead` may do this. Anyone else gets 403 (CLI exit 4). Every use writes an audit row: who acted, as whom, what they did, on which lead, and when. The audit table is append-only; even the module's own app login cannot change or delete its rows.

## Doors

### HTTP, under `/api/telesales`

| Method | Path | What |
|---|---|---|
| GET | `/campaigns` | list campaigns |
| POST | `/campaigns` | add a campaign (`telesales.lead`) |
| GET | `/campaigns/{id}` | one campaign |
| PUT | `/campaigns/{id}` | rename or switch on/off (`telesales.lead`) |
| GET | `/leads?campaign&status&after&limit` | list leads |
| POST | `/leads` | add a lead (`telesales.lead`) |
| GET | `/leads/{id}` | one lead |
| PUT | `/leads/{id}` | edit name, company, phone (`telesales.lead`) |
| POST | `/agent/next?agent&campaign` | take the next lead |
| GET | `/agent/card?agent` | the lead you hold, with its last calls |
| GET | `/agent/lead-card?agent` | the same as an A2UI surface |
| GET | `/calls?lead&agent&day&after&limit` | list calls |
| POST | `/calls?agent` | log a call |
| GET | `/panel?day` | the day's panel |
| GET | `/audit?after&limit` | acting-as audit (`telesales.lead`) |

Errors are 400 (bad input), 404 (not found, or no lead waiting), 409 (name taken, lease lost) and 403 (role missing).

### CLI

```
plat telesales campaigns list|get|add|set
plat telesales leads     list|get|add|edit|next|card
plat telesales calls     list|log|dial
plat telesales panel [--day yyyy-MM-dd]
plat telesales audit
```

Every command takes `--json`, except `dial`, which is interactive. Exit codes: 0 ok, 2 not found, 3 bad input or conflict, 4 forbidden.

With `PLAT_URL=https://...` and `PLAT_KEY`, the CLI talks to a host over HTTP. With `PLAT_URL=postgres://host:port` and `PLATFORM_DB_SECRET`, it opens the `telesales` database directly with the module's app login and acts as the operator. No host is needed.

### MCP

`telesales_campaigns`, `telesales_campaign_add`, `telesales_campaign_set`, `telesales_leads`, `telesales_lead_add`, `telesales_lead_edit`, `telesales_next`, `telesales_lead_card`, `telesales_log_call`, `telesales_calls`, `telesales_panel`, `telesales_audit`.

Tools that need a role are hidden from callers without it. `telesales_lead_card` returns the A2UI surface `a2ui://telesales/lead-card` (v1.0 basic catalog), which is also served as an MCP resource.

### Change hints

Each write calls `IChanges.Changed("telesales", topic, subject)`:

- `campaigns` with the campaign id;
- `leads` with the lead id, for an add, an edit or a lease;
- `calls` with the lead id, exactly once per call logged.

## Web pages

`web/` is a workspace package (`@plat/telesales-web`) that the switchboard finds through its `manifest.tsx`. Every page has the wiring strip (the `plat telesales …` command, the HTTP call and the tables behind it), and its state lives in the URL.

| Page | Path | What |
|---|---|---|
| Agent desk | `/telesales?agent&campaign&a2ui=1` | Next lead, the lead card with its last calls, a call timer kept in the browser, and the outcome form that logs the call. `?agent=` works as another agent (needs `telesales.lead`, audited). "Show agent view" draws `a2ui://telesales/lead-card`. A lost outcome asks first, since the lead leaves the queue for good. |
| Leads | `/telesales/leads?campaign&status&after&edit` | Leads filtered by campaign and status, 25 a page with `after`, add and edit. |
| Campaigns | `/telesales/campaigns?edit` | List, add (optionally paused), pause or start, rename. |
| Panel | `/telesales/panel?day=yyyy-mm-dd` | The day's totals, a row per agent, and calls per hour as an SVG bar chart with the same numbers as a table. Days are UTC. |
| Audit | `/telesales/audit` | The newest 100 acting-as rows, newest first. The API lists oldest first, so the page reads every page of 500 and keeps the tail. |

The lamp counts **callbacks due today**: `callbacksDue` from `GET /api/telesales/panel`, refreshed on the `calls` change hint.

Errors from the API show beside their field (`phone`, `seconds`, `callbackAt`, …); a 409 such as "You do not hold this lead" shows in the lead card with a way to take the next lead. Tests: `web/src/Telesales.test.tsx` and `web/src/LeadCardSurface.test.tsx`, run by `npm test` at the repo root.

`scripts/screenshots-telesales.sh` starts a host against a migrated Postgres, seeds it with `plat telesales …`, and writes `docs/screenshots/telesales-0*-{light,dark}.png`.

## Database

`db/migrations/0001_telesales.sql` creates `campaigns`, `leads`, `calls` and `acting_audit`.

- Keys are UUIDv7 from `IIds`. Times are `timestamptz`.
- Lists are ordered by `(created_at, id)` and paged by keyset.
- Check constraints guard the statuses, outcomes, durations, phone format, the callback time, and that a lease has both a holder and an end.
- A partial index covers only open leads, for the queue.
- `telesales_app` has DML rights only; it cannot change the schema.

## Layout

```
Telesales.Core       records, rules, the status table, lease maths, panel sums (BCL + Platform.Core only)
Telesales.Postgres   TelesalesStore and its SQL
Telesales.Mcp        MCP tools and the lead-card surface
Telesales.Module     DI wiring and HTTP routes
cli                  plat telesales ...
db/migrations        SQL run by Platform.Migrate
tests/Telesales.Tests
bench/Telesales.Bench
```
