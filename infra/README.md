# Infra

В этой папке лежат артефакты для локальной инфраструктуры вокруг Gitea Actions и вспомогательные deployment-ресурсы для окружения приложения.

## Структура

- `gitea-runner/`: образ и compose для контейнера `gitea/act_runner`
- `job-images/dotnet9/`: образ для job-контейнеров с label `dotnet9`
- `openvpn/`: Dockerfile и скрипты для optional OpenVPN sidecar, который подключается через `docker-compose.vpn.yml`

Подробности по VPN-режиму и smoke-check вынесены в `infra/openvpn/README.md`.

## Что за образы и compose в `infra/`

1. `gitea-runner`:
   - это контейнер самого runner;
   - в нём нужен `docker` CLI, чтобы job с label `deploy-host:host` мог выполнять `docker compose`;
   - он использует Docker daemon хоста через `/var/run/docker.sock`.

2. `job-images/dotnet9`:
   - это окружение для build/test job;
   - используется label `dotnet9:docker://local/dotnet-node-docker:9`;
   - в нём нужны `dotnet`, `node`, `git` и утилиты для CI.

3. `openvpn`:
   - это не runner-образ, а runtime sidecar для сервиса `bot`;
   - используется только вместе с `docker-compose.vpn.yml`, когда нужен выход приложения через VPN;
   - ожидает `.env.vpn` и каталог `secrets/openvpn/` с клиентским конфигом OpenVPN.

## Сборка job-образа

Собрать образ для label `dotnet9`:

```bash
docker build -t local/dotnet-node-docker:9 infra/job-images/dotnet9
```

После этого runner сможет запускать job:

```yaml
runs-on: dotnet9
```

## Запуск runner

1. Скопируй `infra/gitea-runner/.env.example` в `infra/gitea-runner/.env`.
2. Заполни URL инстанса, registration token и имя runner.
3. Собери и запусти runner:

```bash
cd infra/gitea-runner
docker compose up -d --build
```

## Labels

Файлы в этой папке рассчитаны на такую конфигурацию labels:

```text
dotnet9:docker://local/dotnet-node-docker:9,deploy-host:host
```

## Важное замечание про deploy-host

`deploy-host:host` в случае контейнерного `act_runner` означает host-режим самого runner-контейнера, а не физического сервера.

Поэтому для deploy job необходимо одновременно:

1. иметь `docker` CLI внутри контейнера runner;
2. пробросить `/var/run/docker.sock`;
3. пробросить `/opt/apps`, если workflow работает с директориями вида `/opt/apps/...`.

Если deployment запускается с `docker-compose.vpn.yml`, на deploy-host дополнительно нужны:

1. `.env.vpn` в директории приложения;
2. `secrets/openvpn/client.ovpn` (или другое имя, указанное в `OPENVPN_CONFIG_FILE`);
3. доступ к `/dev/net/tun` и возможность выдать контейнеру capability `NET_ADMIN`.
