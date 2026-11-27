#!/usr/bin/env bash
#
# setup-discord.sh
# Run this ON THE RASPBERRY PI, after setup-pi.sh, to enable Discord call control.
#
# Usage:
#   echo "<agent token>" | sudo bash setup-discord.sh [username]
#
# The agent token is read from stdin so it never appears in the process list or shell
# history. It must match Pi:AgentToken in the agent's appsettings.Local.json on the PC.
#
# What it does:
#   1. Generates a self-signed TLS certificate for the agent link, on the Pi, once.
#      The private key never leaves the Pi; the agent pins the certificate's fingerprint.
#   2. Writes a systemd drop-in that adds an HTTPS endpoint on :5001 for the agent,
#      keeps the kiosk's HTTP endpoint on :5000, and enables Discord control.
#   3. Restarts the service and prints the fingerprint for Pi:CertificateSha256.
#
set -euo pipefail

APP_DIR="$(cd "$(dirname "$0")" && pwd)"
APP_USER="${1:-${SUDO_USER:-$USER}}"
APP_GROUP="$(id -gn "$APP_USER")"
TLS_DIR="$APP_DIR/data/tls"
CERT="$TLS_DIR/agent.crt"
KEY="$TLS_DIR/agent.key"
DROPIN_DIR="/etc/systemd/system/spotify-controller.service.d"
DROPIN="$DROPIN_DIR/discord.conf"
AGENT_PORT=5001

if [[ $EUID -ne 0 ]]; then
    echo "Run with sudo." >&2
    exit 1
fi

read -r AGENT_TOKEN || true
if [[ ${#AGENT_TOKEN} -lt 32 ]]; then
    echo "Error: pipe the agent token (at least 32 characters) on stdin." >&2
    exit 1
fi
if [[ ! "$AGENT_TOKEN" =~ ^[A-Za-z0-9._~+/=-]+$ ]]; then
    echo "Error: the agent token contains characters unsafe for a systemd unit." >&2
    exit 1
fi

# --- 1. Certificate ---
mkdir -p "$TLS_DIR"
if [[ ! -f "$CERT" || ! -f "$KEY" ]]; then
    echo "==> Generating the agent link certificate (10 years)..."
    SAN="DNS:$(hostname),DNS:$(hostname).local"
    for ip in $(hostname -I); do
        [[ "$ip" == *:* ]] || SAN="$SAN,IP:$ip"
    done
    openssl req -x509 -newkey ec -pkeyopt ec_paramgen_curve:prime256v1 -nodes \
        -days 3650 -subj "/CN=$(hostname)" -addext "subjectAltName=$SAN" \
        -keyout "$KEY" -out "$CERT" 2>/dev/null
else
    echo "==> Keeping the existing agent link certificate"
fi
chown -R "$APP_USER:$APP_GROUP" "$TLS_DIR"
chmod 700 "$TLS_DIR"
chmod 600 "$KEY"
chmod 644 "$CERT"

# --- 2. systemd drop-in ---
# Kestrel endpoints configured here take precedence over ASPNETCORE_URLS in the unit,
# so the HTTP endpoint must be restated alongside the new HTTPS one.
echo "==> Writing $DROPIN"
mkdir -p "$DROPIN_DIR"
umask 077
cat > "$DROPIN" <<EOF
# Written by setup-discord.sh. Holds the agent token: keep it root-only.
[Service]
Environment=Kestrel__Endpoints__Http__Url=http://0.0.0.0:5000
Environment=Kestrel__Endpoints__AgentTls__Url=https://0.0.0.0:$AGENT_PORT
Environment=Kestrel__Endpoints__AgentTls__Certificate__Path=$CERT
Environment=Kestrel__Endpoints__AgentTls__Certificate__KeyPath=$KEY
Environment=DiscordAgent__Enabled=true
Environment=DiscordAgent__RequireHttps=true
Environment=DiscordAgent__AgentToken=$AGENT_TOKEN
EOF
chmod 600 "$DROPIN"

# --- 3. Restart ---
systemctl daemon-reload
systemctl restart spotify-controller.service
sleep 3
systemctl is-active --quiet spotify-controller.service \
    || { echo "Service failed to start; see: journalctl -u spotify-controller -n 50" >&2; exit 1; }

FINGERPRINT="$(openssl x509 -in "$CERT" -noout -fingerprint -sha256 | cut -d= -f2)"
echo ""
echo "==> Discord control enabled."
echo "    Agent URL:          wss://$(hostname -I | awk '{print $1}'):$AGENT_PORT/api/discord/agent"
echo "    CertificateSha256:  $FINGERPRINT"
echo ""
echo "Put both in the agent's appsettings.Local.json (Pi:Url, Pi:CertificateSha256)."
