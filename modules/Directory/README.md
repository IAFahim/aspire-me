# Directory

The platform's own directory: OUs, users, security groups, computers and a small Group Policy,
shaped like Active Directory so the words and the DNs look familiar (`CN=alice,OU=sales,OU=corp,DC=plat,DC=local`).
It is the platform's identity provider: people sign in with a directory account and password, and
their roles and visible modules come from the groups and policies here.

## What it is not

This is **not a domain controller**. It speaks no Kerberos, no NTLM, no SMB/NETLOGON, no DNS and no
replication. **A Windows PC cannot join it** and Windows cannot log on against it: "join" and "logon"
here are the platform's own HTTP calls, made by an agent or by `plat`. If you need a real Active
Directory domain controller on Linux, use **Samba AD DC**.

## Objects

| object | key | notes |
|---|---|---|
| OU | path, `corp/sales` | a tree under the domain root `""`; the DN is a pure function of the path |
| user | account (sAMAccountName) | immutable, lower case, at most 20 characters; the key other modules use |
| group | name | security groups; members are users or groups; nesting is transitive and cycles are refused |
| computer | name, `PC-042` | joined by an admin, gets a one-time machine secret (only its SHA-256 is stored) |
| policy | name | min password length, screen lock minutes, USB storage, wallpaper (https), `apps` |

Roles: a group grants roles (`pingpong.admin`, `directory.admin`). A user holds every role granted
by every group reached through membership, transitively, matched by group id, never by name.

Effective policy: policies are linked to OUs. For a user or computer, each setting comes from the
nearest OU on its path that sets it (deeper wins; at one OU, the earliest link wins), and the answer
says which policy and OU it came from. The `apps` setting (`*` or a list of modules) decides which
modules the platform shows. The **desk** of a user at a PC is the funnel: installed modules, then
what the computer's policy allows, then what the user's policy allows, each step with its source.

## Security

- Passwords: PBKDF2-SHA256, 600,000 iterations, 16-byte salt, 32-byte hash. Hashing runs outside
  Core, at most two at once, and never while a pooled connection is held.
- Lockout: 5 failures within 15 minutes of the first locks the account for 15 minutes, then it
  expires. The count and the lock are one atomic `UPDATE`.
- Every failed sign-in looks the same: bad password, unknown account (a dummy PBKDF2 runs),
  locked and disabled all give the same 401 body. Failed logons give the same 403.
- Agent tokens and machine secrets are stored only as SHA-256 digests.
- Audit: sign-ins, logons, joins, tokens and every change go to `audit.events`. The app login
  `directory_app` may INSERT and SELECT there and nothing else (tested).
- Writes need `directory.admin` (or the operator key). Reads are open to anyone signed in.
  Agents get read tools only; nothing over MCP changes who someone is or what they may do.
- Membership, grant, OU and policy writes drop the platform's identity cache tag, so a change
  counts on the next request.

## Doors

HTTP, under `/api/directory`:

| route | what |
|---|---|
| `GET /ous`, `POST /ous`, `DELETE /ous?path=` | OUs |
| `GET /users?ou=`, `GET /users/{account}`, `POST /users` | users |
| `PUT /users/{account}/password`, `POST /users/{account}/enable\|disable\|unlock` | user changes |
| `GET /groups`, `GET /groups/{name}`, `POST /groups` | groups |
| `POST /groups/{name}/members`, `DELETE /groups/{name}/members/{kind}/{member}` | membership |
| `POST\|DELETE /groups/{name}/roles/{role}` | role grants |
| `GET /computers`, `GET /computers/{name}`, `POST /computers` (join) | computers |
| `POST /logon` | computer + secret + account + password (anonymous, rate limited) |
| `GET /policies`, `PUT /policies/{name}`, `POST\|DELETE /policies/{name}/links?ou=` | policies |
| `GET /effective/{kind}/{name}` | effective policy with sources |
| `GET /desk/{computer}/{user}` | the desk funnel |
| `GET /agent/desk?computer=&user=` | the desk as A2UI messages |
| `GET /audit?limit=` | audit log (admins) |
| `GET /export` | the whole tree as LDIF |

CLI: `plat directory ous|users|groups|computers|policies ...`, `plat directory desk PC-042 alice`,
`plat directory join PC-042 --ou corp/it`, `plat directory logon PC-042 alice`,
`plat directory export`, `plat directory audit`. Most take `--json`. With
`PLAT_URL=postgres://host:port` and `PLATFORM_DB_SECRET`, `plat` works straight on the database as
operator, with no host.

MCP (read only, all four hints set): `directory_ous`, `directory_users`, `directory_user`,
`directory_groups`, `directory_group`, `directory_computers`, `directory_policies`,
`directory_effective`, `directory_desk` (with the A2UI surface `a2ui://directory/desk`) and
`directory_audit` (only shown to `directory.admin`).

## Web pages

`modules/Directory/web` is the module's part of the switchboard (`@plat/directory-web`, found by the shell's
manifest glob). Every page has the wiring strip with its `plat directory ...` commands, HTTP calls and tables.

| page | what |
|---|---|
| `/directory?ou=corp/sales` | the OU tree; the selected OU's users, computers, groups and linked policies (and those applying from above); add or remove (confirmed) an OU |
| `/directory/users/{account}` | DN, state, direct groups and those reached through nesting, roles, effective user policy with sources; enable, disable (confirmed), unlock, set a password |
| `/directory/groups`, `/directory/groups/{name}` | groups; members with nested groups unfolded, add or remove members, grant or revoke roles |
| `/directory/computers`, `/directory/computers/{name}` | joined PCs, the join form (the machine secret is shown once, with a copy button), last logon, effective computer policy |
| `/directory/policies` | policies with their settings and links; set, link and unlink |
| `/directory/desk?computer=PC-042&user=carol` | the funnel installed, then the PC's apps, then the user's, with each app's policy and OU, why each app shows or not, and the A2UI view of `a2ui://directory/desk` |
| `/directory/audit` | the audit log (admins) |

The lamp counts **locked accounts**: users whose `lockedUntil` is still ahead (disabled ones included), label
"2 accounts locked". API errors land beside their field: a too-short password, a nesting cycle.
`scripts/screenshots-directory.sh` seeds a throwaway Postgres and host with `plat` and writes
`docs/screenshots/directory-*.png`.

## Read-only LDAP

Off unless `Directory:Ldap:Enabled=true` (port `Directory:Ldap:Port`, default 10389). It listens on
loopback only, so it is for tools on the same machine. What it does:

- LDAPv3 simple bind with an account name, `account@plat.local` or the user's DN, checked like any
  sign-in (lockout and audit included). Anonymous binds and empty passwords are refused (49), and
  nothing can be searched before a bind.
- Search with base, one-level and subtree scope; filters `&`, `|`, `!`, equality, presence and
  substrings (case-insensitive); the fixed attribute set that `plat directory export` prints;
  attribute lists, `1.1` and typesOnly; a minimal root DSE at base `""`.
- Limits: 16 KB per message (bigger ones end the connection), filters 8 levels deep (11
  adminLimitExceeded), 16 connections at once, 500 entries (4 sizeLimitExceeded), 5 seconds per
  search (3 timeLimitExceeded).
- Every write, compare or extended operation (StartTLS included) gets 53 unwillingToPerform.
  There is no TLS: keep it on loopback.

It was checked with the test suite's own LDAP client (`tests/Directory.Tests/LdapTests.cs`,
built on System.Formats.Asn1), not with `ldapsearch`.

## Layout

- `Directory.Core`: records, rules, membership, policy merge, lockout, desk, LDIF, LDAP filters and
  scopes. Pure: no clock,
  no randomness, no I/O; time, ids and salts come in as parameters.
- `Directory.Postgres`: the store, PBKDF2 and secrets.
- `Directory.Mcp`: the read tools and the desk surface.
- `Directory.Module`: HTTP endpoints, the identity provider, agent tokens and the LDAP listener.
- `cli`: the `plat directory` commands and the HTTP client.
- `web`: the switchboard pages (see "Web pages").
- `db/migrations`: the schema.

See `TOUR.md` for a recorded run against Postgres in Production.
