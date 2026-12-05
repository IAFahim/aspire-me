# Critic J: experience

## Blockers

1. **The owner never sees A3 work.** An operator key in a browser sees everything, and `apps` never applies there.
   He sets a PC to "none" and nothing changes on his screen, so it looks broken. *Fix:* a banner for operator
   sessions: "You see every module (operator key). See what a PC shows: open the desk."
2. **"Empty board that says why" has no "why".** A session's modules are the intersection of three sets: what the
   process runs, what the PC's policy gives, and which roles the user holds. Without the API saying which set
   removed a module, the board can't explain it. The web also hides modules while the CLI greys them. *Fix:*
   `/api/platform` returns `hidden: [{module, reason, source}]`. Web and CLI both show dimmed jacks with the reason
   and one next step ("Ask an admin for a group with office.member").
3. **The sign-in page is undefined, and the ruling cut it.** The ruling says "One operator key". A2 reverses that
   without saying so. It's not defined what "[+ computer]" means in a browser, or what shows when no provider
   exists. *Fix:* record the reversal. Account + password is the default form. "Use operator key" is a secondary
   link, labelled break-glass. No computer field on the web. Hide the account form when there is no provider. After
   a restart: "The server restarted, so you were signed out."
4. **Realtime has no visible state.** A restart drops SSE and every session, and the lamps go stale silently.
   *Fix:* a rail indicator ("Live", then "Reconnecting…", then "Offline, as of 12:03"). After a reconnect,
   invalidate everything. A 401 goes to sign-in and keeps the return URL.
5. **There is no live-region policy.** A rally is an event per hit, which means screen-reader spam. *Fix:* one
   polite `role="status"` region. It announces only rises in attention counts, combined and throttled to about one
   message every 10 s. It never announces hits, rank changes or refetches. A won deal is announced once, as text.

## Should-fix

- **No reordering under the cursor.** The leaderboard and lead list hold their order while a row is hovered,
  focused or has a menu open. Show an "N updated, show" pill instead. Key rows by TypeID so a refetch keeps focus.
  Use FLIP reorder only without reduced motion.
- **No optimistic updates** except toggles. Buttons show "Approving…". Pulse a lamp only on a rise, so your own
  echoed event never pulses.
- **Debounce invalidation** (about 250 ms per key). Animate the ball from the fetched rally, not from event timing.
- **Losing a role mid-page:** hide the action and say so once. No 403 page, and no jack that vanishes without a
  word.
- **Desk:** label it "Preview, nothing is signed in". Show the source OU next to each app.
- **A2UI preview:** a frame labelled "Agent window, rendered from a2ui://office/out-this-week", next to the MCP
  call's JSON. Check the renderer's labels and focus, and that it doesn't trap Tab.
- **Faces:** full names as text or `aria-label`. Neutral avatar colours, never lamp colours (ruling 8).
- **Bell:** browsers block sound until a click, so say "sound starts after your next click".
- **TypeIDs** in monospace with a copy button in detail views and the strip only. Rows show names.
- **`plat status`:** respect `NO_COLOR` and non-TTY output.

## Wow moments

1. **The desk funnel.** PC-042 + alice: *Installed 4, then PC gets 2 (OU=Sales), then alice can use 1 (no
   telesales role)*. Drag PC-042 to another OU and the desk changes in the same second.
   `plat directory logon PC-042 alice` prints the same.
2. **Terminal to browser.** `plat office leave approve` in the terminal, and the browser's lamp and faces strip
   update with no reload while `plat events` scrolls.
3. **What an agent sees.** The same out-this-week, rendered from A2UI next to its tool call. Remove alice's group
   and the tool disappears from `tools/list`.

## Most likely to feel broken

1. A policy change that does nothing on the owner's own screen (blocker 1).
2. After a restart, a page that looks live but has dead lamps and an unexplained sign-out (blockers 3 and 4).
3. Rows that jump or lose focus on refetch.

## Keep

- Events without data, so there is one authorization path.
- One operation, four doors, proved by the wiring strip.
- `apps` as a policy setting that shows its source OU.
- One pulse, a visual-only bell with sound off by default, reduced motion respected.
- TypeIDs on the wire.
