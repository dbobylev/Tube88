# OpenVPN Sidecar

This directory contains the Docker assets for the optional OpenVPN sidecar used by the `bot` service.

## Files

- `Dockerfile`: image with `openvpn`, `iproute2`, and helper scripts
- `start.sh`: starts OpenVPN, captures the original gateway, and enables full-tunnel mode
- `route-up.sh`: restores bypass routes for LAN/private networks and `OLLAMA_BASE_URL`
- `healthcheck.sh`: reports readiness only after the tunnel is up

## Expected secrets layout

Keep local VPN files outside git in `secrets/openvpn/`:

```text
secrets/openvpn/
  client.ovpn
  auth.txt          # optional
  ca.crt            # optional
  client.crt        # optional
  client.key        # optional
```

The entire directory is mounted read-only into the sidecar as `/vpn`, so relative paths inside `client.ovpn` continue to work.

## Runtime behavior

- The OpenVPN container forces a full-tunnel default route with `--redirect-gateway def1`.
- `route-up.sh` restores local bypass routes for RFC1918 networks by default.
- If `OLLAMA_BASE_URL` points to a LAN/private address, the host is resolved and routed outside the tunnel.
- Additional hosts or CIDRs can be bypassed with comma-separated `VPN_BYPASS_HOSTS` and `VPN_BYPASS_CIDRS`.

## Manual smoke-check

Run the VPN override:

```bash
docker compose -f docker-compose.yml -f docker-compose.vpn.yml up -d --build
```

Suggested checks:

```bash
docker compose -f docker-compose.yml -f docker-compose.vpn.yml ps
docker compose -f docker-compose.yml -f docker-compose.vpn.yml logs openvpn
docker compose -f docker-compose.yml -f docker-compose.vpn.yml exec openvpn ip route
docker compose -f docker-compose.yml -f docker-compose.vpn.yml exec bot sh -lc "getent hosts api.telegram.org"
docker compose -f docker-compose.yml -f docker-compose.vpn.yml exec bot sh -lc "yt-dlp --version"
```

If `Ollama__BaseUrl` points to a LAN host, also verify connectivity from the shared VPN namespace:

```bash
docker compose -f docker-compose.yml -f docker-compose.vpn.yml exec openvpn sh -lc "getent hosts host.docker.internal || true"
docker compose -f docker-compose.yml -f docker-compose.vpn.yml exec openvpn sh -lc "ip route"
```
