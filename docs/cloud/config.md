| Variável | Serviço | Destino | Valor de exemplo |
|---|---|---|---|
| `DB_HOST` | Identity, Order | ConfigMap | `lesto-postgres` |
| `IDENTITY_API_URL` | Order | ConfigMap | `http://lesto-identity:8080` |
| `OSRM_BASE_URL` | Order | ConfigMap | `https://router.project-osrm.org` |
| `NOMINATIM_BASE_URL` | Order | ConfigMap | `https://nominatim.openstreetmap.org` |
| `Jwt__Issuer` / `Jwt__Audience` | Gateway, Identity, Order | ConfigMap | `LestoIdentityService` / `LestoApiGateway` |
| `ReverseProxy__Clusters__...__Address` | Gateway | env do Deployment (depende do nome do release) | `http://lesto-order:8080` |
| `JWT_SECRET` | Gateway, Identity, Order | Secret | `(dev)` |
| `POSTGRES_USER` / `POSTGRES_PASSWORD` | Postgres, Identity, Order | Secret | `(dev)` |
| `INTERNAL_API_KEY` | Order | Secret | `(dev)` |
| `ADMIN_*`, `GESTOR_*`, `ESTAFETA_*`, `CLIENTE_*` | Identity | Secret | `(dev)` |