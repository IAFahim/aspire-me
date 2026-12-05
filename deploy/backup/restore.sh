#!/usr/bin/env bash
# Restores a dump made by backup.sh into the Compose stack's pingpong database.
# Restores happen only with silos stopped: grains cache state in memory, so restoring under a
# running host would serve stale data or hit ETag conflicts. This script stops the host first
# and refuses to continue if it is still running.
#   deploy/backup/restore.sh deploy/backup/dumps/pingpong-20261205T080000Z.dump
set -euo pipefail

dump="${1:?usage: restore.sh <dump file>}"
[ -f "$dump" ] || { echo "restore: no such file: $dump"; exit 2; }
here="$(cd "$(dirname "$0")" && pwd)"
compose_dir="$here/../compose"
compose=(docker compose --project-directory "$compose_dir" ${COMPOSE_PROJECT:+-p "$COMPOSE_PROJECT"} ${ENV_FILE:+--env-file "$ENV_FILE"})

echo "restore: stopping host"
"${compose[@]}" stop host
if [ -n "$("${compose[@]}" ps --status running -q host)" ]; then
  echo "restore: host is still running, refusing to restore"; exit 1
fi

echo "restore: restoring $dump"
"${compose[@]}" exec -T postgres sh -c 'PGPASSWORD="$POSTGRES_PASSWORD" pg_restore -U postgres -d pingpong --clean --if-exists --single-transaction' < "$dump"

# Re-run the migrate step: it re-applies role ownership and the app login's grants (a dump taken before the
# app login existed has neither) and brings an older dump up to the current schema.
echo "restore: re-running migrate"
"${compose[@]}" run --rm --no-deps migrate

echo "restore: starting host"
"${compose[@]}" start host
echo "restore: done"
