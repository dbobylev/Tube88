#!/bin/sh
set -eu

RUNTIME_DIR="/tmp/openvpn"
ORIGINAL_GATEWAY="${ORIGINAL_GATEWAY:-}"
ORIGINAL_DEV="${ORIGINAL_DEV:-}"
VPN_BYPASS_CIDRS="${VPN_BYPASS_CIDRS:-10.0.0.0/8,172.16.0.0/12,192.168.0.0/16}"
VPN_BYPASS_HOSTS="${VPN_BYPASS_HOSTS:-}"
OLLAMA_BASE_URL="${OLLAMA_BASE_URL:-}"
VPN_DEV="${dev:-tun0}"

mkdir -p "${RUNTIME_DIR}"

if [ -z "${ORIGINAL_GATEWAY}" ] || [ -z "${ORIGINAL_DEV}" ]; then
    echo "Missing ORIGINAL_GATEWAY or ORIGINAL_DEV in OpenVPN route-up script." >&2
    exit 1
fi

add_route() {
    target="$1"
    if [ -n "${target}" ]; then
        ip route replace "${target}" via "${ORIGINAL_GATEWAY}" dev "${ORIGINAL_DEV}"
    fi
}

resolve_host_to_ips() {
    host="$1"
    if [ -z "${host}" ]; then
        return 0
    fi

    case "${host}" in
        *[!0-9.]*)
            getent ahostsv4 "${host}" 2>/dev/null | awk '{ print $1 }' | sort -u
            ;;
        *)
            printf '%s\n' "${host}"
            ;;
    esac
}

extract_host_from_url() {
    url="$1"
    if [ -z "${url}" ]; then
        return 0
    fi

    printf '%s\n' "${url}" \
        | sed -E 's,^[A-Za-z][A-Za-z0-9+.-]*://,,' \
        | sed -E 's,/.*$,,' \
        | sed -E 's,^[[]?([^]]+)[]]?(:[0-9]+)?$,\1,'
}

for cidr in $(printf '%s' "${VPN_BYPASS_CIDRS}" | tr ',' ' '); do
    add_route "${cidr}"
done

OLLAMA_HOST="$(extract_host_from_url "${OLLAMA_BASE_URL}")"
HOSTS_TO_BYPASS="$(printf '%s,%s' "${OLLAMA_HOST}" "${VPN_BYPASS_HOSTS}" | tr ',' ' ')"

for host in ${HOSTS_TO_BYPASS}; do
    for ip in $(resolve_host_to_ips "${host}"); do
        add_route "${ip}/32"
    done
done

printf '%s\n' "${VPN_DEV}" > "${RUNTIME_DIR}/vpn.dev"
touch "${RUNTIME_DIR}/vpn.ready"
