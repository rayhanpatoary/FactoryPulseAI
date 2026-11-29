#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/../.."

mkdir -p .local/containers
tls_dir=$(mktemp -d "$(pwd)/.local/containers/smoke.XXXXXXXX")
project="factorypulse-smoke-${tls_dir##*.}"
project=${project,,}
compose=(docker compose -f compose.yaml --env-file .env.example -p "$project")

cleanup() {
    local result=$?
    if (( result != 0 )); then
        "${compose[@]}" ps -a || true
        "${compose[@]}" logs --tail 50 || true
    fi
    "${compose[@]}" down --volumes || result=1
    rm -f -- "$tls_dir/localhost.key" "$tls_dir/localhost.pem"
    rmdir -- "$tls_dir"
    exit "$result"
}
trap cleanup EXIT

MSYS2_ARG_CONV_EXCL=/CN= openssl req -x509 -newkey rsa:2048 -noenc -days 1 -subj /CN=localhost \
    -addext subjectAltName=DNS:localhost,IP:127.0.0.1 \
    -keyout "$tls_dir/localhost.key" -out "$tls_dir/localhost.pem" 2>/dev/null
# The host directory is private. The unprivileged Linux UID needs to read the mounted test key.
chmod 0644 "$tls_dir/localhost.key" "$tls_dir/localhost.pem"
export FACTORYPULSE_TLS_DIR="$tls_dir"
if command -v cygpath >/dev/null; then
    FACTORYPULSE_TLS_DIR=$(cygpath -m "$tls_dir")
fi
export NODE_EXTRA_CA_CERTS="$FACTORYPULSE_TLS_DIR/localhost.pem"
export FACTORYPULSE_WEB_PORT="${FACTORYPULSE_SMOKE_PORT:-18443}"
export FACTORYPULSE_BACKEND_SUBNET=172.30.74.0/28 FACTORYPULSE_PROXY_ADDRESS=172.30.74.2
export FACTORYPULSE_BACKEND_POOL=172.30.74.8/29
export FACTORYPULSE_ENVIRONMENT=Production FACTORYPULSE_ALLOWED_HOSTS=localhost
export FACTORYPULSE_SIMULATION_ENABLED=true FACTORYPULSE_REALTIME_ENABLED=true
export FACTORYPULSE_SAMPLING_INTERVAL=00:00:01 FACTORYPULSE_PERSISTENCE_INTERVAL=00:00:05
export FACTORYPULSE_REALTIME_ALLOW_PRODUCTION=true FACTORYPULSE_SESSION_MINUTES=7
export FACTORYPULSE_DATABASE_PATH=/var/lib/factorypulse/data/smoke.db
export FACTORYPULSE_LOG_LEVEL=Warning
# Keep the database override as a Linux path when Git Bash launches docker.exe.
export MSYS2_ENV_CONV_EXCL=FACTORYPULSE_DATABASE_PATH

"${compose[@]}" config --quiet
"${compose[@]}" build
for service in api web; do
    image="$project-$service"
    user=$(docker image inspect --format '{{.Config.User}}' "$image")
    [[ -n "$user" && "$user" != 0 && "$user" != root ]]
    if docker image inspect --format '{{range .Config.Env}}{{println .}}{{end}}' "$image" |
        grep -Ei '^[^=]*(PASSWORD|SECRET|TOKEN|PRIVATE_KEY)[^=]*='; then
        echo "Unexpected credential variable in the image configuration" >&2
        exit 1
    fi
done
"${compose[@]}" run --rm --no-deps api migrate-database
"${compose[@]}" run --rm --no-deps api check-database
password="Smoke-$(openssl rand -hex 16)-A1"
printf '%s\n' "$password" | "${compose[@]}" run --rm --no-deps -T api provision-user smoke-user Viewer
started=$SECONDS
"${compose[@]}" up -d --wait --wait-timeout 90
echo "Both services became healthy in $((SECONDS - started)) seconds."
printf '%s\n' "$password" | node tests/containers/smoke.mjs "$project"
unset password
web_logs=$("${compose[@]}" logs --no-color web)
if grep -Eq '/hubs/monitoring[^[:space:]]*\?' <<< "$web_logs"; then
    echo "Nginx logged a SignalR query string" >&2
    exit 1
fi
docker image ls --format '{{.Repository}} {{.Size}}' "$project-api"
docker image ls --format '{{.Repository}} {{.Size}}' "$project-web"
sleep 5
echo "Container resource snapshot with simulation enabled and no connected client:"
docker stats --no-stream --format '{{.Name}} {{.CPUPerc}} {{.MemUsage}}' $("${compose[@]}" ps -q)
"${compose[@]}" stop
for id in $("${compose[@]}" ps -aq); do
    test "$(docker inspect --format '{{.State.ExitCode}}' "$id")" = 0
done
echo "Both services shut down with exit code 0."
