#!/usr/bin/env bash
set -e

if [ -f .env.vpn ]; then
  set -a
  # shellcheck disable=SC1091
  . ./.env.vpn
  set +a
fi

git pull

compose_files=(-f docker-compose.yml)

if [ "${ENABLE_OPENVPN:-0}" = "1" ]; then
  compose_files+=(-f docker-compose.vpn.yml)
fi

sudo docker compose "${compose_files[@]}" build
sudo docker compose "${compose_files[@]}" up -d
