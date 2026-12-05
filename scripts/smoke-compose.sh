#!/usr/bin/env bash
# Builds the host and migrate images, starts the committed deploy/compose stack with the Caddy edge, drives every
# module with plat, restarts the host, then runs a backup and restore drill. Tears everything down at the end.
set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"
project="platform-smoke"
env_file="$(mktemp)"
compose=(docker compose -p "$project" --env-file "$env_file" -f "$root/deploy/compose/docker-compose.yaml" -f "$root/deploy/compose/docker-compose.edge.yaml")
cleanup() { "${compose[@]}" down -v > /dev/null 2>&1 || true; rm -f "$env_file"; }
trap cleanup EXIT

(cd "$root" && npm run build > /dev/null)
for p in Host Migrate; do
  lower="$(tr '[:upper:]' '[:lower:]' <<<"$p")"
  dotnet publish "$root/src/Platform.$p" -c Release -t:PublishContainer \
    -p:ContainerRepository="platform-$lower" -p:ContainerImageTag=smoke --nologo -v q
done

key="smoke-operator-$RANDOM-$RANDOM"
cat > "$env_file" <<ENV
HOST_IMAGE=platform-host:smoke
HOST_PORT=8080
MIGRATE_IMAGE=platform-migrate:smoke
PLATFORM_API_KEY=$key
PLATFORM_DB_SECRET=smoke-secret-$RANDOM-$RANDOM-$RANDOM
POSTGRES_PASSWORD=smoke-$RANDOM-$RANDOM
PLAT_SITE=localhost
ENV

export PLAT_URL=http://localhost:8080 PLAT_KEY="$key"
plat() { "$root/src/Platform.Cli/bin/Release/net10.0/plat" "$@"; }
wait_healthy() {
  for _ in $(seq 1 120); do curl -fs "$PLAT_URL/health" > /dev/null && return 0; sleep 1; done
  "${compose[@]}" ps -a; "${compose[@]}" logs; return 1
}
hits() { plat pingpong players get compose --json | jq -r .count; }

"${compose[@]}" up -d
wait_healthy
"${compose[@]}" ps -a
status="$(plat status)"; echo "$status"
for m in pingpong directory office telesales; do grep -q "● $m" <<<"$status" || { echo "$m is not running"; exit 1; }; done
grep -q Production <<<"$status"

host_env="$(docker inspect --format '{{range .Config.Env}}{{println .}}{{end}}' "$("${compose[@]}" ps -q host)")"
if grep -qE "POSTGRES_PASSWORD|Username=postgres" <<<"$host_env"; then echo "host can see the admin login"; exit 1; fi
docker exec "$("${compose[@]}" ps -q postgres)" sh -c 'PGPASSWORD="$POSTGRES_PASSWORD" psql -U postgres -At -c "SELECT usename FROM pg_stat_activity WHERE datname IS NOT NULL AND usename <> '"'"'postgres'"'"' GROUP BY 1 ORDER BY 1"'

echo "== over HTTP/3, through Caddy"
docker run --rm --network host alpine/curl-http3 curl -sk --http3-only -o /dev/null -w '%{http_version} %{http_code}\n' https://localhost/health

plat directory ous add corp > /dev/null
echo "Correct-horse-ada" | plat directory users add ada --name "Ada Lovelace" --mail ada@plat.local --ou corp > /dev/null 2>&1
plat office leave request ada --from 2027-02-01 --to 2027-02-02 --kind holiday > /dev/null
campaign="$(plat telesales campaigns add Smoke --json | jq -r .id)"
plat telesales leads add "Buyer" --campaign "$campaign" --phone "+15550100" > /dev/null
plat pingpong players rally compose --hits 10 > /dev/null
[ "$(hits)" = 10 ]

"${compose[@]}" restart host
wait_healthy
[ "$(hits)" = 10 ]
plat office leave list | grep -q ada
plat directory users show ada | grep -q "Ada Lovelace"
echo "after a restart: 10 hits, ada's leave and ada herself are still there"

echo "== restore drill: back up, play on, restore, the extra hits are gone"
export COMPOSE_PROJECT="$project" ENV_FILE="$env_file" BACKUP_DIR="$(mktemp -d)" COMPOSE_FILE="$root/deploy/compose/docker-compose.yaml:$root/deploy/compose/docker-compose.edge.yaml"
"$root/deploy/backup/backup.sh"
plat pingpong players rally compose --hits 5 > /dev/null
[ "$(hits)" = 15 ]
"$root/deploy/backup/restore.sh" "$(ls -1dt "$BACKUP_DIR"/*/ | head -1)"
wait_healthy
[ "$(hits)" = 10 ]
plat office leave list | grep -q ada
echo "after the restore: 10 hits again, ada's leave kept"
rm -rf "$BACKUP_DIR"

if "${compose[@]}" logs 2>&1 | grep -q "libgssapi"; then echo "unexpected libgssapi noise in container logs"; exit 1; fi
echo "compose smoke test passed"
