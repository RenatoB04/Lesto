# Lesto Helm chart

Deploys Postgres (StatefulSet + 1Gi PVC), Identity, Order (2 replicas), the AI
Orchestrator and the Gateway (NodePort 30080) into a Kubernetes cluster.

## Prerequisites

- [Minikube](https://minikube.sigs.k8s.io/) (docker driver), [Helm](https://helm.sh/) 4 (CI pins v4.3.2; `--force-conflicts` below needs Helm 4, Helm 3 does not have it), `kubectl`
- Docker (only needed to build the local images)

```bash
minikube start --cpus=2 --memory=4096
```

## Install

Once a release is published to the registry, a single command is enough:

```bash
helm install lesto ./chart/lesto -n lesto --create-namespace
```

Until the first release tag is pushed, the `marcobarbosa2209/lesto-*` images in
`values.yaml` do not exist on Docker Hub yet, so build the images locally, load
them into Minikube and use the local overrides:

```bash
bash scripts/minikube-images.sh
helm install lesto ./chart/lesto -n lesto --create-namespace \
  -f deploy/minikube/values-local.yaml
```

`values-local.yaml` uses `lesto-<service>:dev` with `pullPolicy: Never`.

## Gateway URL

```bash
minikube service lesto-gateway -n lesto --url
```

With the docker driver on macOS and Windows, this command stays running while
it opens a tunnel; leave it open in its own terminal and use the printed URL
(`http://127.0.0.1:<port>`). On Windows, test the health endpoint from another
PowerShell terminal, replacing `<port>` with the port in the printed URL:

```powershell
curl.exe "http://127.0.0.1:<port>/health/live"
Invoke-WebRequest "http://127.0.0.1:<port>/health/live"
```

Quick check (seed admin: `admin@example.test` / `local-development-admin-password`):

```bash
URL=http://127.0.0.1:<port>
curl -s -X POST $URL/api/auth/login -H 'Content-Type: application/json' \
  -d '{"email":"admin@example.test","password":"local-development-admin-password"}'
```

## Seeing load balancing

Every Gateway response carries `X-Served-By` (Gateway pod) and Order responses
carry `X-Order-Instance` (Order pod). The Gateway balances per TCP connection to the Order service, and it keeps
upstream connections pooled for up to 30 s, so a burst of requests usually lands
on one Order pod. Sample over a few minutes (a request every 35 s or more) and
compare the `X-Order-Instance` values; the pod is chosen each time the Gateway
opens a new upstream connection, so you may need several samples:

```bash
for i in $(seq 1 10); do
  curl -s -D - -o /dev/null -H "Authorization: Bearer $TOKEN" $URL/api/orders | grep -i x-order-instance
  sleep 35
done
```

`TOKEN` is the `token` field returned by `/api/auth/login`.

## Changing settings

```bash
helm upgrade lesto ./chart/lesto -n lesto -f deploy/minikube/values-local.yaml \
  --set order.replicaCount=3 \
  --set order.resources.limits.cpu=700m \
  --set secrets.JWT_SECRET=<your-secret>
```

Or keep overrides in a file that is never committed:

```bash
helm upgrade lesto ./chart/lesto -n lesto -f deploy/minikube/values-local.yaml -f my-secrets.yaml
```

Changing `orchestrator.llmApiKey` restarts the orchestrator pod (and only it),
because its Secret checksum is part of the pod template. If the orchestrator has
patched Deployments at runtime, add `--force-conflicts` to reclaim those fields
(see "Orchestrator and runtime changes" below).

## Watching pods

```bash
kubectl get pods -n lesto -w
```

## Uninstall

```bash
helm uninstall lesto -n lesto
```

The PVC survives the uninstall, so database data is kept for the next install.
To wipe the data: `kubectl delete pvc -n lesto --all`.

## Troubleshooting

Probes allow 5 s per check (liveness tolerates 6 failures, readiness 3), so a
heavily loaded Minikube node does not restart pods needlessly. If pods still
restart, give Minikube more CPU/memory (`minikube start --cpus=4 --memory=6144`).

## Orchestrator

The orchestrator turns an instruction in natural language into a change on a
Deployment (replicas or resource limits), within the guardrails in
`orchestrator.guardrails`. It needs an LLM API key, which goes only to the
orchestrator pod (never to Order or Identity). The default in `values.yaml` is a
placeholder, so supply a real one at install/upgrade time, either with `--set`:

```bash
helm upgrade --install lesto ./chart/lesto -n lesto -f deploy/minikube/values-local.yaml \
  --set orchestrator.llmApiKey=<your-key>
```

or in an untracked file (`-f my-secrets.yaml`) containing:

```yaml
orchestrator:
  llmApiKey: <your-key>
```

Calling it needs an `Administrador` token, through the Gateway:

```bash
TOKEN=$(curl -s -X POST $URL/api/auth/login -H 'Content-Type: application/json' \
  -d '{"email":"admin@example.test","password":"local-development-admin-password"}' | jq -r .token)

curl -s -X POST $URL/api/orchestrator/commands \
  -H "Authorization: Bearer $TOKEN" -H 'Content-Type: application/json' \
  -d '{"instruction":"scale the order service to 3 replicas"}'
```

Status codes:

| Code | Meaning |
|---|---|
| 200 | Applied: the response has the interpreted action and the result |
| 400 | Empty instruction, or the instruction could not be mapped to a supported action |
| 401 | Missing or invalid token |
| 403 | Valid token, but the user is not `Administrador` |
| 422 | Rejected by the guardrails (target not allowed, replicas or limits above the ceilings) |
| 503 | The cluster (or LLM) call failed; nothing was applied |

## Orchestrator and runtime changes

The AI Orchestrator patches Deployments at runtime (replicas, resource limits),
within the guardrails in `orchestrator.guardrails`. Helm values remain the
source of truth. After the orchestrator has changed something, run
`helm upgrade ... --force-conflicts` to reclaim those fields, which reverts
replicas and resources to what `values.yaml` declares. The `managedFields` of
each Deployment show the `lesto-orchestrator` field manager for its changes.
