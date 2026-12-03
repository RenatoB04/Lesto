# Chart Helm do Lesto

Este chart instala o Gateway, os serviços Identity e Order e uma instância
PostgreSQL. Os nomes predefinidos da ConfigMap e dos serviços assumem o release
`lesto`; use esse nome para que os endereços internos (`lesto-postgres`,
`lesto-identity` e `lesto-order`) coincidam com a configuração.

## Pré-requisitos

Instale Docker, Minikube, `kubectl` e Helm. A partir da raiz do repositório,
inicie um cluster Minikube limpo:

```shell
minikube start --cpus 2 --memory=4096
```

O chart cria o PostgreSQL, as bases `identitydb` e `orderdb`, os Services e a
ConfigMap/Secret necessários. O Minikube fornece armazenamento persistente para
o PVC do PostgreSQL. Os serviços Identity e Order aguardam o PostgreSQL antes
de arrancar; não é necessário criar manualmente as bases ou os recursos.

## Imagens locais

Antes de as imagens estarem publicadas no Docker Hub, construa-as a partir da
raiz do repositório:

```shell
docker build -t utilizador/lesto-gateway:latest .\src\ApiGateway
docker build -t utilizador/lesto-identity:latest .\src\IdentityService
docker build -t utilizador/lesto-order:latest .\src\OrderService
```

Carregue as três imagens no Minikube:

```shell
minikube image load utilizador/lesto-gateway:latest
minikube image load utilizador/lesto-identity:latest
minikube image load utilizador/lesto-order:latest
```

Os valores predefinidos usam `image.pullPolicy: IfNotPresent`, por isso o
Kubernetes usa as imagens já carregadas. Depois de as imagens serem publicadas
no Docker Hub, serão obtidas automaticamente quando não existirem no Minikube.
`utilizador` é o namespace de exemplo; substitua-o pelo namespace usado na
publicação das imagens, se for diferente.

## Instalação

Instale o chart com um só comando:

```shell
helm install lesto ./chart/lesto -n lesto --create-namespace
```

Acompanhe o arranque dos Pods:

```shell
kubectl get pods -n lesto -w
```

## URL do Gateway

Obtenha o URL local do Service NodePort:

```shell
minikube service lesto-gateway -n lesto --url
```

Use o host e a porta do URL devolvido para verificar o endpoint de saúde
(substitua o exemplo pelo URL mostrado no seu terminal):

```shell
curl.exe "http://127.0.0.1:PORT/health/live"
```

## Personalização

Os valores também podem ser alterados com `helm upgrade --install`. Por
exemplo, para ajustar réplicas, recursos e substituir os segredos locais:

```shell
helm upgrade --install lesto ./chart/lesto -n lesto --create-namespace --set order.replicaCount=3 --set order.resources.limits.cpu=500m --set order.resources.limits.memory=512Mi --set secrets.JWT_SECRET=replace-with-a-random-secret --set secrets.POSTGRES_PASSWORD=replace-with-a-strong-password
```

Os segredos predefinidos em `values.yaml` destinam-se apenas a desenvolvimento.
Substitua-os por valores fortes antes de qualquer utilização fora do ambiente
local.

## Desinstalação

Remova o release:

```shell
helm uninstall lesto -n lesto
```

O PVC do PostgreSQL persiste após a desinstalação. Para apagar também os dados,
remova-o manualmente:

```shell
kubectl delete pvc postgres-data-lesto-postgres-0 -n lesto
```
