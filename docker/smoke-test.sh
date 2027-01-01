#!/bin/bash
# Starts the example of compose.yml with the image in XENA_SMP_IMAGE and passwords of its own, and checks it from outside.
# It has its own project name, network and volumes, which it removes again.
set -euo pipefail
cd "$(dirname "$0")"
export HTTPS_PORT=${HTTPS_PORT:-8443} NETWORK=${NETWORK:-172.30.78} SMP_HOST=localhost ADMIN_NAME=admin@example.org ADMIN_PASSWORD='Secret-Pass1' POSTGRES_PASSWORD=smoketest
compose() { docker compose --project-name xena-smp-smoke --env-file /dev/null "$@"; }
url=https://localhost:$HTTPS_PORT
call() { curl --silent --show-error --fail --insecure --noproxy localhost --max-time 20 "$@"; }
finish() {
  code=$?
  if [ $code -ne 0 ]; then
    compose ps --all
    compose logs --tail 60
  fi
  compose down --volumes --timeout 5 > /dev/null 2>&1
  exit $code
}
trap finish EXIT

compose up --detach --quiet-pull
for i in $(seq 60); do
  if call "$url/smp-ready" > /dev/null 2>&1; then break; fi
  sleep 1
done
call "$url/smp-ready"; echo

# both nodes are ready, not only the one that answered
for node in smp1 smp2; do
  for i in $(seq 30); do
    if compose exec -T proxy wget -q -O - "http://$node:8080/smp-ready" > /dev/null 2>&1; then break; fi
    sleep 1
  done
  # on its own, or a failure would be lost
  ready=$(compose exec -T proxy wget -q -O - "http://$node:8080/smp-ready")
  echo "$node $ready"
done

# the proxy takes the nodes in turn: of four calls each gets two
# the web application, and a login made by one node that holds on the other one
call "$url/admin/" | grep -q '<div id="app">'
cookies=$(mktemp)
call -c "$cookies" -H 'X-Xena-Smp: 1' -H 'Content-Type: application/json' -d "{\"userName\":\"$ADMIN_NAME\",\"password\":\"$ADMIN_PASSWORD\"}" "$url/api/session" > /dev/null
for i in 1 2 3 4; do
  call -b "$cookies" "$url/api/overview" > /dev/null
done

# every node has the values in its memory when one of them changes them: unknown, then there, then gone
id=iso6523-actorid-upis::9915:smoke
expect_everywhere() {
  for i in 1 2 3 4; do
    status=$(curl --silent --insecure --noproxy localhost --max-time 20 -o /dev/null -w '%{http_code}' "$url/$id")
    if [ "$status" != "$1" ]; then echo "The service group is answered $status instead of $1."; exit 1; fi
  done
}
expect_everywhere 404
call -b "$cookies" -H 'X-Xena-Smp: 1' -H 'Content-Type: application/json' "$url/api/session" | grep -oP '"id":"\K[^"]+' | head -1 > "$cookies.id"
call -b "$cookies" -H 'X-Xena-Smp: 1' -H 'Content-Type: application/json' -o /dev/null \
  -d "{\"participant\":{\"scheme\":\"iso6523-actorid-upis\",\"value\":\"9915:smoke\"},\"ownerId\":\"$(cat "$cookies.id")\",\"extension\":null,\"customProperties\":[],\"createInSml\":false}" "$url/api/service-groups"
sleep 1 # the announcement is on its way
expect_everywhere 200
call "$url/$id" | grep -q '9915:smoke'
call -o /dev/null -D - -H 'Accept-Encoding: gzip, zstd' "$url/$id" | grep -i '^content-encoding: zstd'
call -b "$cookies" -X DELETE -H 'X-Xena-Smp: 1' "$url/api/service-group?id=$id&deleteInSml=false"
sleep 1
expect_everywhere 404
rm -f "$cookies" "$cookies.id"

# the server does not run as root
user=$(compose exec -T smp1 id -u)
test "$user" != 0

# each has written its log into its own folder
for node in smp1 smp2; do
  compose exec -T $node sh -c 'grep -q "INFO " /app/logs/smp-*.log'
done
echo "The image works."
