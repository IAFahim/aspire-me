#!/usr/bin/env bash
# HTTP/3 at the edge: Postgres in Docker, the host in Production on loopback, Caddy in front of it with deploy/caddy/Caddyfile, a QUIC-only client.
set -euo pipefail
cd "$(dirname "$0")/.."

url=http://127.0.0.1:5240
pg=55470
export PLATFORM_DB_SECRET=h3-check-secret-0123456789
dotnet build Platform.slnx -c Release > /dev/null
docker rm -f plat-caddy pg-h3 > /dev/null 2>&1 || true
docker run -d --name pg-h3 -e POSTGRES_PASSWORD=adminpw -p 127.0.0.1:$pg:5432 postgres:18.6 > /dev/null
for _ in $(seq 60); do docker exec pg-h3 pg_isready -q -U postgres -h 127.0.0.1 && break; sleep 1; done
sleep 2
dotnet run --project src/Platform.Migrate -c Release --no-build -- "Host=127.0.0.1;Port=$pg;Username=postgres;Password=adminpw" > /dev/null
(cd src/Platform.Host && exec env "ConnectionStrings__platform-server=Host=127.0.0.1;Port=$pg" ASPNETCORE_ENVIRONMENT=Production Platform__ApiKey=h3-check-key-0123456789 ASPNETCORE_URLS=$url \
  Platform__Orleans__SiloPort=21170 Platform__Orleans__GatewayPort=40060 ./bin/Release/net10.0/Platform.Host) > /tmp/plat-h3-host.log 2>&1 &
host=$!
trap 'kill -9 $host 2>/dev/null || true; docker rm -f plat-caddy pg-h3 > /dev/null 2>&1 || true' EXIT
for _ in $(seq 90); do curl -fs "$url/health" > /dev/null && break; sleep 1; done

docker run -d --name plat-caddy --network host -e PLAT_TLS_PORT=8443 -e PLAT_UPSTREAM=127.0.0.1:5240 \
  -v "$PWD/deploy/caddy/Caddyfile:/etc/caddy/Caddyfile:ro" caddy:2 > /dev/null
sleep 3

h3() { docker run --rm --network host alpine/curl-http3 curl -sk --http3-only "$@"; }
echo "\$ curl --http3-only -I https://localhost:8443/health"
h3 -I https://localhost:8443/health | grep -iE '^(HTTP|server|via|alt-svc)'
echo "\$ curl --http3-only https://localhost:8443/api/sign-in"
h3 https://localhost:8443/api/sign-in; echo
echo "\$ curl --http2 -I https://localhost:8443/   # what a browser sees first: an Alt-Svc offer of h3"
docker run --rm --network host alpine/curl-http3 curl -sk --http2 -I https://localhost:8443/ | grep -iE '^(HTTP|alt-svc)'
