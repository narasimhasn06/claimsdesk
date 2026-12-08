#!/usr/bin/env bash
# Starts the three services on 127.0.0.1 and the gateway on Render's public port.
# If any of them stops, the container stops too, and Render starts it again.
set -euo pipefail

start() {   # folder, address, dll
  (cd "/app/$1" && ASPNETCORE_URLS="$2" exec dotnet "$3") &
}

start claims        http://127.0.0.1:8081 ClaimsDesk.Claims.Api.dll
start documents     http://127.0.0.1:8082 ClaimsDesk.Documents.Api.dll
start notifications http://127.0.0.1:8083 ClaimsDesk.Notifications.Api.dll
start payments      http://127.0.0.1:8084 ClaimsDesk.Payments.Api.dll
sleep 5    # let the services apply their migrations before the gateway seeds users
start gateway       "http://0.0.0.0:${PORT:-10000}" ClaimsDesk.Gateway.dll

wait -n || true
echo "A ClaimsDesk process stopped; exiting so Render restarts the container." >&2
exit 1