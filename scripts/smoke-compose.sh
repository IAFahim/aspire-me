#!/usr/bin/env bash
# Builds the host and migrate images, starts the committed deploy/compose stack, plays a game
# with the CLI, restarts the host and checks the data survived. Tears everything down at the end.
set -euo pipefail

root="$(cd "$(dirname "$0")/.." && pwd)"
project="pingpong-smoke"
env_file="$(mktemp)"
compose=(docker compose -p "$project" --env-file "$env_file" -f "$root/deploy/compose/docker-compose.yaml")
cleanup() { "${compose[@]}" down -v > /dev/null 2>&1 || true; rm -f "$env_file"; }
trap cleanup EXIT

for p in Host Migrate; do
  lower="$(tr '[:upper:]' '[:lower:]' <<<"$p")"
  dotnet publish "$root/src/PingPong.$p" -c Release -t:PublishContainer \
    -p:ContainerRepository="pingpong-$lower" -p:ContainerImageTag=smoke --nologo -v q
done

admin_key="smoke-$RANDOM"
cat > "$env_file" <<ENV
ADMIN_KEY=$admin_key
HOST_IMAGE=pingpong-host:smoke
HOST_PORT=8080
MIGRATE_IMAGE=pingpong-migrate:smoke
POSTGRES_PASSWORD=smoke-$RANDOM-$RANDOM
PINGPONG_APP_PASSWORD=smoke-app-$RANDOM-$RANDOM
ENV

export PINGPONG_API_URL=http://localhost:8080 PINGPONG_ADMIN_KEY="$admin_key"
cli() { dotnet "$root/src/PingPong.Cli/bin/Release/net10.0/pingpong.dll" "$@"; }
wait_healthy() {
  for _ in $(seq 1 90); do curl -fs "$PINGPONG_API_URL/health" > /dev/null && return 0; sleep 1; done
  "${compose[@]}" ps -a; "${compose[@]}" logs; return 1
}

"${compose[@]}" up -d
wait_healthy
"${compose[@]}" ps -a
info="$(cli ops info)"; echo "$info"; grep -q "Production" <<<"$info"
# The host runs as the app login and never receives the admin password.
host_env="$(docker inspect --format '{{range .Config.Env}}{{println .}}{{end}}' "$("${compose[@]}" ps -q host)")"
grep -q "Username=pingpong_app" <<<"$host_env" || { echo "host is not using pingpong_app"; exit 1; }
if grep -qE "POSTGRES_PASSWORD|Username=postgres" <<<"$host_env"; then echo "host can see the admin login"; exit 1; fi
cli players ping compose -m "from compose"
cli players rally compose -n 9

"${compose[@]}" restart host
wait_healthy
stats="$(cli players get compose)"; echo "$stats"; grep -q "10 hits" <<<"$stats"

echo "== restore drill: back up, play on, restore, the extra hits are gone"
export COMPOSE_PROJECT="$project" ENV_FILE="$env_file" BACKUP_DIR="$(mktemp -d)"
"$root/deploy/backup/backup.sh"
cli players rally compose -n 5
stats="$(cli players get compose)"; echo "$stats"; grep -q "15 hits" <<<"$stats"
"$root/deploy/backup/restore.sh" "$(ls -1t "$BACKUP_DIR"/pingpong-*.dump | head -1)"
wait_healthy
stats="$(cli players get compose)"; echo "$stats"; grep -q "10 hits" <<<"$stats"
rm -rf "$BACKUP_DIR"

if "${compose[@]}" logs 2>&1 | grep -q "libgssapi"; then
  echo "unexpected libgssapi noise in container logs"; exit 1
fi
echo "compose smoke test passed"
