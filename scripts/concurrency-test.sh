#!/usr/bin/env bash
# Concurrency test for BR-11 / NFR-03: many students try to take the last seats of one section at the same time.
# Needs: curl, jq, a running API with demo data, and a relaxed sign-up rate limit for the test, e.g.
#   RateLimiting__AuthPerMinute=1000 RateLimiting__GeneralPerMinute=5000 dotnet run --project src/UniPlan.API
# Usage: scripts/concurrency-test.sh [API_BASE] [STUDENTS] [CAPACITY]
set -euo pipefail

API="${1:-http://localhost:5080/api/v1}"
N="${2:-30}"
CAP="${3:-5}"
ADMIN_EMAIL="${ADMIN_EMAIL:-admin@uni.edu}"
ADMIN_PASSWORD="${ADMIN_PASSWORD:-Admin@UniPlan2026}"
PASS="Concur1Test"
RUN="$(date +%s)"

post() { curl -s -X POST "$API$1" -H "Content-Type: application/json" ${3:+-H "Authorization: Bearer $3"} -d "$2"; }

echo "1) Admin login"
ADMIN=$(post /auth/login "{\"email\":\"$ADMIN_EMAIL\",\"password\":\"$ADMIN_PASSWORD\",\"portal\":\"staff\"}" | jq -r .data.accessToken)
[ "$ADMIN" != "null" ] || { echo "Admin login failed"; exit 1; }

echo "2) Pick section A of H101 (semester-1 course, no prerequisites) and set capacity to $CAP"
SECTION=$(curl -s "$API/admin/sections" -H "Authorization: Bearer $ADMIN" \
  | jq -r '.data[] | select(.courseCode=="H101" and .section.name=="A") | .section.id')
[ -n "$SECTION" ] || { echo "Section not found (is Fall 2026 current?)"; exit 1; }
ENROLLED=$(curl -s "$API/admin/sections/$SECTION" -H "Authorization: Bearer $ADMIN" | jq -r .data.section.enrolled)
curl -s -X PATCH "$API/admin/sections/$SECTION/capacity" -H "Authorization: Bearer $ADMIN" -H "Content-Type: application/json" \
  -d "{\"capacity\":$((ENROLLED + CAP))}" > /dev/null

echo "3) Create and log in $N students"
TOKENS=()
for i in $(seq 1 "$N"); do
  EMAIL="load$RUN-$i@uni.edu"
  post /auth/register "{\"fullName\":\"Load $i\",\"email\":\"$EMAIL\",\"password\":\"$PASS\",\"confirmPassword\":\"$PASS\"}" > /dev/null
  TOKENS+=("$(post /auth/login "{\"email\":\"$EMAIL\",\"password\":\"$PASS\"}" | jq -r .data.accessToken)")
done

echo "4) Fire $N registrations at the same time"
TMP=$(mktemp -d)
for i in "${!TOKENS[@]}"; do
  ( curl -s -o /dev/null -w "%{http_code}\n" -X POST "$API/registrations" -H "Content-Type: application/json" \
      -H "Authorization: Bearer ${TOKENS[$i]}" -d "{\"sectionId\":$SECTION}" > "$TMP/$i" ) &
done
wait
OK=$(cat "$TMP"/* | grep -c '^201$' || true)
REJECTED=$(cat "$TMP"/* | grep -c '^422$' || true)
FINAL=$(curl -s "$API/admin/sections/$SECTION" -H "Authorization: Bearer $ADMIN" | jq '.data.section | {capacity, enrolled}')

echo "   201 Created: $OK   422 Rejected: $REJECTED"
echo "   Section now: $FINAL"
if [ "$OK" -eq "$CAP" ] && [ "$(echo "$FINAL" | jq '.enrolled <= .capacity')" = "true" ]; then
  echo "PASS: exactly $CAP seats were taken; no overbooking."
else
  echo "FAIL: expected exactly $CAP successful registrations."; exit 1
fi
