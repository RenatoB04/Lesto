# Lesto Helm chart

Deploys Postgres (StatefulSet + 1Gi PVC), Identity, Order (2 replicas) and the
Gateway (NodePort 30080) into a Kubernetes cluster.

## Prerequisites

- [Minikube](https://minikube.sigs.k8s.io/) (docker driver), [Helm](https://helm.sh/) 3.x/4.x, `kubectl`
- Docker (only needed to build the local images)

```bash
minikube start --cpus=2 --memory=4096
```

## Install

Once a release is published to the registry, a single command is enough:

```bash
helm install lesto ./chart/lesto -n lesto --create-namespace
```

Until then the `utilizador/lesto-*` images in `values.yaml` do not exist, so
build the images locally, load them into Minikube and use the local overrides:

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

On macOS with the docker driver this command stays running (it opens a
tunnel); leave it open in its own terminal and use the printed URL
(`http://127.0.0.1:<port>`).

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

## Orchestrator and runtime changes

The AI Orchestrator patches Deployments at runtime (replicas, resource limits),
within the guardrails in `orchestrator.guardrails`. Helm values remain the
source of truth. After the orchestrator has changed something, run
`helm upgrade ... --force-conflicts` to reclaim those fields, which reverts
replicas and resources to what `values.yaml` declares. The `managedFields` of
each Deployment show the `lesto-orchestrator` field manager for its changes.
