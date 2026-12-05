#!/usr/bin/env bash
# Dumps every platform database from the running Compose stack into one stamped folder under deploy/backup/dumps/.
# Schedule it (cron or a systemd timer) and copy the dumps OFF the machine: a backup on the same disk is not a
# backup. Keeps the newest $KEEP folders locally.
#   deploy/backup/backup.sh            (run from anywhere; uses deploy/compose/.env)
set -euo pipefail

here="$(cd "$(dirname "$0")" && pwd)"
compose_dir="$here/../compose"
out_dir="${BACKUP_DIR:-$here/dumps}"
keep="${KEEP:-14}"
compose=(docker compose --project-directory "$compose_dir" ${COMPOSE_PROJECT:+-p "$COMPOSE_PROJECT"} ${ENV_FILE:+--env-file "$ENV_FILE"})
pg() { "${compose[@]}" exec -T postgres sh -c "PGPASSWORD=\"\$POSTGRES_PASSWORD\" $1"; }

stamp="$(date -u +%Y%m%dT%H%M%SZ)"
mkdir -p "$out_dir/$stamp.partial"
databases="$(pg "psql -U postgres -At -c \"SELECT datname FROM pg_database WHERE datname NOT IN ('postgres','template0','template1') ORDER BY 1\"")"
for db in $databases; do
  pg "pg_dump -U postgres -d $db --format=custom" > "$out_dir/$stamp.partial/$db.dump"
done
mv "$out_dir/$stamp.partial" "$out_dir/$stamp"
echo "backup: wrote $out_dir/$stamp ($(echo $databases | wc -w) databases, $(du -sh "$out_dir/$stamp" | cut -f1))"

ls -1dt "$out_dir"/*/ 2>/dev/null | grep -v '\.partial/$' | tail -n +"$((keep + 1))" | xargs -r rm -r --
