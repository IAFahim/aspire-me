#!/usr/bin/env bash
# Publishes the spike host and CLI as Native AOT and checks the claims in ../README.md.
# Usage: spikes/modular-host/scripts/smoke.sh   (from anywhere; needs the .NET 10 SDK and clang)
set -euo pipefail
here="$(cd "$(dirname "$0")/.." && pwd)"
out="$(mktemp -d)"
port=5200
url="http://127.0.0.1:$port"
pid=""
cleanup() { [[ -n "$pid" ]] && kill "$pid" 2>/dev/null || true; rm -rf "$out"; }
trap cleanup EXIT

echo "== publish (Native AOT, warnings are errors)"
dotnet publish "$here/src/Platform.Host" -c Release -o "$out/host" -warnaserror -nologo -v q
dotnet publish "$here/src/Platform.Cli" -c Release -o "$out/cli" -warnaserror -nologo -v q
ls -l "$out/host/Platform.Host" "$out/cli/plat" | awk '{print $5, $9}'

start_host() {
  ASPNETCORE_URLS="$url" "$out/host/Platform.Host" "$@" > "$out/host.log" 2>&1 &
  pid=$!
  for _ in $(seq 1 50); do curl -sf "$url/health" > /dev/null && return 0; kill -0 "$pid" 2>/dev/null || return 1; sleep 0.1; done
  return 1
}
stop_host() { kill "$pid" 2>/dev/null || true; wait "$pid" 2>/dev/null || true; pid=""; }

export PLAT_API_URL="$url"
plat="$out/cli/plat"

echo "== all modules: module-owned commands, Office calls Shop through its facade"
start_host
"$plat" shop list | tee "$out/list.txt"
grep -q paddle "$out/list.txt"
"$plat" office expense paddle -q 2 | tee "$out/expense.txt"
grep -q "49.80" "$out/expense.txt"
if "$plat" office expense nope 2> "$out/err.txt"; then echo "FAIL: unknown sku accepted"; exit 1; fi
grep -q "Shop has no product" "$out/err.txt" || { cat "$out/err.txt"; echo "FAIL: no validation problem"; exit 1; }
rss_kb=$(awk '/VmRSS/ {print $2}' "/proc/$pid/status")
echo "host RSS: $((rss_kb / 1024)) MB"
stop_host

echo "== Platform:Modules=shop: office routes are gone"
start_host --Platform:Modules=shop
code=$(curl -s -o /dev/null -w '%{http_code}' -X POST "$url/office/expenses" -H 'content-type: application/json' -d '{"sku":"paddle","quantity":1}')
[[ "$code" == "404" ]] || { echo "FAIL: expected 404, got $code"; exit 1; }
"$plat" shop list > /dev/null
stop_host

echo "== Platform:Modules=office without shop: refuses to start (dependency checked at startup)"
if start_host --Platform:Modules=office; then echo "FAIL: host started without Office's dependency"; exit 1; fi
grep -q "IShopCatalog" "$out/host.log"
pid=""

echo "PASS"
