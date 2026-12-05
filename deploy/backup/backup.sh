#!/usr/bin/env bash
# Dumps the pingpong database from the running Compose stack to deploy/backup/dumps/.
# Schedule it (cron or a systemd timer) and copy the dumps OFF the machine: a backup on the
# same disk is not a backup. Keeps the newest $KEEP dumps locally.
#   deploy/backup/backup.sh            (run from anywhere; uses deploy/compose/.env)
set -euo pipefail

here="$(cd "$(dirname "$0")" && pwd)"
compose_dir="$here/../compose"
out_dir="${BACKUP_DIR:-$here/dumps}"
keep="${KEEP:-14}"
compose=(docker compose --project-directory "$compose_dir" ${COMPOSE_PROJECT:+-p "$COMPOSE_PROJECT"} ${ENV_FILE:+--env-file "$ENV_FILE"})

# The published Postgres service uses scram-sha-256 even on the local socket, so pass the password.
mkdir -p "$out_dir"
file="$out_dir/pingpong-$(date -u +%Y%m%dT%H%M%SZ).dump"
"${compose[@]}" exec -T postgres sh -c 'PGPASSWORD="$POSTGRES_PASSWORD" pg_dump -U postgres -d pingpong --format=custom' > "$file.partial"
mv "$file.partial" "$file"
echo "backup: wrote $file ($(du -h "$file" | cut -f1))"

ls -1t "$out_dir"/pingpong-*.dump 2>/dev/null | tail -n +"$((keep + 1))" | xargs -r rm --
