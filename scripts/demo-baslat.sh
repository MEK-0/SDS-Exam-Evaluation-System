#!/usr/bin/env bash
# Ayrı bir "sds-demo" yığını kurup demo verisini tohumlar; --sifirla yalnız bu yığının verisini siler.
set -euo pipefail
cd "$(dirname "$0")/.."

vars=".demo/vars"
if [ ! -f "$vars" ]; then
  mkdir -p .demo
  (
    umask 077
    {
      echo "POSTGRES_PASSWORD=$(openssl rand -hex 24)"
      echo "Jwt__Key=$(openssl rand -hex 32)"
      echo "Bootstrap__AdminUsername=demo.yonetici@sds.local"
      echo "Bootstrap__AdminPassword=$(openssl rand -hex 16)"
      echo "SDS_DEMO_PASSWORD=Demo-$(openssl rand -hex 8)"
      echo "SDS_WEB_PORT=8088"
    } > "$vars"
  )
fi

node scripts/demo/anonimlestir.mjs
compose=(docker compose -p sds-demo --env-file "$vars" -f docker-compose.yml -f docker-compose.demo.yml --profile demo)

if [ "${1:-}" = "--sifirla" ]; then
  "${compose[@]}" down -v
fi

"${compose[@]}" up --build -d --wait postgres api web
"${compose[@]}" run --rm demo-seed
echo "Demo hazır. Adres, kullanıcı ve şifre: $vars"
