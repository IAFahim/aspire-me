# Office

People, leave and assets, as simple as possible. One core, four doors (HTTP, `plat`, MCP, web), Postgres underneath.

| Part | What it holds |
|---|---|
| `Office.Core` | Records, `Rules` (validation, never throws), `Can` (roles), decisions (`PersonFile`, `LeaveBook`, `AssetBook`, `Week`), the `Overlap` scan (scalar and `Vector256`), `IOffice`, `IOfficeStore`, `OfficeOps`, `OfficeJson`. BCL and `Platform.Core` only. |
| `Office.Postgres` | `OfficeStore`: plain SQL over an `NpgsqlDataSource`, AOT-safe. |
| `Office.Mcp` | `OfficeTools` (`office_*`) and the A2UI surface `a2ui://office/out-this-week`. |
| `Office.Module` | `OfficeModule`: DI, endpoints under `/api/office`, roles. In Development with no database configured it uses an in-memory store. |
| `cli/` | `plat office people|leave|assets ...`, `OfficeHttp`, `OfficeCli`. |
| `db/migrations` | `0001_people_leave_assets.sql`, run by `Platform.Migrate` as `office_owner`. |
| `tests/Office.Tests` | Reference-model properties, doors agree, endpoints, MCP, Postgres, architecture. |
| `bench/Office.Bench` | Scalar against vector overlap scan; see `bench/RESULTS.md`. |

## What it does

- **People**: account name (the cross-module key; never changes), display name, team, email.
- **Leave**: a person requests leave from one day to another, both included, as holiday, sick or other, with an
  optional note. An approver approves or declines it once; a second decision is 409. "Out this week" lists approved
  leave that touches a Monday-to-Sunday week.
- **Assets**: laptops and phones with a tag; assign to a person, return; full history. Assigning an assigned asset or
  returning a free one is 409.

## Roles

| Role | Allows |
|---|---|
| `office.approver` | approve and decline leave |
| `office.admin` | add and change people and assets, assign and return assets, request leave for someone else |

Anyone signed in may read and may request leave for their own account. The operator holds every role.

## Rules the database keeps too

Unique account and tag; account and tag spelling; trimmed, bounded names; an email shape; leave runs forward and at
most 366 days; a decided request has a decider and a time, a pending one has neither; at most one open assignment
per asset (a partial unique index, so two simultaneous assignments leave one holder). The app login `office_app` may
only read and write rows.

## Doors

HTTP (`/api/office`):

| Method and path | Operation | Role |
|---|---|---|
| `GET /people?team=` | list people | |
| `GET /people/{account}` | one person | |
| `POST /people` `{account, displayName, team, email}` | add (201) | admin |
| `PUT /people/{account}` `{displayName?, team?, email?}` | change; a missing field keeps its value | admin |
| `GET /leave?account=&status=` | list leave | |
| `GET /leave/{id}` | one request | |
| `POST /leave` `{account, from, to, kind, note?}` | request (201) | self, or admin |
| `POST /leave/{id}/approve`, `POST /leave/{id}/decline` | decide once | approver |
| `GET /out-this-week?week=yyyy-mm-dd` | who is out that week | |
| `GET /assets`, `GET /assets/{tag}`, `GET /assets/{tag}/history` | read | |
| `POST /assets` `{tag, kind}` | add (201) | admin |
| `POST /assets/{tag}/assign?account=`, `POST /assets/{tag}/return` | move | admin |
| `GET /agent/out-this-week?week=` | the A2UI payload for the web strip | |

Errors: 400 with `errors` and `codes` by field, 404, 409, 403 (RFC 9457). The CLI exits 3, 2, 3, 4.

`plat`: `plat office people list|get|add|change`, `plat office leave request|list|get|approve|decline|out`,
`plat office assets list|get|add|assign|return|history`, each with `--json`. `PLAT_URL=https://...` talks to the host;
`PLAT_URL=postgres://host:port` with `PLATFORM_DB_SECRET` runs `OfficeOps` over `OfficeStore` with no host, as operator.

MCP: `office_people`, `office_person`, `office_person_add`, `office_person_change`, `office_leave_request`,
`office_leave`, `office_leave_list`, `office_leave_approve`, `office_leave_decline`, `office_out_this_week`,
`office_assets`, `office_asset`, `office_asset_add`, `office_asset_assign`, `office_asset_return`,
`office_asset_history`. Tools that need a role carry `role` in `_meta` and are hidden from callers without it.

Change hints: `office/people/<account>`, `office/leave/<account>`, `office/assets/<tag>` after each write.

## Web pages

`modules/Office/web` is a workspace package (`@plat/office-web`); its `src/manifest.tsx` is found by the shell at build
time. State lives in the URL, so every view can be linked.

| Page | Path | What it does |
|---|---|---|
| People | `/office`, `?team=`, `?change=account` | List with a team filter; add a person and change one (office.admin). Each name links to its page. |
| Person | `/office/people/{account}` | Details, their leave (newest first), the assets they hold. |
| Leave | `/office/leave`, `?status=`, `?week=`, `?a2ui=1` | Ask for leave (your own; admins may pick someone), requests with pending first, approve and decline (office.approver; a 409 shows under its row), who is out that week, and the agent view of `a2ui://office/out-this-week`. |
| Assets | `/office/assets`, `?assign=tag`, `?history=tag` | List, add, assign, return behind a confirm dialog, history per asset. |

The rail's lamp counts pending leave requests (`GET /api/office/leave?status=pending`, refetched on the `leave` topic).
Every page fills the wiring strip with its `plat office ...` commands, HTTP calls and the `office.*` tables. Problems
from the API land beside their fields. Tests: `npm test` (`modules/Office/web/src/*.test.ts*`). Screenshots:
`scripts/screenshots-office.sh` seeds an in-memory host on port 5211 with `plat` and writes
`docs/screenshots/office-*.png`.

## Out this week

The store narrows approved leave to the week with an index; `Week.Out` then decides with the `Overlap` scan, so the
answer is the same whatever the store returns. A walkthrough with real output is in [TOUR.md](TOUR.md).
