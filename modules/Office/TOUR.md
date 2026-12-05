# Office tour

A real run on 2026-12-05: Postgres 18.6 in Docker, `Platform.Migrate`, the host in `Production`, and `plat` both
through the host and straight against Postgres. Every block below is a command and its exact output (exit codes
other than 0 are shown as `(exit N)`). The operator key and the database secret are not printed.

## 0. Setup

```console
$ docker run -d --name pg-office -e POSTGRES_PASSWORD=adminpw -p 127.0.0.1:55433:5432 postgres:18.6
$ export PLATFORM_DB_SECRET=<16+ characters>
$ dotnet run --project src/Platform.Migrate -c Release -- "Host=127.0.0.1;Port=55433;Username=postgres;Password=adminpw"
(platform and pingpong lines left out; the office lines are as printed)
migrate: created database office
migrate: office: applied 0001_people_leave_assets.sql in 12 ms
migrate: office: 1 applied, 0 already up to date
migrate: done, 3 databases, 1 files applied
$ dotnet run --project src/Platform.Migrate -c Release -- "Host=127.0.0.1;Port=55433;Username=postgres;Password=adminpw"
migrate: 3 databases: platform (2 files), pingpong (3 files), office (1 files)
migrate: platform: 0 applied, 2 already up to date
migrate: pingpong: 0 applied, 3 already up to date
migrate: office: 0 applied, 1 already up to date
migrate: done, 3 databases, 0 files applied
```

The host, in `Production`, with its own Orleans ports (the ping pong silo shares the process):

```console
$ ConnectionStrings__platform-server="Host=127.0.0.1;Port=55433" ASPNETCORE_ENVIRONMENT=Production \
  Platform__ApiKey=<operator key> ASPNETCORE_URLS=http://127.0.0.1:5201 \
  Platform__Orleans__SiloPort=21113 Platform__Orleans__GatewayPort=40002 \
  dotnet run --no-launch-profile --project src/Platform.Host -c Release
Database platform: connected as least-privilege role platform_app
Database pingpong: connected as least-privilege role pingpong_app
Database office: connected as least-privilege role office_app
Now listening on: http://127.0.0.1:5201
Hosting environment: Production
```

The host log is shortened to the messages. In `Production` the host refuses a privileged database login; here each
database is reached as its own `_app` role. `plat` below is `src/Platform.Cli/bin/Release/net10.0/plat`; section 4 uses the AOT build
(`dotnet publish src/Platform.Cli -c Release -r linux-x64 -o /tmp/plat-office`, 0 warnings).

## 1. Through the host (PLAT_URL=http://127.0.0.1:5201, PLAT_KEY=<operator key>)

```console
$ plat status
platform     http://127.0.0.1:5201/
you          operator (break-glass key: you see every module)
environment  Production

  ● pingpong
  ● office
```

```console
$ plat office people add ada --name 'Ada Lovelace' --team engineering --email ada@example.org
account  ada
name     Ada Lovelace
team     engineering
email    ada@example.org
added    2026-12-05 11:43
```

```console
$ plat office people add grace --name 'Grace Hopper' --team engineering --email grace@example.org
account  grace
name     Grace Hopper
team     engineering
email    grace@example.org
added    2026-12-05 11:43
```

```console
$ plat office people add alan --name 'Alan Turing' --team engineering --email alan@example.org
account  alan
name     Alan Turing
team     engineering
email    alan@example.org
added    2026-12-05 11:43
```

```console
$ plat office people add ada --name 'Ada Again' --team engineering --email ada@example.org
error: account: The account ada already has a person.
(exit 3)
```

```console
$ plat office people add 'bad name' --name '' --team ops --email not-an-email
error: account: Account names are 1 to 64 characters: letters, digits, '-', '_' or '.'.
error: displayName: Give 1 to 100 characters.
error: email: An email address is one '@' between a name and a domain with a dot, at most 254 characters, no spaces.
(exit 3)
```

```console
$ plat office people change alan --team research
account  alan
name     Alan Turing
team     research
email    alan@example.org
added    2026-12-05 11:43
```

```console
$ plat office people list
account  name          team         email
ada      Ada Lovelace  engineering  ada@example.org
grace    Grace Hopper  engineering  grace@example.org
alan     Alan Turing   research     alan@example.org
```

```console
$ plat office people list --team research --json
{"items":[{"id":"01a24604-3686-7664-bec2-a055e0dd6ac8","account":"alan","displayName":"Alan Turing","team":"research","email":"alan@example.org","createdAt":"2026-12-05T11:43:30.950479+00:00"}]}
```

Ada's request was made with `plat office leave request ada --from 2026-12-07 --to 2026-12-09 --kind holiday --note 'Winter break' --json` and has id 01a24604-39f6-75c4-b06b-d9e76c045d98.

```console
$ plat office leave request grace --from 2026-12-10 --to 2026-12-14 --kind sick
id          01a24604-3a98-71a9-b5eb-f7f63badbe81
account     grace
days        2026-12-10 to 2026-12-14
kind        sick
note        
status      pending
decided by  
decided     
```

```console
$ plat office leave request alan --from 2026-12-01 --to 2026-12-04 --kind other
id          01a24604-3bcd-74ae-8a52-8b4ab3a126d8
account     alan
days        2026-12-01 to 2026-12-04
kind        other
note        
status      pending
decided by  
decided     
```

```console
$ plat office leave request ada --from 2026-12-09 --to 2026-12-08 --kind nap
error: to: Leave ends on or after the day it starts.
error: kind: Leave kind is holiday, sick or other.
(exit 3)
```

```console
$ plat office leave list --status pending
id                                    account  from        to          kind     status
01a24604-39f6-75c4-b06b-d9e76c045d98  ada      2026-12-07  2026-12-09  holiday  pending
01a24604-3a98-71a9-b5eb-f7f63badbe81  grace    2026-12-10  2026-12-14  sick     pending
01a24604-3bcd-74ae-8a52-8b4ab3a126d8  alan     2026-12-01  2026-12-04  other    pending
```

```console
$ plat office leave approve 01a24604-39f6-75c4-b06b-d9e76c045d98
id          01a24604-39f6-75c4-b06b-d9e76c045d98
account     ada
days        2026-12-07 to 2026-12-09
kind        holiday
note        Winter break
status      approved
decided by  operator
decided     2026-12-05 11:43
```

```console
$ plat office leave approve 01a24604-39f6-75c4-b06b-d9e76c045d98
error: id: Leave request 01a24604-39f6-75c4-b06b-d9e76c045d98 is already approved; a decision is final.
(exit 3)
```

```console
$ plat office leave decline 01a24604-39f6-75c4-b06b-d9e76c045d98
error: id: Leave request 01a24604-39f6-75c4-b06b-d9e76c045d98 is already approved; a decision is final.
(exit 3)
```

```console
$ plat office leave approve 01a24604-3a98-71a9-b5eb-f7f63badbe81
id          01a24604-3a98-71a9-b5eb-f7f63badbe81
account     grace
days        2026-12-10 to 2026-12-14
kind        sick
note        
status      approved
decided by  operator
decided     2026-12-05 11:43
```

```console
$ plat office leave approve 01a24604-3bcd-74ae-8a52-8b4ab3a126d8
id          01a24604-3bcd-74ae-8a52-8b4ab3a126d8
account     alan
days        2026-12-01 to 2026-12-04
kind        other
note        
status      approved
decided by  operator
decided     2026-12-05 11:43
```

```console
$ plat office leave get 01a24604-39f6-75c4-b06b-d9e76c045d98
id          01a24604-39f6-75c4-b06b-d9e76c045d98
account     ada
days        2026-12-07 to 2026-12-09
kind        holiday
note        Winter break
status      approved
decided by  operator
decided     2026-12-05 11:43
```

```console
$ plat office leave approve 01930000-0000-7000-8000-000000000000
error: id: No leave request 01930000-0000-7000-8000-000000000000.
(exit 2)
```

```console
$ plat office leave out --week 2026-12-08
week of 2026-12-07 to 2026-12-13
    account  name          from        to          kind
AL  ada      Ada Lovelace  2026-12-07  2026-12-09  holiday
GH  grace    Grace Hopper  2026-12-10  2026-12-14  sick
```

```console
$ plat office leave out --week 2026-12-08 --json
{"week":"2026-12-07","until":"2026-12-13","people":[{"account":"ada","displayName":"Ada Lovelace","initials":"AL","from":"2026-12-07","to":"2026-12-09","kind":"holiday"},{"account":"grace","displayName":"Grace Hopper","initials":"GH","from":"2026-12-10","to":"2026-12-14","kind":"sick"}]}
```

```console
$ plat office assets add LT-001 --kind laptop
tag     LT-001
kind    laptop
holder  -
since   
added   2026-12-05 11:43
```

```console
$ plat office assets add PH-001 --kind phone
tag     PH-001
kind    phone
holder  -
since   
added   2026-12-05 11:43
```

```console
$ plat office assets add LT-001 --kind laptop
error: tag: The tag LT-001 is already in use.
(exit 3)
```

```console
$ plat office assets assign LT-001 ada
tag     LT-001
kind    laptop
holder  ada
since   2026-12-05 11:43
added   2026-12-05 11:43
```

```console
$ plat office assets assign LT-001 grace
error: tag: Asset LT-001 is already assigned to ada; return it first.
(exit 3)
```

```console
$ plat office assets return LT-001
tag     LT-001
kind    laptop
holder  -
since   
added   2026-12-05 11:43
```

```console
$ plat office assets return LT-001
error: tag: Asset LT-001 is not assigned to anyone.
(exit 3)
```

```console
$ plat office assets assign LT-001 grace
tag     LT-001
kind    laptop
holder  grace
since   2026-12-05 11:43
added   2026-12-05 11:43
```

```console
$ plat office assets assign PH-001 nobody
error: account: No person with the account nobody.
(exit 2)
```

```console
$ plat office assets list
tag     kind    holder  since
LT-001  laptop  grace   2026-12-05 11:43
PH-001  phone   -
```

```console
$ plat office assets history LT-001
account  assigned          returned
ada      2026-12-05 11:43  2026-12-05 11:43
grace    2026-12-05 11:43
```

```console
$ plat office assets get NOPE
error: tag: No asset tagged NOPE.
(exit 2)
```

The web strip's A2UI payload, straight from the host:

```console
$ curl -s -H "Authorization: Bearer $PLAT_KEY" 'http://127.0.0.1:5201/api/office/agent/out-this-week?week=2026-12-08' | python3 -c 'import json,sys; [print(json.dumps(m)) for m in json.load(sys.stdin)]'
{"version": "1.0", "createSurface": {"surfaceId": "out-this-week", "catalogId": "https://a2ui.org/specification/v1_0/catalogs/basic/catalog.json"}}
{"version": "1.0", "updateComponents": {"surfaceId": "out-this-week", "components": [{"id": "root", "component": "Card", "child": "week"}, {"id": "week", "component": "Column", "children": ["title", "span", "rows"]}, {"id": "title", "component": "Text", "text": "Out this week", "variant": "h3"}, {"id": "span", "component": "Row", "children": ["from", "until"], "justify": "start"}, {"id": "from", "component": "Text", "text": {"@path": "/week"}, "variant": "caption"}, {"id": "until", "component": "Text", "text": {"@path": "/until"}, "variant": "caption"}, {"id": "rows", "component": "List", "children": {"path": "/people", "componentId": "row"}}, {"id": "row", "component": "Row", "children": ["initials", "name", "days", "kind"], "justify": "spaceBetween"}, {"id": "initials", "component": "Text", "text": {"@path": "initials"}, "variant": "h5"}, {"id": "name", "component": "Text", "text": {"@path": "displayName"}}, {"id": "days", "component": "Row", "children": ["first", "last"]}, {"id": "first", "component": "Text", "text": {"@path": "from"}, "variant": "caption"}, {"id": "last", "component": "Text", "text": {"@path": "to"}, "variant": "caption"}, {"id": "kind", "component": "Text", "text": {"@path": "kind"}, "variant": "caption"}]}}
{"version": "1.0", "updateDataModel": {"surfaceId": "out-this-week", "path": "/", "value": {"week": "2026-12-07", "until": "2026-12-13", "people": [{"account": "ada", "displayName": "Ada Lovelace", "initials": "AL", "from": "2026-12-07", "to": "2026-12-09", "kind": "holiday"}, {"account": "grace", "displayName": "Grace Hopper", "initials": "GH", "from": "2026-12-10", "to": "2026-12-14", "kind": "sick"}]}}}
```

A problem document for a bad request:

```console
$ curl -s -H "Authorization: Bearer $PLAT_KEY" -H 'Content-Type: application/json' -d '{"tag":"bad tag","kind":"tablet"}' http://127.0.0.1:5201/api/office/assets | python3 -m json.tool
{
    "type": "https://plat.local/problems/name",
    "title": "Asset tags are 1 to 32 characters: letters, digits, '-', '_' or '.'.",
    "status": 400,
    "errors": {
        "tag": [
            "Asset tags are 1 to 32 characters: letters, digits, '-', '_' or '.'."
        ],
        "kind": [
            "Asset kind is laptop or phone."
        ]
    },
    "codes": {
        "tag": [
            "name"
        ],
        "kind": [
            "kind"
        ]
    },
    "traceId": "00-e9012dab85627453f73a8cd98c9452d9-325f3540b7f9cd2d-03"
}
```

```console
$ curl -s -o /dev/null -w '%{http_code}\n' http://127.0.0.1:5201/api/office/people
401
```

## 2. Straight to Postgres, no host (PLAT_URL=postgres://127.0.0.1:55433, PLATFORM_DB_SECRET set)

```console
$ plat status
platform  postgres://127.0.0.1:55433/
binding   local: every module runs inside plat, as operator
```

```console
$ plat office people list
account  name          team         email
ada      Ada Lovelace  engineering  ada@example.org
grace    Grace Hopper  engineering  grace@example.org
alan     Alan Turing   research     alan@example.org
```

```console
$ plat office leave out --week 2026-12-08
week of 2026-12-07 to 2026-12-13
    account  name          from        to          kind
AL  ada      Ada Lovelace  2026-12-07  2026-12-09  holiday
GH  grace    Grace Hopper  2026-12-10  2026-12-14  sick
```

```console
$ plat office assets add PH-002 --kind phone
tag     PH-002
kind    phone
holder  -
since   
added   2026-12-05 11:43
```

```console
$ plat office assets assign PH-002 alan
tag     PH-002
kind    phone
holder  alan
since   2026-12-05 11:43
added   2026-12-05 11:43
```

```console
$ plat office assets assign PH-002 ada
error: tag: Asset PH-002 is already assigned to alan; return it first.
(exit 3)
```

```console
$ plat office leave request alan --from 2026-12-11 --to 2026-12-11 --kind other --note 'Dentist'
id          01a24604-4fe5-759c-9c12-541a725c0a2a
account     alan
days        2026-12-11 to 2026-12-11
kind        other
note        Dentist
status      pending
decided by  
decided     
```

```console
$ plat office leave approve 01a24604-4fe5-759c-9c12-541a725c0a2a
id          01a24604-4fe5-759c-9c12-541a725c0a2a
account     alan
days        2026-12-11 to 2026-12-11
kind        other
note        Dentist
status      approved
decided by  operator
decided     2026-12-05 11:43
```

```console
$ plat office leave out --week 2026-12-08
week of 2026-12-07 to 2026-12-13
    account  name          from        to          kind
AL  ada      Ada Lovelace  2026-12-07  2026-12-09  holiday
GH  grace    Grace Hopper  2026-12-10  2026-12-14  sick
AT  alan     Alan Turing   2026-12-11  2026-12-11  other
```

```console
$ plat office assets list
tag     kind    holder  since
LT-001  laptop  grace   2026-12-05 11:43
PH-001  phone   -
PH-002  phone   alan    2026-12-05 11:43
```

## 3. Back through the host: the local writes are there

```console
$ plat office assets get PH-002
tag     PH-002
kind    phone
holder  alan
since   2026-12-05 11:43
added   2026-12-05 11:43
```

```console
$ plat office leave out --week 2026-12-08
week of 2026-12-07 to 2026-12-13
    account  name          from        to          kind
AL  ada      Ada Lovelace  2026-12-07  2026-12-09  holiday
GH  grace    Grace Hopper  2026-12-10  2026-12-14  sick
AT  alan     Alan Turing   2026-12-11  2026-12-11  other
```

```console
$ plat office assets history PH-002 --json
{"tag":"PH-002","assignments":[{"id":"01a24604-4dcb-7d64-899e-ebaba369f899","tag":"PH-002","account":"alan","assignedAt":"2026-12-05T11:43:36.907953+00:00","returnedAt":null}]}
```

## 4. The same operations as MCP tools: the AOT-published plat, local binding, stdio

Requests sent on stdin: initialize, notifications/initialized, tools/list, tools/call office_out_this_week {week: 2026-12-08}, tools/call office_leave_approve on Ada's request (already decided).

```console
$ bash /tmp/office-tour/mcp-in.sh | /tmp/plat-office/plat mcp 2>/dev/null | python3 /tmp/office-tour/mcp-out.py
office_people          readOnly=True  destructive=False idempotent=True  openWorld=False 
office_person          readOnly=True  destructive=False idempotent=True  openWorld=False 
office_person_add      readOnly=False destructive=False idempotent=False openWorld=False office.admin
office_person_change   readOnly=False destructive=False idempotent=True  openWorld=False office.admin
office_leave_request   readOnly=False destructive=False idempotent=False openWorld=False 
office_leave_approve   readOnly=False destructive=False idempotent=False openWorld=False office.approver
office_leave_decline   readOnly=False destructive=False idempotent=False openWorld=False office.approver
office_leave           readOnly=True  destructive=False idempotent=True  openWorld=False 
office_leave_list      readOnly=True  destructive=False idempotent=True  openWorld=False 
office_out_this_week   readOnly=True  destructive=False idempotent=True  openWorld=False 
office_assets          readOnly=True  destructive=False idempotent=True  openWorld=False 
office_asset           readOnly=True  destructive=False idempotent=True  openWorld=False 
office_asset_add       readOnly=False destructive=False idempotent=False openWorld=False office.admin
office_asset_assign    readOnly=False destructive=False idempotent=False openWorld=False office.admin
office_asset_return    readOnly=False destructive=False idempotent=False openWorld=False office.admin
office_asset_history   readOnly=True  destructive=False idempotent=True  openWorld=False 
office_out_this_week _meta.ui.resourceUri = a2ui://office/out-this-week
structuredContent = {"week": "2026-12-07", "until": "2026-12-13", "people": [{"account": "ada", "displayName": "Ada Lovelace", "initials": "AL", "from": "2026-12-07", "to": "2026-12-09", "kind": "holiday"}, {"account": "grace", "displayName": "Grace Hopper", "initials": "GH", "from": "2026-12-10", "to": "2026-12-14", "kind": "sick"}, {"account": "alan", "displayName": "Alan Turing", "initials": "AT", "from": "2026-12-11", "to": "2026-12-11", "kind": "other"}]}
embedded resource = ['a2ui://office/out-this-week/data']
office_leave_approve isError = True {"errors": [{"fault": "Conflict", "field": "id", "code": "decided", "message": "Leave request 01a24604-39f6-75c4-b06b-d9e76c045d98 is already approved; a decision is final."}]}
```

## 5. The tables, read with psql as the admin

```console
$ docker exec pg-office psql -U postgres -d office -c 'SELECT account, display_name, team, email, created_at FROM people ORDER BY created_at, id'
 account | display_name |    team     |       email       |          created_at           
---------+--------------+-------------+-------------------+-------------------------------
 ada     | Ada Lovelace | engineering | ada@example.org   | 2026-12-05 11:43:30.675945+00
 grace   | Grace Hopper | engineering | grace@example.org | 2026-12-05 11:43:30.811122+00
 alan    | Alan Turing  | research    | alan@example.org  | 2026-12-05 11:43:30.950479+00
(3 rows)

```

```console
$ docker exec pg-office psql -U postgres -d office -c 'SELECT account, from_date, to_date, kind, note, status, decided_by FROM leaves ORDER BY created_at, id'
 account | from_date  |  to_date   |  kind   |     note     |  status  | decided_by 
---------+------------+------------+---------+--------------+----------+------------
 ada     | 2026-12-07 | 2026-12-09 | holiday | Winter break | approved | operator
 grace   | 2026-12-10 | 2026-12-14 | sick    |              | approved | operator
 alan    | 2026-12-01 | 2026-12-04 | other   |              | approved | operator
 alan    | 2026-12-11 | 2026-12-11 | other   | Dentist      | approved | operator
(4 rows)

```

```console
$ docker exec pg-office psql -U postgres -d office -c 'SELECT a.tag, a.kind, s.account, s.assigned_at, s.returned_at FROM assets a LEFT JOIN assignments s ON s.asset_id = a.id ORDER BY a.created_at, a.id, s.assigned_at'
  tag   |  kind  | account |          assigned_at          |          returned_at          
--------+--------+---------+-------------------------------+-------------------------------
 LT-001 | laptop | ada     | 2026-12-05 11:43:34.591327+00 | 2026-12-05 11:43:34.890023+00
 LT-001 | laptop | grace   | 2026-12-05 11:43:35.169353+00 | 
 PH-001 | phone  |         |                               | 
 PH-002 | phone  | alan    | 2026-12-05 11:43:36.907953+00 | 
(4 rows)

```

```console
$ docker exec pg-office psql -U postgres -d office -c '\dp'
                                           Access privileges
 Schema |       Name        | Type  |         Access privileges          | Column privileges | Policies 
--------+-------------------+-------+------------------------------------+-------------------+----------
 public | assets            | table | office_owner=arwdDxtm/office_owner+|                   | 
        |                   |       | office_app=arwd/office_owner       |                   | 
 public | assignments       | table | office_owner=arwdDxtm/office_owner+|                   | 
        |                   |       | office_app=arwd/office_owner       |                   | 
 public | leaves            | table | office_owner=arwdDxtm/office_owner+|                   | 
        |                   |       | office_app=arwd/office_owner       |                   | 
 public | people            | table | office_owner=arwdDxtm/office_owner+|                   | 
        |                   |       | office_app=arwd/office_owner       |                   | 
 public | schema_migrations | table | office_owner=arwdDxtm/office_owner+|                   | 
        |                   |       | office_app=r/office_owner          |                   | 
(5 rows)

```

```console
$ docker exec pg-office psql -U postgres -d office -c '\d assignments'
                       Table "public.assignments"
   Column    |           Type           | Collation | Nullable | Default 
-------------+--------------------------+-----------+----------+---------
 id          | uuid                     |           | not null | 
 asset_id    | uuid                     |           | not null | 
 account     | text                     |           | not null | 
 assigned_at | timestamp with time zone |           | not null | 
 returned_at | timestamp with time zone |           |          | 
Indexes:
    "assignments_pkey" PRIMARY KEY, btree (id)
    "assignments_by_account" btree (account)
    "assignments_by_asset" btree (asset_id, assigned_at, id)
    "assignments_one_open_per_asset" UNIQUE, btree (asset_id) WHERE returned_at IS NULL
Check constraints:
    "assignments_check" CHECK (returned_at IS NULL OR returned_at >= assigned_at)
Foreign-key constraints:
    "assignments_account_fkey" FOREIGN KEY (account) REFERENCES people(account)
    "assignments_asset_id_fkey" FOREIGN KEY (asset_id) REFERENCES assets(id)

```

The app login cannot change the schema:

```console
$ docker exec -e PGPASSWORD=$(python3 -c 'import hmac,hashlib,os; print(hmac.new(os.environ["PLATFORM_DB_SECRET"].encode(), b"login:office", hashlib.sha256).hexdigest())') pg-office psql -h 127.0.0.1 -U office_app -d office -c 'DROP TABLE assignments'
ERROR:  must be owner of table assignments
(exit 1)
```

