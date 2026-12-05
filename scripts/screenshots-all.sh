#!/usr/bin/env bash
# All four modules on one host: Postgres in Docker, the host in Production, seeded with plat,
# then light and dark screenshots of the operator's switchboard, carol's switchboard and the Office people page.
set -euo pipefail
cd "$(dirname "$0")/.."

container=pg-all-web
pg_port=55460
export PLAT_URL=http://127.0.0.1:5230
export PLAT_KEY=allweb-operator-key-0123
export PLATFORM_DB_SECRET=allweb-screens-secret-0123
admin="Host=127.0.0.1;Port=$pg_port;Username=postgres;Password=adminpw"
plat=$PWD/src/Platform.Cli/bin/Release/net10.0/plat
sessions=$(mktemp -d)

npm run build
dotnet build Platform.slnx -c Release

if curl -s -o /dev/null "$PLAT_URL/health"; then echo "Something already listens on $PLAT_URL. Stop it first." >&2; exit 1; fi

docker rm -f "$container" > /dev/null 2>&1 || true
docker run -d --name "$container" -p "127.0.0.1:$pg_port:5432" -e POSTGRES_PASSWORD=adminpw postgres:18.6 > /dev/null
host=""
cleanup() {
  [ -n "$host" ] && kill -9 "$host" 2> /dev/null || true
  docker rm -f "$container" > /dev/null 2>&1 || true
}
trap cleanup EXIT

for _ in $(seq 60); do docker exec "$container" pg_isready -U postgres -h 127.0.0.1 > /dev/null 2>&1 && break; sleep 1; done
sleep 2
dotnet run --project src/Platform.Migrate -c Release --no-build -- "$admin"

(cd src/Platform.Host && exec env "ConnectionStrings__platform-server=Host=127.0.0.1;Port=$pg_port" ASPNETCORE_ENVIRONMENT=Production \
  Platform__ApiKey="$PLAT_KEY" ASPNETCORE_URLS="$PLAT_URL" Platform__Orleans__SiloPort=21160 Platform__Orleans__GatewayPort=40050 \
  ./bin/Release/net10.0/Platform.Host) > /tmp/plat-all-screenshots-host.log 2>&1 &
host=$!
for _ in $(seq 90); do curl -fs "$PLAT_URL/health" > /dev/null && break; sleep 1; done
curl -fs "$PLAT_URL/health" > /dev/null || { echo "The host did not start; see /tmp/plat-all-screenshots-host.log" >&2; exit 1; }

q() { "$plat" "$@" > /dev/null; }
user() { echo "Correct-horse-$1" | "$plat" directory users add "$@" > /dev/null; }
today() { date -u -d "today $1" +%FT%TZ; }

q directory ous add corp
q directory ous add corp/office
q directory ous add corp/sales
user ada --name "Ada Lovelace" --mail ada@plat.local --ou corp/office
user grace --name "Grace Hopper" --mail grace@plat.local --ou corp/office
user linus --name "Linus Berg" --mail linus@plat.local --ou corp/office
user carol --name "Carol Shaw" --mail carol@plat.local --ou corp/sales
user dan --name "Dan Bricklin" --mail dan@plat.local --ou corp/sales
q directory groups add staff --ou corp
q directory groups add managers --ou corp/office
q directory groups add sales --ou corp/sales
q directory groups add-member managers ada
q directory groups add-member sales carol
q directory groups add-member sales dan
q directory groups add-member staff managers --group
q directory groups add-member staff sales --group
q directory groups add-member staff grace
q directory groups add-member staff linus
q directory groups grant staff pingpong.player
q directory groups grant managers office.approver
q directory groups grant sales telesales.agent
q directory policies set baseline --apps pingpong,office
q directory policies link baseline corp
q directory policies set sales-desk --apps telesales,pingpong
q directory policies link sales-desk corp/sales
q directory join PC-007 --ou corp/sales --os "Windows 11"
for _ in 1 2 3 4 5; do echo wrong-password | HOME=$sessions/x "$plat" login dan > /dev/null 2>&1 || true; done

q office leave request grace --from "$(date -d '+7 days' +%F)" --to "$(date -d '+9 days' +%F)" --kind holiday
q office leave request linus --from "$(date -d '+14 days' +%F)" --to "$(date -d '+14 days' +%F)" --kind other
q office assets add LT-001
q office assets assign LT-001 ada

campaign=$("$plat" telesales campaigns add "Spring renewals" --json | jq -r .id)
for who in Northwind Contoso Fabrikam Tailspin; do q telesales leads add "Buyer at $who" --campaign "$campaign" --phone "+1555010${#who}" --company "$who"; done
lead=$("$plat" telesales leads next --agent carol --json | jq -r .id)
q telesales calls log "$lead" --outcome callback --seconds 95 --callback "$(today '23:59')" --agent carol
lead=$("$plat" telesales leads next --agent carol --json | jq -r .id)
q telesales calls log "$lead" --outcome won --seconds 240 --agent carol

q pingpong players rally ada --hits 21
q pingpong players ping carol -m "good game"

"$plat" status
BASE_URL="$PLAT_URL" PLAT_KEY="$PLAT_KEY" node scripts/screenshots-all.mjs
