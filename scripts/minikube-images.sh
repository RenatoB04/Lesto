#!/usr/bin/env bash
# Build the Lesto service images locally and load them into Minikube.
set -euo pipefail

ROOT="$(cd "$(dirname "$0")/.." && pwd)"
cd "$ROOT"

build_and_load() {
  local image="$1" dir="$2"
  if [ ! -d "$dir" ]; then
    echo "Skipping $image: $dir not found"
    return 0
  fi
  echo "Building $image from $dir"
  docker build -t "$image" "$dir"
  minikube image load "$image"
}

build_and_load lesto-gateway:dev src/ApiGateway
build_and_load lesto-identity:dev src/IdentityService
build_and_load lesto-order:dev src/OrderService
build_and_load lesto-orchestrator:dev src/OrchestratorService
