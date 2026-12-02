| Variável | Serviço | Origem | Valor de exemplo |
|---|---|---|---|
| `DB_HOST` | Identity, Order | ConfigMap (calculado pelo chart) | `lesto-postgres` |
| `IDENTITY_API_URL` | Order | ConfigMap (calculado pelo chart) | `http://lesto-identity:8080` |
| `ReverseProxy__Clusters__identity-cluster__Destinations__destination1__Address` | Gateway | ConfigMap (calculado pelo chart) | `http://lesto-identity:8080` |
| `ReverseProxy__Clusters__order-cluster__Destinations__destination1__Address` | Gateway | ConfigMap (calculado pelo chart) | `http://lesto-order:8080` |
| `ReverseProxy__Clusters__order-cluster__LoadBalancingPolicy` | Gateway | ConfigMap | `RoundRobin` |
| `ASPNETCORE_HTTP_PORTS` | Todos | ConfigMap | `8080` |
| `OSRM_BASE_URL` | Order | ConfigMap | `https://router.project-osrm.org` |
| `NOMINATIM_BASE_URL` | Order | ConfigMap | `https://nominatim.openstreetmap.org` |
| `Jwt__Issuer` / `Jwt__Audience` | Gateway, Identity, Order, Orchestrator | ConfigMap | `LestoIdentityService` / `LestoApiGateway` |
| `JWT_SECRET` | Gateway, Identity, Order, Orchestrator | Secret (no orquestrador via `secretKeyRef`) | `(dev)` |
| `POSTGRES_USER` / `POSTGRES_PASSWORD` | Postgres, Identity, Order | Secret | `(dev)` |
| `INTERNAL_API_KEY` | Order | Secret | `(dev)` |
| `LLM_API_KEY` | Orchestrator | Secret próprio (`lesto-orchestrator-secret`, de `orchestrator.llmApiKey`) | `(dev)` |
| `Llm__Model` | Orchestrator | ConfigMap (de `orchestrator.llmModel`) | `claude-opus-5-5` |
| `Guardrails__AllowedTargets__<n>` | Orchestrator | ConfigMap (de `orchestrator.guardrails.allowedTargets`) | `identity`, `gateway`, `order` |
| `Guardrails__MinReplicas` / `Guardrails__MaxReplicas` | Orchestrator | ConfigMap | `1` / `5` |
| `Guardrails__MaxCpuLimit` / `Guardrails__MaxMemoryLimit` | Orchestrator | ConfigMap | `1` / `512Mi` |
| `NAMESPACE` | Orchestrator | `fieldRef` (`metadata.namespace`) no Deployment | `lesto` |
| `ReverseProxy__Clusters__orchestrator-cluster__Destinations__destination1__Address` | Gateway | ConfigMap (calculado pelo chart) | `http://lesto-orchestrator:8080` |
| `ADMIN_*`, `GESTOR_*`, `ESTAFETA_*`, `CLIENTE_*` | Identity | Secret | `(dev)` |

Calculado pelo chart: os endereços de serviço (`DB_HOST`, `IDENTITY_API_URL` e os destinos YARP) são derivados de `<release>-lesto-<componente>` em `templates/configmap.yaml`, por isso acompanham o nome do release (por exemplo `demo-lesto-postgres`) e não estão em `values.config`.

As connection strings (`IDENTITY_CONNECTION_STRING` / `ORDER_CONNECTION_STRING`) foram removidas: nenhum serviço as lê (Identity e Order montam-nas a partir de `DB_HOST` e `POSTGRES_*`) e a cópia da password ficaria desatualizada após `--set secrets.POSTGRES_PASSWORD=...`.

`LLM_API_KEY` já não está no Secret partilhado; vive em `orchestrator.llmApiKey` e é entregue só ao orquestrador (Secret `lesto-orchestrator-secret`), para que os pods Order e Identity nunca a vejam.
