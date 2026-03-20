FROM debian:bookworm-slim

RUN apt-get update \
    && apt-get install -y --no-install-recommends openvpn iproute2 iputils-ping ca-certificates \
    && rm -rf /var/lib/apt/lists/*

COPY infra/openvpn/start.sh /opt/openvpn/start.sh
COPY infra/openvpn/route-up.sh /opt/openvpn/route-up.sh
COPY infra/openvpn/healthcheck.sh /opt/openvpn/healthcheck.sh

RUN chmod 755 /opt/openvpn/start.sh /opt/openvpn/route-up.sh /opt/openvpn/healthcheck.sh

ENTRYPOINT ["/opt/openvpn/start.sh"]
