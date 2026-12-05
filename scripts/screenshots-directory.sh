#!/usr/bin/env bash
# Screenshots of the Directory web pages against a real host and a throwaway Postgres.
# Starts its own container and host, seeds them with `plat directory ...`, takes light and dark
# screenshots into docs/screenshots/directory-*.png, then stops the host and removes the container.
set -euo pipefail
cd "$(dirname "$0")/.."

container=${PG_CONTAINER:-pg-directory-web}
pg_port=${PG_PORT:-55444}
export PLAT_URL=${PLAT_URL:-http://127.0.0.1:5212}
export PLAT_KEY=${PLAT_KEY:-dirweb-operator-key-0123}
export PLATFORM_DB_SECRET=${PLATFORM_DB_SECRET:-dirweb-screens-secret-0123}
admin="Host=127.0.0.1;Port=$pg_port;Username=postgres;Password=adminpw"
password=Correct-horse-12

npm run build
dotnet build src/Platform.Host -c Release
dotnet build src/Platform.Cli -c Release
dotnet build src/Platform.Migrate -c Release

if curl -s -o /dev/null "$PLAT_URL/health"; then echo "Something already listens on $PLAT_URL. Stop it first." >&2; exit 1; fi

docker rm -f "$container" > /dev/null 2>&1 || true
docker run -d --name "$container" -p "127.0.0.1:$pg_port:5432" -e POSTGRES_PASSWORD=adminpw postgres:18.6 > /dev/null
host=""
cleanup() {
  [ -n "$host" ] && kill "$host" 2> /dev/null || true
  docker rm -f "$container" > /dev/null 2>&1 || true
}
# KEEP_RUNNING=1 leaves the host and the container up after the screenshots, to look around; stop them by hand.
[ "${KEEP_RUNNING:-}" = 1 ] || trap cleanup EXIT

for _ in $(seq 60); do docker exec "$container" pg_isready -U postgres -h 127.0.0.1 > /dev/null 2>&1 && break; sleep 1; done
sleep 1
dotnet run --project src/Platform.Migrate -c Release --no-build -- "$admin"

# The host binary itself, so $host is the process to stop. LDAP stays off (the default).
(cd src/Platform.Host && exec env "ConnectionStrings__platform-server=Host=127.0.0.1;Port=$pg_port" ASPNETCORE_ENVIRONMENT=Production \
  Platform__ApiKey="$PLAT_KEY" ASPNETCORE_URLS="$PLAT_URL" Platform__Orleans__SiloPort=21142 Platform__Orleans__GatewayPort=40032 \
  ./bin/Release/net10.0/Platform.Host) > /tmp/plat-directory-screenshots-host.log 2>&1 &
host=$!
for _ in $(seq 90); do curl -fs "$PLAT_URL/health" > /dev/null && break; kill -0 "$host" 2> /dev/null || { cat /tmp/plat-directory-screenshots-host.log >&2; exit 1; }; sleep 1; done

plat=src/Platform.Cli/bin/Release/net10.0/plat
d() { echo "\$ plat directory $*"; $plat directory "$@"; }
pw() { printf '%s\n' "$password" | $plat directory "$@"; }

d ous add corp -d "The company"
d ous add corp/sales -d "Sales, all regions"
d ous add corp/sales/eu
d ous add corp/it -d "IT and its machines"
d ous add corp/kiosks -d "Shared PCs in the lobby"

pw users add alice --name "Alice Archer" --mail alice@plat.local --ou corp/sales
pw users add bob --name "Bob Byte" --ou corp/it
pw users add carol --name "Carol Côté" --mail carol@plat.local --ou corp/sales/eu
pw users add dave --name "Dave Dial" --ou corp/sales
pw users add erin --name "Erin Ember" --ou corp/it
d users disable erin

d groups add staff --ou corp -d Everyone
d groups add sales --ou corp/sales -d "Sales people"
d groups add eu-sales --ou corp/sales/eu -d "Sales in Europe"
d groups add it-admins --ou corp/it -d "Runs the directory"
d groups add-member sales alice
d groups add-member sales dave
d groups add-member eu-sales carol
d groups add-member sales eu-sales --group
d groups add-member staff sales --group
d groups add-member it-admins bob
d groups add-member staff it-admins --group
d groups grant staff pingpong.player
d groups grant sales pingpong.admin
d groups grant it-admins directory.admin

d policies set baseline --min-password-length 10 --screen-lock-minutes 15 --usb-storage deny --apps '*'
d policies link baseline corp
d policies set sales-desk --apps directory --wallpaper https://plat.local/sales.png
d policies link sales-desk corp/sales
d policies set it-desk --usb-storage allow --screen-lock-minutes 5
d policies link it-desk corp/it
d policies set kiosk --apps pingpong --screen-lock-minutes 0
d policies link kiosk corp/kiosks

secret=$($plat directory join PC-042 --ou corp/it --os "Windows 11" --json | node -e 'let s="";process.stdin.on("data",c=>s+=c).on("end",()=>console.log(JSON.parse(s).secret))')
d join KIOSK-01 --ou corp/kiosks --os "Windows 11 IoT" > /dev/null
printf '%s\n%s\n' "$secret" "$password" | $plat directory logon PC-042 carol > /dev/null

# Five wrong passwords lock dave (the sign-in rate limit is 10 a minute; the screenshots add two key sign-ins).
for _ in 1 2 3 4 5; do
  curl -s -o /dev/null -w "sign-in as dave with a wrong password: %{http_code}\n" -H 'content-type: application/json' \
    -d '{"account":"dave","password":"not-his-password"}' "$PLAT_URL/api/session"
done
d users list

BASE_URL="$PLAT_URL" node scripts/screenshots-directory.mjs
[ "${KEEP_RUNNING:-}" = 1 ] && echo "host pid $host on $PLAT_URL, container $container" || true
