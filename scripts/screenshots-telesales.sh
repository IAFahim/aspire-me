#!/usr/bin/env bash
# Telesales screenshots against a real host and a real Postgres.
# Needs a Postgres reachable at $PG_PORT, migrated with Platform.Migrate, and docker for psql and Chromium.
set -euo pipefail
cd "$(dirname "$0")/.."

: "${PLATFORM_DB_SECRET:?set PLATFORM_DB_SECRET (16+ characters), the same one Platform.Migrate used}"
PG_CONTAINER=${PG_CONTAINER:-pg-telesales-web}
PG_PORT=${PG_PORT:-55445}
export PLAT_URL=${PLAT_URL:-http://127.0.0.1:5213}
export PLAT_KEY=${PLAT_KEY:-dev-key-telesales-0123456789}

npm run build
dotnet build src/Platform.Host -c Release
dotnet build src/Platform.Cli -c Release

psql() { docker exec -i "$PG_CONTAINER" psql -q -U postgres -d telesales -v ON_ERROR_STOP=1 "$@"; }

# Start from empty tables: test runs leave rows behind. acting_audit is append-only for every login but the owner.
psql -c "TRUNCATE calls, acting_audit, leads, campaigns"

# Development, because the session cookie is Secure in Production and this host speaks plain http on 127.0.0.1.
# exec, so that $host is the host itself and the trap stops it, not only a dotnet run wrapper.
(cd src/Platform.Host && exec env "ConnectionStrings__platform-server=Host=127.0.0.1;Port=$PG_PORT" \
  ASPNETCORE_ENVIRONMENT=Development Platform__ApiKey="$PLAT_KEY" ASPNETCORE_URLS="$PLAT_URL" \
  Platform__Orleans__SiloPort=${SILO_PORT:-21143} Platform__Orleans__GatewayPort=${GATEWAY_PORT:-40033} \
  dotnet bin/Release/net10.0/Platform.Host.dll > /tmp/plat-telesales-screenshots-host.log 2>&1) &
host=$!
echo "host pid $host"
trap 'kill $host 2>/dev/null || true' EXIT

for _ in $(seq 90); do curl -fs "$PLAT_URL/health" > /dev/null && break; sleep 1; done

plat=src/Platform.Cli/bin/Release/net10.0/plat
idof() { awk 'NR == 1 { print $2 }'; }

spring=$($plat telesales campaigns add "Spring renewals" | idof)
upsell=$($plat telesales campaigns add "Autumn upsell" | idof)
$plat telesales campaigns add "Winter win-back" --inactive > /dev/null

add() { $plat telesales leads add "$1" --campaign "$2" --phone "$3" ${4:+--company "$4"} | idof; }
ada=$(add "Ada Byron" "$spring" "+44 20 7946 0001" "Analytical Ltd")
add "Grace Hopper" "$spring" "+1 (555) 010-0002" "Cobol Inc" > /dev/null
add "Alan Turing" "$spring" "+44 161 496 0003" > /dev/null
add "Edsger Dijkstra" "$upsell" "+31 20 555 0004" > /dev/null
add "Barbara Liskov" "$spring" "+1 617 555 0005" "CLU Systems" > /dev/null
add "Katherine Johnson" "$spring" "+1 757 555 0006" "Langley Orbital" > /dev/null
add "Donald Knuth" "$upsell" "+1 650 555 0007" "TeX Works" > /dev/null
add "Margaret Hamilton" "$spring" "+1 617 555 0008" "Apollo Guidance" > /dev/null
add "Tim Berners-Lee" "$upsell" "+44 20 7946 0009" "Hypertext Co" > /dev/null
add "Frances Allen" "$spring" "+1 914 555 0010" "Optimising Ltd" > /dev/null
add "John Backus" "$upsell" "+1 408 555 0011" > /dev/null
add "Radia Perlman" "$spring" "+1 425 555 0012" "Spanning Trees" > /dev/null
add "Ken Thompson" "$upsell" "+1 908 555 0013" "Bell Works" > /dev/null
add "Hedy Lamarr" "$spring" "+43 1 555 0014" "Frequency Hop" > /dev/null
add "Niklaus Wirth" "$upsell" "+41 44 555 0015" "Pascal AG" > /dev/null
add "Sophie Wilson" "$spring" "+44 1223 555 016" "Acorn Arm" > /dev/null
add "Dennis Ritchie" "$upsell" "+1 908 555 0017" > /dev/null
add "Shafi Goldwasser" "$spring" "+1 617 555 0018" "Zero Knowledge" > /dev/null
add "Leslie Lamport" "$upsell" "+1 650 555 0019" "Paxos Partners" > /dev/null
add "Joan Clarke" "$spring" "+44 1908 555 020" "Hut Eight" > /dev/null

# take a lead as an agent, then log an outcome on it
work() {
  local agent=$1 outcome=$2 seconds=$3 notes=${4:-} callback=${5:-}
  local lead
  lead=$($plat telesales leads next --agent "$agent" | idof)
  $plat telesales calls log "$lead" --outcome "$outcome" --seconds "$seconds" --agent "$agent" ${notes:+--notes "$notes"} ${callback:+--callback "$callback"}
}

# Ada asks to be called back in half a minute: by the time the browser asks for the next lead, she is due and comes first, with her history.
soon=$(date -u -d '+30 seconds' +%Y-%m-%dT%H:%M:%SZ)
$plat telesales leads next --agent alice > /dev/null
$plat telesales calls log "$ada" --outcome callback --seconds 95 --notes "Busy, call back after lunch" --callback "$soon" --agent alice
work bob connected 240 "Wants a quote"
work carol no-answer 25
work alice won 410 "Signed for 12 months"
work bob lost 60 "Not interested"
work carol connected 130 "Send pricing"
work alice no-answer 20
work bob won 180
work carol callback 75 "Call back this evening" "$(date -u -d '+3 hours' +%Y-%m-%dT%H:%M:%SZ)"
work alice connected 300 "Demo booked"
work bob no-answer 15
work carol won 520 "Two seats"

# The host stamps calls with its own clock, so every call above lands in this hour.
# Spread them over today's working hours (from 08:00 UTC, or midnight before that) so the panel's hour chart has a shape.
# This touches only calls.created_at and leads.last_called_at, as the database owner; the panel then reads the rows as they are.
psql <<'SQL'
WITH d AS (
  SELECT date_trunc('day', now() AT TIME ZONE 'UTC') AT TIME ZONE 'UTC' AS day0
), w AS (
  SELECT CASE WHEN now() > day0 + interval '9 hours' THEN day0 + interval '8 hours' ELSE day0 END AS start, now() - interval '2 minutes' AS stop FROM d
), c AS (
  SELECT id, row_number() OVER (ORDER BY created_at, id) - 1 AS n, count(*) OVER () AS total FROM calls
)
UPDATE calls SET created_at = w.start + (w.stop - w.start) * (c.n::float8 / greatest(c.total - 1, 1))
FROM c, w WHERE calls.id = c.id;
UPDATE leads SET last_called_at = (SELECT max(created_at) FROM calls WHERE calls.lead_id = leads.id) WHERE last_called_at IS NOT NULL;
SQL

$plat telesales panel

# wait until Ada's callback is due
sleep 31

BASE_URL="$PLAT_URL" node scripts/screenshots-telesales.mjs
