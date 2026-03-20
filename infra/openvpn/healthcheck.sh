#!/bin/sh
set -eu

RUNTIME_DIR="/tmp/openvpn"
READY_FILE="${RUNTIME_DIR}/vpn.ready"
DEV_FILE="${RUNTIME_DIR}/vpn.dev"

[ -f "${READY_FILE}" ]
[ -f "${DEV_FILE}" ]

VPN_DEV="$(cat "${DEV_FILE}")"
[ -n "${VPN_DEV}" ]

ip link show "${VPN_DEV}" >/dev/null 2>&1
