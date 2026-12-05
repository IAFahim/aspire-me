# Critic I: data, IDs and realtime (A4 to A6)

## Blockers

1. **A4 reopens ruling 6.** A4 has modules store Directory's `usr_` id for people, and Office mints its own `person_` ids. Ruling 6 and PLAN section 7 key people by account name, so `IPeopleSource` and Telesales `?agent=alice` work without Directory. A4 brings back the orphaned rows that ruling 6 removed.
   *Fix:* people are referenced by account name plus a display snapshot. Directory makes account names immutable and never reused: deleting a user disables it as a tombstone, and a rename creates a new account. `sub` may carry the `usr_` id, but modules store `name`.

2. **Lost invalidations are silent.** Drop-oldest, the gap during a reconnect, and a restart all lose events, and the hub has nothing to replay for `Last-Event-ID`. After a restart, the in-memory sessions are gone, the reconnect gets 401, and EventSource closes permanently on any non-200. The tab then sits dead and never prompts sign-in.
   *Fix:*
   - Give each subscriber a dirty set of (module, topic) instead of a queue. It cannot overflow, and past 256 entries it collapses to `reset`.
   - Open every stream with `event: hello` and the process epoch. The client invalidates all active queries on every open.
   - On `readyState === CLOSED`, check `/api/platform` and go to sign-in.

3. **Six tabs freeze the app.** Dev runs on `http://localhost:5100` and the Vite dev server, both HTTP/1.1, because browsers don't speak h2c. Browsers allow 6 connections per origin across all tabs, and each tab's EventSource holds one, so the sixth tab starves every `fetch`.
   *Fix:* one stream per browser. The tab holding `navigator.locks.request('plat-events')` owns the EventSource and fans events out over a `BroadcastChannel`. In production the TLS proxy serves HTTP/2.

## Should-fix

- **Streams outlive authorization.** Key subscribers by session. `DELETE /api/session` completes the channel, and a `directory.membership` event re-filters open streams, which A2's "takes effect without signing out" requires.
- **UUIDv7 is not ordered within a millisecond.** I measured 200k `Guid.CreateVersion7()` calls: 100,009 consecutive pairs were out of order, all within the same millisecond, because there is no counter. Use `ORDER BY created_at, id`.
- **No `DEFAULT uuidv7()`.** It is Postgres 18 only, and CI runs `postgres:17` while Compose and Aspire run 18.6. Generate ids in the app, or move CI to 18.6.
- **PingPong is exempt from "every id is UUIDv7".** Its grain keys are names, frozen by ruling 2.
- **Snapshots go stale.** Refresh them from the in-process `directory.user.changed` event and lazily on read. Show "(disabled)" and never drop the row.
- **Publishing is ordered by hand.** Add one helper that commits, then publishes. Grains publish after `WriteStateAsync`. The client's invalidate-on-open covers a crash between the two.
- **Refetch storms.** Debounce invalidation on the client for about 200 ms, because 20 agents × N tabs refetch through a pool of 4.
- **Two different "id"s.** Call the entity `subject` in the event data. The SSE `id:` field is `epoch-seq` or nothing.
- **No LISTEN/NOTIFY now.** NOTIFY only reaches listeners in the same database, and the isolation test bars module logins from each other's databases. The bridge would need a dedicated connection per module database: +5, or one pool slot each out of 4. Trigger: a second host. A NOTIFY inside a transaction is delivered at commit, which is useful later.

## Exact facts the builder needs

- **Guid sorting:** .NET 10 `Guid.CompareTo` matches RFC and string order (0 disagreements in 100k pairs). Npgsql maps `Guid` to `uuid` in RFC byte order, and Postgres compares uuids by memcmp, so v7 ids sort by time to the millisecond.
- **Byte-order pitfall:** `ToByteArray()` is little-endian in the first three fields. The TypeID codec must use `TryWriteBytes(span, bigEndian: true, out _)` and `new Guid(span, bigEndian: true)`. A codec that gets this wrong still round-trips through itself, but disagrees with every other TypeID library.
- **TypeID v0.3:**
  - The prefix matches `^([a-z]([a-z_]{0,61}[a-z])?)?$`. All of A4's prefixes pass.
  - The suffix is 26 lowercase characters from `0123456789abcdefghjkmnpqrstvwxyz`: 128 bits after 2 zero bits.
  - Reject a first character above `7`.
  - Decode any UUID version.
  - Test against the spec's `valid.yml` and `invalid.yml`.
  - Use `IParsable` so a wrong prefix is a 400 at route binding.
  - Use a source-generated JSON converter, because the CLI is AOT.
- **`TypedResults.ServerSentEvents` (verified):**
  - It flushes each item.
  - It sends `Cache-Control: no-store, no-cache` and `Content-Encoding: identity`, so compression is skipped.
  - It does **not** send `X-Accel-Buffering: no`; add it for nginx.
  - `SseItem` has `EventId` and `ReconnectionInterval` but **no comment field**, so the heartbeat is `event: ping`.
- **Connection budget:** 5 databases × 4 = 20 pooled connections. Orleans uses the same strings, so it shares those pools. Each `/health` probe opens 5 more, unpooled. Migrate uses 2. With 3 reserved for superusers, 37 are usable, leaving about 10 spare. A5 in-process adds 0. Cache the health result for 5 s, and cache role lookups per user, not per stream.

## Keep

- Data-free events that are refetched through the authorized API.
- UUIDv7 stored as `uuid`, with natural keys as unique columns.
- TypeID on the wire.
- No joins across modules.
- An in-process hub, with NOTIFY deferred.
- A6 as written: it matches `Migrator.cs`.
