#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."

export PLAT_URL=http://127.0.0.1:5204
export PLAT_KEY=dev-key-0123456789

npm run build
dotnet build src/Platform.Host -c Release
dotnet build src/Platform.Cli -c Release

ASPNETCORE_ENVIRONMENT=Development Platform__ApiKey="$PLAT_KEY" ASPNETCORE_URLS="$PLAT_URL" \
Platform__Orleans__SiloPort=21116 Platform__Orleans__GatewayPort=40005 \
  dotnet run --no-launch-profile --no-build --project src/Platform.Host -c Release > /tmp/plat-screenshots-host.log 2>&1 &
host=$!
trap 'kill $host 2>/dev/null || true' EXIT

for _ in $(seq 60); do curl -fs "$PLAT_URL/health" > /dev/null && break; sleep 1; done

plat=src/Platform.Cli/bin/Release/net10.0/plat
$plat pingpong ops reset-all
$plat pingpong players rally alice --hits 120
$plat pingpong players rally bob --hits 75
$plat pingpong players rally carol --hits 42
$plat pingpong players ping dave -m "first serve"
$plat pingpong players ping alice -m "good game"

BASE_URL="$PLAT_URL" node scripts/screenshots.mjs
