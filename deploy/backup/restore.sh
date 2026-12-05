#!/usr/bin/env bash
# Restores a folder written by backup.sh: every <database>.dump in it, into the Compose stack.
# Restores happen only with the host stopped: grains cache state in memory, so restoring under a running host
# would serve stale data or hit ETag conflicts. This script stops the host first and refuses to continue if it
# is still running.
#   deploy/backup/restore.sh deploy/backup/dumps/20261205T080000Z
set -euo pipefail

folder="${1:?usage: restore.sh <backup folder>}"
[ -d "$folder" ] || { echo "restore: no such folder: $folder"; exit 2; }
ls "$folder"/*.dump > /dev/null 2>&1 || { echo "restore: no .dump files in $folder"; exit 2; }
here="$(cd "$(dirname "$0")" && pwd)"
compose_dir="$here/../compose"
compose=(docker compose --project-directory "$compose_dir" ${COMPOSE_PROJECT:+-p "$COMPOSE_PROJECT"} ${ENV_FILE:+--env-file "$ENV_FILE"})

echo "restore: stopping host"
"${compose[@]}" stop host
if [ -n "$("${compose[@]}" ps --status running -q host)" ]; then
  echo "restore: host is still running, refusing to restore"; exit 1
fi

for dump in "$folder"/*.dump; do
  db="$(basename "$dump" .dump)"
  echo "restore: $db"
  "${compose[@]}" exec -T postgres sh -c "PGPASSWORD=\"\$POSTGRES_PASSWORD\" psql -U postgres -qc 'CREATE DATABASE \"$db\"' 2> /dev/null || true"
  "${compose[@]}" exec -T postgres sh -c "PGPASSWORD=\"\$POSTGRES_PASSWORD\" pg_restore -U postgres -d $db --clean --if-exists --single-transaction" < "$dump"
done

# Migrate again: it re-applies ownership, the app logins' passwords and grants, and brings an older dump up to the
# current schema.
echo "restore: re-running migrate"
"${compose[@]}" run --rm --no-deps migrate

echo "restore: starting host"
"${compose[@]}" start host
echo "restore: done"
