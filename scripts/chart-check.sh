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

helm template demo chart/lesto -n lesto > "$OUT"
assert_has "$OUT" 'DB_HOST: "demo-lesto-postgres"'
assert_has "$OUT" 'IDENTITY_API_URL: "http://demo-lesto-identity:8080"'

helm template lesto chart/lesto -n lesto > "$OUT"
assert_has "$OUT" 'kind: Deployment'
assert_has "$OUT" 'name: lesto-identity'
assert_has "$OUT" 'name: lesto-order'
assert_has "$OUT" 'replicas: 2'
assert_has "$OUT" 'wait-for-postgres'
assert_has "$OUT" 'checksum/config'
assert_has "$OUT" 'checksum/secret'
assert_has "$OUT" 'path: /health/ready'
assert_has "$OUT" 'app.kubernetes.io/component: "order"'

assert_has "$OUT" 'name: lesto-gateway'
assert_has "$OUT" 'type: NodePort'
assert_has "$OUT" 'nodePort: 30080'

assert_has "$OUT" 'timeoutSeconds: 5'
assert_has "$OUT" 'failureThreshold: 6'

# Orchestrator: deployment, least-privilege RBAC and secret isolation.
helm template lesto chart/lesto -n lesto > "$OUT"
assert_has "$OUT" 'kind: Role'
assert_has "$OUT" 'kind: RoleBinding'
assert_has "$OUT" 'serviceAccountName: lesto-orchestrator'
assert_has "$OUT" 'deployments/scale'
assert_has "$OUT" 'Guardrails__MaxReplicas: "5"'
assert_has "$OUT" 'Guardrails__AllowedTargets__2: "order"'
assert_has "$OUT" 'Llm__Model: "claude-opus-5-5"'
assert_has "$OUT" 'orchestrator-cluster__Destinations__destination1__Address: "http://lesto-orchestrator:8080"'
assert_has "$OUT" 'name: lesto-orchestrator-secret'

# Split the render into documents (one file each) on '---'.
DOCS="$(mktemp -d)"
trap 'rm -f "$OUT"; rm -rf "$DOCS"' EXIT
awk -v d="$DOCS" 'BEGIN{n=0} /^---$/{n++; next} {print > (d "/doc" n ".yaml")}' "$OUT"

# LLM_API_KEY only in the orchestrator secret document.
llm_docs=0
for f in "$DOCS"/doc*.yaml; do
  if grep -q 'LLM_API_KEY' "$f"; then
    if grep -qF 'name: lesto-orchestrator-secret' "$f" && grep -q '^kind: Secret' "$f"; then
      llm_docs=$((llm_docs + 1))
    else
      echo "FAIL: LLM_API_KEY found outside lesto-orchestrator-secret ($f)" >&2
      exit 1
    fi
  fi
  if grep -qF 'name: lesto-secret' "$f" && grep -q 'LLM_API_KEY' "$f"; then
    echo "FAIL: LLM_API_KEY inside lesto-secret" >&2
    exit 1
  fi
done
if [ "$llm_docs" -ne 1 ]; then
  echo "FAIL: expected LLM_API_KEY in exactly one document, found $llm_docs" >&2
  exit 1
fi

# The Role must stay least-privilege.
ROLE="$(mktemp)"
for f in "$DOCS"/doc*.yaml; do
  if grep -q '^kind: Role$' "$f"; then cp "$f" "$ROLE"; fi
done
[ -s "$ROLE" ] || { echo "FAIL: no Role document" >&2; exit 1; }
assert_absent "$ROLE" 'delete'
assert_absent "$ROLE" 'create'
assert_absent "$ROLE" 'secrets'
rm -f "$ROLE"

# The orchestrator pod must restart when its secret changes (and only it).
helm template lesto chart/lesto -n lesto > "$OUT"
assert_has "$OUT" 'checksum/orchestrator-secret'
if [ "$(grep -c 'checksum/orchestrator-secret' "$OUT")" -ne 1 ]; then
  echo "FAIL: checksum/orchestrator-secret must appear exactly once (orchestrator only)" >&2
  exit 1
fi
SUM_A="$(helm template lesto chart/lesto -n lesto --set orchestrator.llmApiKey=a | grep 'checksum/orchestrator-secret')"
SUM_B="$(helm template lesto chart/lesto -n lesto --set orchestrator.llmApiKey=b | grep 'checksum/orchestrator-secret')"
if [ -z "$SUM_A" ] || [ "$SUM_A" = "$SUM_B" ]; then
  echo "FAIL: checksum/orchestrator-secret does not change with orchestrator.llmApiKey" >&2
  exit 1
fi

echo "chart-check OK"
