#!/usr/bin/env bash
#
# setup-pi.sh
# Run this ON THE RASPBERRY PI after copying the publish folder.
#
# Usage:
#   sudo bash setup-pi.sh
#
# What it does:
#   1. Makes the binary executable
#   2. Installs the systemd service (auto-start on boot)
#   3. Optionally installs the Chromium kiosk autostart
#
set -euo pipefail

APP_DIR="$(cd "$(dirname "$0")" && pwd)"
DEPLOY_DIR="$APP_DIR"
SERVICE_FILE="$DEPLOY_DIR/spotify-controller.service"
KIOSK_FILE="$DEPLOY_DIR/spotify-kiosk.desktop"

# --- 1. Make binary executable ---
echo "==> Making binary executable..."
chmod +x "$APP_DIR/SpotifyController.Api"

# --- 2. Install systemd service ---
echo "==> Installing systemd service..."
cp "$SERVICE_FILE" /etc/systemd/system/spotify-controller.service
systemctl daemon-reload
systemctl enable spotify-controller.service
systemctl start spotify-controller.service

echo "==> Service installed and started!"
echo "    Check status: sudo systemctl status spotify-controller"
echo "    View logs:    sudo journalctl -u spotify-controller -f"

# --- 3. Chromium kiosk (optional) ---
read -rp "Install Chromium kiosk mode autostart? (y/N) " kiosk_answer
if [[ "${kiosk_answer,,}" == "y" ]]; then
    AUTOSTART_DIR="/home/angel/.config/autostart"
    mkdir -p "$AUTOSTART_DIR"
    cp "$KIOSK_FILE" "$AUTOSTART_DIR/spotify-kiosk.desktop"
    chown -R angel:angel "$AUTOSTART_DIR"
    echo "==> Kiosk autostart installed! Chromium will open on next login."
else
    echo "==> Skipped kiosk autostart."
fi

echo ""
echo "==> Setup complete!"
echo ""
echo "IMPORTANT: Before using the app, make sure you've configured:"
echo "  1. $APP_DIR/appsettings.Production.json"
echo "     - Spotify ClientId and ClientSecret"
echo "     - RedirectUri = http://<this-pi-ip>:5000/callback"
echo ""
echo "  2. Spotify Developer Dashboard (https://developer.spotify.com)"
echo "     - Add http://<this-pi-ip>:5000/callback as a Redirect URI"
echo ""
echo "Reboot to start everything: sudo reboot"
