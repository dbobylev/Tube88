#!/bin/sh
set -eu

CONFIG_DIR="/vpn"
CONFIG_FILE="${OPENVPN_CONFIG_FILE:-client.ovpn}"
CONFIG_PATH="${CONFIG_DIR}/${CONFIG_FILE}"
RUNTIME_DIR="/tmp/openvpn"

mkdir -p "${RUNTIME_DIR}"
rm -f "${RUNTIME_DIR}/vpn.ready" "${RUNTIME_DIR}/vpn.dev"

if [ ! -f "${CONFIG_PATH}" ]; then
    echo "OpenVPN config file not found: ${CONFIG_PATH}" >&2
    echo "Place your client config under ${CONFIG_DIR}." >&2
    exit 1
fi

ORIGINAL_GATEWAY="$(ip route show default | awk '/default/ { print $3; exit }')"
ORIGINAL_DEV="$(ip route show default | awk '/default/ { print $5; exit }')"

if [ -z "${ORIGINAL_GATEWAY}" ] || [ -z "${ORIGINAL_DEV}" ]; then
    echo "Unable to determine the original default gateway before starting OpenVPN." >&2
    exit 1
fi

set -- \
    --cd "${CONFIG_DIR}" \
    --config "${CONFIG_FILE}" \
    --auth-nocache \
    --redirect-gateway def1 \
    --script-security 2 \
    --route-up /opt/openvpn/route-up.sh \
    --up-restart \
    --setenv ORIGINAL_GATEWAY "${ORIGINAL_GATEWAY}" \
    --setenv ORIGINAL_DEV "${ORIGINAL_DEV}"

if [ -n "${OPENVPN_AUTH_FILE:-}" ]; then
    case "${OPENVPN_AUTH_FILE}" in
        /*) AUTH_FILE="${OPENVPN_AUTH_FILE}" ;;
        *) AUTH_FILE="${CONFIG_DIR}/${OPENVPN_AUTH_FILE}" ;;
    esac

    set -- "$@" --auth-user-pass "${AUTH_FILE}"
fi

exec openvpn "$@"
