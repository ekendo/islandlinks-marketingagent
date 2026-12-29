#!/bin/sh
set -eu
fixture=$1
evidence=$2
base=http://127.0.0.1:5089
mkdir -p "$evidence"
trap 'docker compose logs > "$evidence/compose.log"; docker compose down' EXIT

# Seed while the services are stopped using an actual PR #4 SQLite database.
./scripts/data.sh restore "$fixture"
docker compose up -d --wait --no-build --pull never
curl -fsS "$base/health"
curl -fsS "$base/ready"
curl -fsS "$base/" | grep -q '<ma-app>'
test "$(curl -s -o /dev/null -w '%{http_code}' -H 'Host: invalid.example' "$base/ready")" = 403
test "$(curl -s -o /dev/null -w '%{http_code}' -X POST "$base/api/v1/campaigns")" = 403

test "$(curl -s -o /dev/null -D "$evidence/cross-origin-headers.txt" -w '%{http_code}' \
    -X OPTIONS -H 'Origin: https://external.invalid' -H 'Access-Control-Request-Method: POST' \
    -H 'Access-Control-Request-Headers: X-MarketingAgent-Local' "$base/api/v1/campaigns")" = 403
if grep -iq '^Access-Control-Allow-Origin:' "$evidence/cross-origin-headers.txt"; then exit 1; fi

capture() {
    prefix=$1
    curl -fsS "$base/api/v1/catalog" > "$evidence/$prefix.catalog.json"
    curl -fsS "$base/api/v1/campaigns" > "$evidence/$prefix.campaigns.json"
    curl -fsS "$base/api/v1/ledger" > "$evidence/$prefix.sales.json"
    id=$(python3 -c 'import json,sys; print(json.load(open(sys.argv[1]))[0]["saleId"])' "$evidence/$prefix.sales.json")
    curl -fsS "$base/api/v1/ledger/$id" > "$evidence/$prefix.ledger.json"
    id=$(python3 -c 'import json,sys; r=json.load(open(sys.argv[1]))[0]; assert r["approved"]; print(r["id"])' "$evidence/$prefix.campaigns.json")
    curl -fsS -X POST -H 'X-MarketingAgent-Local: 1' "$base/api/v1/campaigns/$id/export?revision=1" > "$evidence/$prefix.campaign.zip"
}

capture upgrade
./scripts/data.sh backup "$evidence/synthetic.backup"
docker compose down
docker compose up -d --wait --no-build --pull never
capture restart
docker compose stop
./scripts/data.sh restore "$evidence/synthetic.backup"
docker compose up -d --wait --no-build --pull never
capture restored
for item in catalog.json campaigns.json sales.json ledger.json campaign.zip; do
    cmp "$evidence/upgrade.$item" "$evidence/restart.$item"
    cmp "$evidence/upgrade.$item" "$evidence/restored.$item"
done
printf '%s\n' 'Compose health, host and write guards, populated PR #5 upgrade, restart and backup/restore passed.' | tee "$evidence/compose-smoke.txt"
