#!/usr/bin/env bash
# Office web pages: start a host with the in-memory Office store, seed it with plat, take light and dark screenshots.
set -euo pipefail
cd "$(dirname "$0")/.."

export PLAT_URL=http://127.0.0.1:5211
export PLAT_KEY=dev-key-0123456789

npm run build
dotnet build src/Platform.Host -c Release
dotnet build src/Platform.Cli -c Release

log=/tmp/plat-screenshots-office-host.log
(
  cd src/Platform.Host
  ASPNETCORE_ENVIRONMENT=Development Platform__ApiKey="$PLAT_KEY" ASPNETCORE_URLS="$PLAT_URL" \
  Platform__Orleans__SiloPort=21141 Platform__Orleans__GatewayPort=40031 \
    exec dotnet bin/Release/net10.0/Platform.Host.dll
) > "$log" 2>&1 &
host=$!
trap 'kill $host 2>/dev/null || true; wait $host 2>/dev/null || true' EXIT

for _ in $(seq 60); do curl -fs "$PLAT_URL/health" > /dev/null && break; sleep 1; done
curl -fs "$PLAT_URL/health" > /dev/null || { echo "The host did not start; see $log" >&2; exit 1; }

plat=src/Platform.Cli/bin/Release/net10.0/plat
day() { date -d "$monday $1 days" +%F; }
monday=$(date -d "$(date +%F) -$(( $(date +%u) - 1 )) days" +%F)

$plat office people add alice --name "Alice Ng" --team Ops --email alice@example.com > /dev/null
$plat office people add bob --name "Bob Lund" --team Sales --email bob@example.com > /dev/null
$plat office people add carol --name "Carol Haugen" --team Ops --email carol@example.com > /dev/null
$plat office people add dave --name "Dave Okafor" --team Engineering --email dave@example.com > /dev/null
$plat office people add erik --name "Erik Berg" --team Engineering --email erik@example.com > /dev/null
$plat office people add frida --name "Frida Sol" --team Sales --email frida@example.com > /dev/null

request() { $plat office leave request "$@" --json | jq -r .id; }
$plat office leave approve "$(request alice --from "$(day 1)" --to "$(day 3)" --kind holiday --note "Family visit")" > /dev/null
$plat office leave approve "$(request carol --from "$(day 4)" --to "$(day 4)" --kind sick)" > /dev/null
$plat office leave approve "$(request erik --from "$(day -3)" --to "$(day 0)" --kind other --note "Moving house")" > /dev/null
$plat office leave decline "$(request erik --from "$(day 7)" --to "$(day 8)" --kind holiday)" > /dev/null
request dave --from "$(day 9)" --to "$(day 9)" --kind other --note "Dentist" > /dev/null
request bob --from "$(day 14)" --to "$(day 18)" --kind holiday --note "Ski trip" > /dev/null
request frida --from "$(day 21)" --to "$(day 25)" --kind holiday > /dev/null

$plat office assets add LT-001 --kind laptop > /dev/null
$plat office assets add LT-002 --kind laptop > /dev/null
$plat office assets add LT-003 --kind laptop > /dev/null
$plat office assets add PH-001 --kind phone > /dev/null
$plat office assets add PH-002 --kind phone > /dev/null
$plat office assets assign LT-001 alice > /dev/null
$plat office assets assign LT-002 dave > /dev/null
$plat office assets return LT-002 > /dev/null
$plat office assets assign LT-002 erik > /dev/null
$plat office assets assign PH-001 bob > /dev/null

$plat office leave out
$plat office leave list --status pending

BASE_URL="$PLAT_URL" node scripts/screenshots-office.mjs
