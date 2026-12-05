# Critic F: identity and security (ADDITIONS.md)

A2 brings back a decision the ruling cut: "Directory accounts as platform sign-in" (B S4). Dev asked for it, so take it, but list it as a departure and keep B's guards. The main one: a role comes from a grant on a group's id, never from a group's name.

## Blockers

1. **`/mcp` is outside the gate.** Today's filter is `UseWhen(path starts with /api)`. It returns a bool and builds no `ClaimsPrincipal`. `/mcp` doesn't start with `/api`, so the draft's "behind the same sign-in" is false. `RequireAuthorization("office.approver")` also has no user to check. *Fix:* turn the filter into one authentication handler. It reads Bearer or cookie and sets the principal. Add a fallback policy that requires a signed-in user everywhere except `POST /api/session`, `/health` and the static files. On `/mcp`: accept Bearer only (the cookie's `Path=/api` already keeps it away, so keep that). Answer 403 to any `Origin` that isn't ours (the MCP spec requires this against DNS rebinding). Set `AllowedHosts` (it is `*` today). Run stateless: under spec 2026-07-28 there is no `Mcp-Session-Id` to hijack.

2. **The operator key in an agent config is the confused deputy.** The key holds every role. Paste it into an MCP client and per-role filtering means nothing. Then any text the model reads (a lead's notes, a display name, a leave reason) can steer it into `directory_*` admin tools. *Fix:* `/mcp` refuses the operator key and takes only user session tokens. Leave identity-changing operations out of MCP entirely: passwords, group membership, role grants, join secrets. `destructiveHint` is a label, not a control.

3. **"Acting as" turns into impersonation.** Once real users exist, `?agent=alice` / `--agent` lets any `telesales.agent` work as anyone else. *Fix:* the agent is the caller's `sub`. `?agent` is honoured only for the operator or `telesales.lead`, and it is audited. Check every "on behalf of" parameter in the four modules the same way.

4. **`apps` can't be a security boundary.** The device filter applies only "if signed in from a joined computer". A browser can't hold the machine secret, so a user just leaves out the computer and the filter is skipped. If the API, SSE or MCP enforce `apps`, that's a bypass. *Fix:* write it down: roles authorize, and `apps` only shapes the switchboard and `plat` help. Drop `[+ computer]` from web sign-in. The `device` claim comes only from Logon with the machine secret. Filter SSE and MCP by role, not by "visible modules".

5. **The new sign-in path has login CSRF and enumeration gaps.** `POST /api/session` skips both the gate and the Origin check. With accounts, a hostile page can sign a victim's browser in as the attacker. *Fix:* check Origin on sign-in too. Always mint a fresh token and revoke the one presented. Keep the JSON-only body. Give one identical 401 for a bad key, an unknown account, a wrong password and a locked or disabled account. Run a dummy PBKDF2 for unknown accounts so timing doesn't reveal which accounts exist.

## Should-fix

- **Refresh fails closed.** `Refresh(sub)` returns nothing for a disabled or deleted user, or after a password change newer than the session (a security stamp). That ends the session. If Directory can't be reached, deny once the 30 s window passes; never keep stale roles. Long streams (SSE, MCP listen) re-check on each refresh and close on sign-out.
- **One identity provider.** DI is last-wins, so any module could register `IIdentityProvider` and take over sign-in. The host fails startup if there is more than one. A role name must start with its module's `Name.`, and Directory refuses grants of roles no running module declares.
- **SSE.** A module declares the role each topic needs. `directory` topics go only to `directory.admin`: `user.locked` plus an id says who is locked out. Cap streams per session and in total. Bounded drop-oldest queues are already right.
- **CLI token.** Store `{url, token}` and never send the token to a different `PLAT_URL`. Add `plat whoami`. Warn when `PLAT_KEY` and a session are both present: the key silently raises the user to every role, and the audit then blames "operator". Return the token in the response body only for the CLI flow.
- **Lockout DoS.** Anyone can lock `alice`, or the only `directory.admin`, for 15 minutes. That is acceptable because the operator key is the way back in, but say so in the docs. PBKDF2's concurrency cap of 2 is shared by web sign-in, logon and LDAP bind. Partition the limiter by account and IP so one source can't starve the others.
- **Smaller items.** The desk is a read-only query for `directory.admin`: no password, no logon recorded, so it can't test passwords. `IPeopleSource` exposes only account and display name. A2UI never binds data to `Image` or link components (for example the wallpaper URL). With no Directory: the sign-in page shows the key field only, and operator use goes to the host log.

## Keep

- Claims as the contract. Modules use plain `RequireAuthorization` and contain no auth code.
- Events carry no data, and the client refetches through the authorized API.
- Roles declared by modules and granted to groups, with the operator key as audited break-glass.
- MCP tools hidden *and* refused on call (the C# SDK's `AddAuthorizationFilters()` does both).
- The `HttpOnly`/`Strict`/`Path=/api` cookie and the in-memory session hashes.
- TypeID prefix checks. Ids are never capabilities.
