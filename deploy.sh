#!/usr/bin/env bash
set -e

git pull
sudo docker compose build
sudo docker compose up -d
