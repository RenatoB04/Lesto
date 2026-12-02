#!/usr/bin/env bash
# Static checks for the Lesto Helm chart. Add new assertions at the bottom.
set -euo pipefail

cd "$(dirname "$0")/.."

OUT="$(mktemp)"
trap 'rm -f "$OUT"' EXIT

# assert_has <file> <fixed string>: fail unless the string is present.
assert_has() {
  if ! grep -qF -- "$2" "$1"; then
    echo "FAIL: expected to find: $2" >&2
    exit 1
  fi
}

# assert_absent <file> <fixed string>: fail if the string is present.
assert_absent() {
  if grep -qF -- "$2" "$1"; then
    echo "FAIL: expected NOT to find: $2" >&2
    exit 1
  fi
}

helm lint chart/lesto

helm template lesto chart/lesto -n lesto > "$OUT"
assert_has "$OUT" 'DB_HOST: "lesto-postgres"'
assert_has "$OUT" 'IDENTITY_API_URL: "http://lesto-identity:8080"'
assert_has "$OUT" 'ReverseProxy__Clusters__order-cluster__Destinations__destination1__Address: "http://lesto-order:8080"'
assert_has "$OUT" 'ReverseProxy__Clusters__identity-cluster__Destinations__destination1__Address: "http://lesto-identity:8080"'
assert_has "$OUT" 'JWT_SECRET:'
assert_has "$OUT" 'INTERNAL_API_KEY:'
assert_has "$OUT" 'POSTGRES_PASSWORD:'
assert_has "$OUT" 'ADMIN_EMAIL:'
assert_absent "$OUT" 'CONNECTION_STRING'
assert_absent "$OUT" 'LLM_API_KEY'

helm template demo chart/lesto -n lesto > "$OUT"
assert_has "$OUT" 'DB_HOST: "demo-lesto-postgres"'
assert_has "$OUT" 'IDENTITY_API_URL: "http://demo-lesto-identity:8080"'

echo "chart-check OK"
