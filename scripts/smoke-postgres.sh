#!/usr/bin/env bash
# End-to-end smoke test against a real Postgres, the way production runs it (no Aspire):
#   migrate step -> host in Production -> CLI ping/rally -> restart host -> data is still there.
# Usage: PINGPONG_DB='Host=...;Database=pingpong;Username=...;Password=...' scripts/smoke-postgres.sh [Debug|Release]
set -euo pipefail

config="${1:-Release}"
root="$(cd "$(dirname "$0")/.." && pwd)"
: "${PINGPONG_DB:?set PINGPONG_DB to a Postgres connection string}"
port="${SMOKE_PORT:-5199}"
export PINGPONG_API_URL="http://localhost:${port}"
export PINGPONG_ADMIN_KEY="smoke-$RANDOM"

cli() { dotnet "$root/src/PingPong.Cli/bin/$config/net10.0/pingpong.dll" "$@"; }
host_pid=""
start_host() {
  env ASPNETCORE_ENVIRONMENT=Production ASPNETCORE_URLS="$PINGPONG_API_URL" \
      "ConnectionStrings__pingpong-db=$PINGPONG_DB" "PingPong__AdminKey=$PINGPONG_ADMIN_KEY" \
      dotnet "$root/src/PingPong.Host/bin/$config/net10.0/PingPong.Host.dll" > "${TMPDIR:-/tmp}/pingpong-smoke-host.log" 2>&1 &
  host_pid=$!
  for _ in $(seq 1 120); do
    curl -fs "$PINGPONG_API_URL/health" > /dev/null && return 0
    sleep 0.5
  done
  echo "host did not become healthy"; cat "${TMPDIR:-/tmp}/pingpong-smoke-host.log"; return 1
}
stop_host() { [ -n "$host_pid" ] && kill "$host_pid" && wait "$host_pid" 2>/dev/null || true; host_pid=""; }
trap stop_host EXIT

player="smoke-$RANDOM"
echo "== migrate (twice: the second run must be a no-op)"
dotnet "$root/src/PingPong.Migrate/bin/$config/net10.0/PingPong.Migrate.dll" "$PINGPONG_DB"
second="$(dotnet "$root/src/PingPong.Migrate/bin/$config/net10.0/PingPong.Migrate.dll" "$PINGPONG_DB")"; echo "$second"; grep -q "done, 0 applied" <<<"$second"

echo "== host + CLI"
start_host
info="$(cli ops info)"; echo "$info"; grep -q "adonet-postgres" <<<"$info"
cli players ping "$player" -m "smoke"
cli players rally "$player" -n 9

echo "== restart host: state must survive"
stop_host
start_host
stats="$(cli players get "$player")"; echo "$stats"; grep -q "10 hits" <<<"$stats"
board="$(cli players list)"; echo "$board"; grep -q "$player" <<<"$board"
cli players remove "$player"
echo "smoke test passed"
