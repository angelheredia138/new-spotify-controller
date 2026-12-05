#!/usr/bin/env bash
#
# deploy.sh — build and deploy PC Hub to the Pi in one command, from the dev PC.
#
# Usage (Git Bash on Windows, or any bash):
#   bash deploy/deploy.sh              # full: frontend + backend, restarts the service
#   bash deploy/deploy.sh --frontend   # frontend only: no service restart
#   bash deploy/deploy.sh --no-kiosk   # either of the above, without reloading the kiosk
#
# Settings (environment variables):
#   PI_HOST  ssh target            (default: angel@raspberrypi.local)
#   PI_KEY   ssh private key       (default: ~/.ssh/id_ed25519_pi if it exists)
#   PI_DIR   app folder on the Pi  (default: pc-hub, relative to the Pi user's home)
#
# What it never touches on the Pi: appsettings.Production.json, data/, contacts/, and the
# systemd drop-in. First-time setup is still setup-pi.sh (see README).
set -euo pipefail

SCRIPT_DIR="$(cd "$(dirname "$0")" && pwd)"
ROOT_DIR="$(cd "$SCRIPT_DIR/.." && pwd)"

PI_HOST="${PI_HOST:-angel@raspberrypi.local}"
PI_DIR="${PI_DIR:-pc-hub}"
if [ -z "${PI_KEY:-}" ] && [ -f "$HOME/.ssh/id_ed25519_pi" ]; then
    PI_KEY="$HOME/.ssh/id_ed25519_pi"
fi

MODE=full
RELOAD_KIOSK=1
for arg in "$@"; do
    case "$arg" in
        --frontend) MODE=frontend ;;
        --no-kiosk) RELOAD_KIOSK=0 ;;
        -h|--help) sed -n '2,17p' "$0"; exit 0 ;;
        *) echo "Unknown option: $arg (try --help)" >&2; exit 2 ;;
    esac
done

SSH_OPTS=(-o BatchMode=yes -o ConnectTimeout=10)
if [ -n "${PI_KEY:-}" ]; then
    SSH_OPTS+=(-i "$PI_KEY")
fi
pi() { ssh "${SSH_OPTS[@]}" "$PI_HOST" "$@"; }
copy() { scp -q "${SSH_OPTS[@]}" -r "$@"; }

step() { printf '\n==> %s\n' "$*"; }

step "Checking the Pi ($PI_HOST)"
pi "test -d ~/$PI_DIR" || { echo "~/$PI_DIR not found on the Pi; run setup-pi.sh first." >&2; exit 1; }

if [ "$MODE" = full ]; then
    step "Building (frontend + backend for linux-arm64)"
    rm -rf "$ROOT_DIR/publish"
    bash "$SCRIPT_DIR/build-for-pi.sh" > "$ROOT_DIR/publish.log" 2>&1 \
        || { echo "Build failed; see publish.log" >&2; exit 1; }

    step "Stopping the service"
    pi "sudo systemctl stop pc-hub"

    step "Copying"
    # Old hashed bundles would otherwise pile up in wwwroot/assets.
    pi "rm -rf ~/$PI_DIR/wwwroot/assets"
    copy "$ROOT_DIR"/publish/* "$PI_HOST:$PI_DIR/"

    step "Starting the service"
    pi "chmod +x ~/$PI_DIR/PcHub.Api && sudo systemctl start pc-hub"

    # Keep the kiosk's autostart entry (its Chromium flags) in step with the repo.
    pi "if [ -f ~/.config/autostart/pc-hub-kiosk.desktop ]; then cp ~/$PI_DIR/pc-hub-kiosk.desktop ~/.config/autostart/; fi"
else
    step "Building the frontend"
    (cd "$ROOT_DIR/frontend" && VITE_API_BASE_URL="" npm run build > /dev/null)

    step "Copying the frontend"
    pi "rm -rf ~/$PI_DIR/wwwroot/assets"
    copy "$ROOT_DIR"/frontend/dist/* "$PI_HOST:$PI_DIR/wwwroot/"
fi

step "Waiting for the hub to answer"
pi 'for _ in $(seq 1 30); do curl -sf http://127.0.0.1:5000/api/health >/dev/null && exit 0; sleep 1; done; exit 1' \
    || { echo "The hub didn't come up; check: ssh $PI_HOST journalctl -u pc-hub -n 50" >&2; exit 1; }

if [ "$RELOAD_KIOSK" = 1 ]; then
    step "Reloading the kiosk"
    # The same command the autostart entry runs. pkill -x, never -f: -f would match this
    # very SSH command. setsid -f so Chromium outlives the SSH session.
    pi 'pkill -x chromium || true; sleep 2
        export WAYLAND_DISPLAY=wayland-0 XDG_RUNTIME_DIR=/run/user/$(id -u) DISPLAY=:0
        setsid -f sh -c "$(sed -n "s/^Exec=//p" ~/.config/autostart/pc-hub-kiosk.desktop)" </dev/null >/dev/null 2>&1'
fi

step "Deployed ($MODE)"
