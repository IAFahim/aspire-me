# Critic B: security and identity review of docs/services/PLAN.md

Reviewed: `docs/services/PLAN.md` (draft), `docs/ARCHITECTURE.md`, `src/PingPong.Host/OpsEndpoints.cs`,
`SiloSetup.cs` (StartupGuard), `src/PingPong.Migrate/Program.cs`, `src/PingPong.AppHost/AppHost.cs`,
`deploy/compose/docker-compose.yaml`, `src/PingPong.Cli/CliSettings.cs`.

Threat model used: one owner; host on a home PC or a 1 GB / 1 vCPU VPS; Caddy terminates TLS and is the only
public entry; every module runs in **one host process** (ARCHITECTURE section 0). That last fact turns many
"small" bugs into "the whole platform is down" bugs, and it drives the ranking below.

Measured here: `Rfc2898DeriveBytes.Pbkdf2(..., 600_000, SHA256, 32)` takes **113 ms of one core** on this
4-core machine (.NET 10.0.115). A 1 vCPU VPS is likely slower. So **about 9 password checks per second use up the
whole VPS**.

Fact checked: Microsoft's Native AOT compatibility table lists "JWT Authentication: supported", **"Other
Authentication: not supported"**, "Session: not supported", "RateLimiting: supported"
(learn.microsoft.com/aspnet/core/fundamentals/native-aot). Cookie authentication falls under "Other".

---

## Blockers

### B1. The LDAP listener lives in the shared host, and the plan sets no parser or resource limits (section 6, Directory)

What goes wrong. A homemade BER decoder reads attacker-chosen lengths and nesting. Three failure modes, all
reachable before any bind succeeds:
- **Length field of 4 GB**: a naive `new byte[length]` allocates huge buffers and runs the 1 GB box out of memory.
- **Deeply nested filters** (`(&(&(&(...))))`, or `!` chains): a recursive filter parser hits a
  `StackOverflowException`, which .NET cannot catch. **The process dies, and Office, Telesales, PingPong and the web
  go down with it.**
- **Slowloris and connection floods**: open sockets that never finish a PDU, or thousands of connections.

Also: the plan's own example `ldapsearch -H ldap://localhost:3890 -x -b dc=corp,dc=example` is an **anonymous**
bind, while the plan says anonymous is off. And it says nothing about the RFC 4513 section 5.1.2
**unauthenticated bind** (a DN with an empty password). A naive "anonymous off" check lets that through as success,
or as anonymous. That is a classic LDAP authentication bypass.

What to do instead:
- Frame each LDAPMessage yourself: read the tag and length, **reject any message over 16 KB** (no real query here
  needs more), and only then decode with `System.Formats.Asn1.AsnReader` (`AsnEncodingRules.BER`, in the BCL,
  AOT-safe). Never write your own TLV parser.
- **Filter depth limit of about 10**, at most 32 sub-filters per `&`/`|`, substring pieces at most 3. Escape `%`,
  `_` and `\` when you turn a substring filter into SQL `LIKE`.
- Connection cap (16), idle timeout (30 s), one PDU at a time per connection, and a server-side **size limit (500
  entries) and time limit (5 s)** whatever the client asks for.
- Bind: a DN with an empty password gets `unwillingToPerform (53)`. Anonymous is allowed for the RootDSE only
  (base "" scope base), if at all. Fix the example to `-D "cn=alice,ou=...,dc=corp,dc=example" -W` (never `-w pw`,
  which shows up in `ps` and in shell history).
- **Attribute allowlist** in code. The password hash, the salt, the machine secret hash and the lockout counters
  are never LDAP attributes, even if they are asked for by name.
- Unbind, Abandon and unknown operations are handled. Write, Modify and Add get `unwillingToPerform`.
- **Off by default** (`Directory:Ldap:Enabled=false`). The Aspire run turns it on, so the demo still shows it.
- A fuzz test (random and truncated PDUs, deep filters, huge lengths) runs in CI. The process must stay up.
- If you want true isolation: run LDAP as a tiny separate AOT process (`plat-ldapd`) that calls the host's
  `/api/directory/bind` and search endpoints on loopback. A crash there then takes down only LDAP. This is the
  module-extraction shape ARCHITECTURE already argues for. It is optional if the limits above are in and fuzzed.

### B2. "Bind on localhost only" does not survive Docker, and LDAP sends passwords in clear text (section 6)

What goes wrong. Inside the Compose container, `127.0.0.1:3890` cannot be reached from the machine at all. The
obvious fix someone will make is `0.0.0.0` plus `ports: ["3890:3890"]`. That publishes LDAP on **every interface**,
and Docker's published ports **go around ufw/iptables INPUT rules**. The result is internet-facing LDAP with
clear-text simple binds. Caddy cannot protect it, because Caddy proxies HTTP, not raw TCP (without the L4 plugin).
With Docker's userland proxy, every client also appears to come from the bridge gateway IP, so per-IP throttling
turns into one global throttle.

What to do instead:
- In the container, listen on `0.0.0.0`. In Compose, publish **`127.0.0.1:3890:3890` only**, the same as the host's
  HTTP port is done today.
- Add a StartupGuard rule in the PingPong style: outside Development, refuse to start the LDAP listener when
  `Directory:Ldap:PublicBind=true` unless LDAPS or StartTLS is configured, or an explicit
  `Directory:Ldap:AllowCleartext=true` override is set.
- Document the remote path as `ssh -L 3890:127.0.0.1:3890 vps`, not "open the port".
- No StartTLS in v1 is fine, as long as the plan says so in one line: **"LDAP is a loopback demo, not a network
  service."**

### B3. Cookie auth via `AddAuthentication().AddCookie()` is not Native AOT supported, and DataProtection tickets can't be revoked (section 5)

What goes wrong.
- The plan says the host publishes Native AOT when Orleans is absent, but cookie authentication is "Other
  Authentication: not supported" in Microsoft's AOT table. It may build with zero warnings and still break, which
  is exactly the lesson ARCHITECTURE section 8 records for `ValidationProblem`.
- DataProtection keys default to `~/.aspnet/DataProtection-Keys` inside the container. They are lost on every
  `docker compose up` that recreates the container, and DP logs a warning each start. If keys *are* persisted,
  they become one more secret on disk.
- A DP cookie ticket is self-contained, so **logout only deletes the browser's copy**. A stolen cookie stays valid
  until it expires. Rotating `PLATFORM_API_KEY` does **not** end existing sessions, and neither does removing a
  user from "Platform Admins" in `platform-all`.

What to do instead (simpler and stricter): **opaque server-side sessions, no DataProtection, no auth handler.**
- `POST /api/session`: check the key, create 32 random bytes (`RandomNumberGenerator`), keep `SHA-256(token) ->
  {principal, created, lastSeen, keyFingerprint}` in an **in-memory dictionary** in the host, and set the cookie to
  the token.
- The same endpoint filter that checks `Authorization: Bearer` also checks the cookie. It is one filter, AOT
  trivial, and needs no `Microsoft.AspNetCore.Authentication` package.
- `DELETE /api/session` removes the entry. A key rotation (a restart, since the key is an env var) wipes every
  session by design. Idle timeout 12 h, absolute timeout 7 days.
- For one owner on one host, "restart means sign in again" is a feature, not a cost. If sessions must survive
  restarts later, move the same table into Postgres. Store only the hash.
- Cookie: `__Host-plat_session` (needs Secure, Path=/, no Domain), HttpOnly, SameSite=Strict, **Secure always
  outside Development**. Do not rely on `SameAsRequest` behind a proxy (see S6).

### B4. "Domain join" and "logon" have no identity model: who is allowed to call them? (section 6)

What goes wrong. `plat directory logon --computer PC-042 --user alice` never presents the machine secret that
`join` returned, so anyone can claim to be PC-042, record fake logon events and set "last seen". Every `plat`
call sends the operator key, so there are two possibilities:
- (a) logon sits behind the operator key. Then a "workstation" needs the god key, and the machine secret means
  nothing.
- (b) logon is open. Then it is an **internet-facing password oracle through Caddy** that returns group membership.

The plan picks neither.

What to do instead:
- `join` needs the operator key and returns `machineId` plus a 32-byte random secret, **shown once**. Store
  **`SHA-256(secret)`** only. A high-entropy random secret needs no PBKDF2, and plain SHA-256 keeps logon cheap.
  Re-join rotates the secret and invalidates the old one. `computers reset` and `disable` exist.
- `logon` is authenticated **by the machine credential** (`Authorization: Machine PC-042:<secret>`), not by the
  operator key. It is rate-limited, and it then verifies the user's password.
- The CLI keeps the machine secret in a 0600 file (`~/.config/plat/machines/PC-042`). It reads the user's password
  from a no-echo prompt or stdin, **never from an argument**.
- Machine secrets are never logged, never stored in clear text, and never an LDAP attribute.

---

## Should-fix

### S1. PBKDF2 at 600k on 1 vCPU plus a hard lockout: CPU DoS, account DoS, a race and user enumeration (section 6)

What goes wrong.
- At about 9 checks per second per core, a few unauthenticated binds or logons per second keep the box at 100 %
  CPU, and that box also runs every module.
- "Lock after 5 failed binds in 15 min" lets anyone who can reach LDAP or logon **lock out any user, including
  every Platform Admin** in `platform-all`.
- A read-check-then-increment failure counter races: 50 parallel binds each read `failures=4` and all get to
  guess.
- "Account locked" or "no such user" answers, and fast replies for unknown users (no hash computed), reveal which
  accounts exist.

What to do instead:
- Hash with `Rfc2898DeriveBytes.Pbkdf2(password, salt16, 600_000, HashAlgorithmName.SHA256, 32)` (the static
  method; the instance constructors are obsolete) and compare with `CryptographicOperations.FixedTimeEquals`.
- Store the hash as `pbkdf2-sha256$600000$<salt b64>$<hash b64>`, so the iteration count can change and rehash on
  the next successful login.
- **Limit hashing concurrency for the whole process** (a `SemaphoreSlim(2)` with a short queue; when it is full,
  reply `busy`/503 without hashing).
- Check the lockout **before** hashing. Count failures atomically:
  `UPDATE ... SET failures = failures + 1 ... RETURNING failures`, or use the counter row as the gate with
  `SELECT ... FOR UPDATE`.
- Make lockout a **temporary throttle** that expires by itself (15 min) rather than a state an admin must clear.
- **The operator key is never subject to directory lockout**: it is the break-glass account.
- One reply for every failure: LDAP `invalidCredentials (49)` with an empty diagnostic message (do not copy AD's
  `data 775`), and an HTTP 401 with one fixed message. For unknown users, hash against a fixed dummy hash so the
  timing is the same.
- Minimum password length 12, enforced by the default policy at set time. Normalise passwords to Unicode NFC
  before hashing.

### S2. Operator key handling: comparison, guessing, entropy, the dev web flow, the CLI (section 5)

What goes wrong, and what to do instead:
- **Comparison.** Today's `FixedTimeEquals(UTF8(given), UTF8(expected))` returns early when the lengths differ, so
  it leaks the key length. Compare `SHA256(given)` with `SHA256(expected)` (both 32 bytes).
- **No guessing limit.** Nothing stops guesses on `/api/session` or on Bearer. Add the built-in rate limiter (AOT
  supported) on `/api/session` and on failed Bearer requests: about 5 per minute, partitioned by the
  forwarded client IP (see S6).
- **Weak key.** Outside Development, refuse to start when `PLATFORM_API_KEY` is missing or shorter than 32
  characters, in the StartupGuard style. Aspire: `AddParameter("platform-api-key", new GenerateParameterDefault {
  MinLength = 40, Special = false }, secret: true, persist: true)`, as the app password is done today.
- **Dev web.** The human types or pastes the key into the sign-in page. **Never put it in a `VITE_*` variable**:
  Vite bakes those into the shipped JS. If you want a one-click dev login, add an Aspire dashboard command
  ("Open signed-in web") that calls `/api/session` server-side. Or add a Vite proxy that adds the Bearer header,
  only in `vite.config` dev mode, with Vite bound to localhost.
- **CLI.** `plat login` reads the key from stdin or a prompt and writes `~/.config/plat/credentials` with mode
  0600. The env var stays for CI. Document rotation: change the value, restart, sign in again (all sessions end;
  see B3).

### S3. CSRF: SameSite=Strict is good, not sufficient on its own (section 5)

What goes wrong.
- SameSite treats every host under the same registrable domain as "same site". Another app the owner runs at
  `x.home.example` can make same-site POSTs that carry the cookie.
- A form `POST` with `text/plain` needs no preflight.
- Login CSRF on `/api/session` can sign the browser in to the attacker's instance.

What to do instead, cheap and AOT-safe, in the same filter:
- For cookie-authenticated **unsafe methods**, require `Content-Type: application/json`, **and** require
  `Sec-Fetch-Site: same-origin` or an `Origin` that equals the host's own origin. Reject otherwise (403).
- No state change on GET.
- No CORS policy at all (the Vite proxy makes dev same-origin). Never `AllowCredentials` with a wildcard.
- Unknown `/api/*` paths return a 404 Problem, not the SPA `index.html` fallback.

### S4. "Platform Admins" as a platform sign-in in `platform-all` (section 7): do it only with guards, or defer it

What goes wrong.
- It swaps a 256-bit key for human passwords on the internet-facing sign-in.
- It adds the lockout DoS from S1 against the admins themselves.
- If the check is by **group name**, renaming a group or creating a second "Platform Admins" (for example in
  another OU) changes who is an admin.
- Nested groups mean any group nested in, or cycled into, it grants admin. A naive recursive expansion of a cycle
  `A ∋ B ∋ A` loops or overflows the stack: back to B1's whole-process crash.
- With DP cookies, a removed admin stays signed in (B3).

What to do instead:
- Refer to the group by **immutable id** (a GUID created by the migration, marked as built-in and impossible to
  delete).
- Resolve membership with a recursive CTE using Postgres' `CYCLE` clause and a depth cap. Use the same function
  for LDAP `memberOf`.
- Re-check that the principal is enabled, not locked and a member on **every request**. With in-memory sessions
  this is one cached lookup that expires after 60 s.
- The operator key always keeps working (break-glass).
- Every admin action records the principal in the audit log.
- If these guards don't make it into `platform-all`, leave this feature out: it is the one item that turns the
  directory demo into the platform's front door.

### S5. Audit log: make it real and append-only (sections 4 and 6 are silent)

What goes wrong. `GrantAppAsync` grants the app login DML on every table, so the host can `UPDATE` or `DELETE`
its own audit rows. An audit log the audited process can edit records nothing.

What to do instead:
- `directory.audit_events(id bigint identity, at timestamptz, principal text, action text, target text,
  source_ip inet, outcome text, detail jsonb)`.
- In Migrate, grant the app login **INSERT and SELECT only** on it (`REVOKE UPDATE, DELETE, TRUNCATE`). This needs
  a per-table exception in the blanket grant, and a Postgres test in the PostgresTests style that proves
  `UPDATE` and `DELETE` fail as `directory_app`.
- Record:
  - sign-in success and failure (key, admin, machine);
  - bind success and failure;
  - lockout start;
  - user create, disable, enable and delete;
  - password set and reset;
  - group membership change;
  - OU and policy change;
  - join, re-join and secret reset;
  - session create and end.
- Never record a password, a hash or a secret.

### S6. Forwarded headers and the Secure flag (Compose today)

What goes wrong. `ASPNETCORE_FORWARDEDHEADERS_ENABLED=true` trusts `X-Forwarded-For` and `X-Forwarded-Proto`
from **any** source. That is fine while only Caddy can reach `127.0.0.1:HOST_PORT`, but any other local process,
or a misconfigured port, can spoof the client IP. That defeats the per-IP limits in S1 and S2 and poisons
`source_ip` in the audit log. A cookie with `SameAsRequest` also goes out without the Secure flag whenever the
proto header is missing.

What to do instead:
- Configure `ForwardedHeadersOptions` in code with `KnownProxies` set to Caddy's address (or the Docker gateway)
  and `ForwardLimit = 1`.
- Set the cookie's Secure flag explicitly outside Development (B3).
- Add HSTS at Caddy.

---

## Nice-to-have

### N1. What must never be logged (add a list to the plan, plus one test)

Never log:
- passwords (HTTP bodies, LDAP bind PDUs: **no hex dumps of LDAP messages, even at Debug**);
- the operator key, `Authorization` and `Cookie` headers, session tokens and machine secrets;
- password hashes and salts;
- connection strings with passwords.

Settings and a test:
- Do not enable `AddHttpLogging` with request headers or bodies.
- Keep Npgsql `EnableParameterLogging` off (otherwise the bind password reaches the logs when a query takes it as
  a parameter).
- Use Problem Details without exception detail outside Development.
- OTel `IncludeScopes=true` is on, so never put secrets in a log scope.
- Add a test that runs a bind, a sign-in and a join, captures every log record, and asserts that none contains the
  test password, key or secret.

### N2. The web is now a credential holder: add a CSP and close the obvious XSS doors (section 8)

An XSS bug in the SPA can act as the operator: HttpOnly stops the cookie being read, not being used.
- Fonts are self-hosted and there is no CDN, so a strict CSP is free: `default-src 'self'; img-src 'self'
  https: data:; object-src 'none'; frame-ancestors 'none'; base-uri 'none'`, sent by the host for the SPA.
- The policy setting **"wallpaper URL"**: validate it as `https:` only (reject `javascript:` and `data:`), and
  never render it as a link the user clicks.
- "Long text (policy descriptions, notes)" is rendered as text, never as Markdown-to-HTML or
  `dangerouslySetInnerHTML`.
- Add `X-Content-Type-Options: nosniff`.

---

## Verdict: is a homemade LDAP server a good idea?

As a **production directory**, no. Real options exist and are better:
- **lldap**: a small Rust LDAP server built for exactly "users and groups for self-hosted apps", with a web UI and
  little memory.
- **Kanidm**.
- **Samba AD DC**, if Windows PCs must really join.

The plan is honest that a Windows PC cannot join, and that is the right framing.

As a **teaching demo of what a DC does**, it is defensible if scoped like this:
- read-only;
- off by default, and loopback-only, enforced (B2);
- binds required and empty passwords refused (B1);
- the BCL's `AsnReader` behind a 16 KB frame cap and a filter depth cap, fuzzed in CI (B1);
- an attribute allowlist;
- hard size, time and connection limits.

An even smaller honest alternative that still shows the AD shape: `plat directory export --ldif` (prints the tree
as LDIF) plus the HTTP API. That has no network listener at all. **Recommendation:** build the LDIF export first,
because it is cheap and also exercises the DN, `memberOf` and filter code. Add the listener with B1 and B2 as its
acceptance criteria. If time is short, cut the listener, not the limits.
