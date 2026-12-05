#!/usr/bin/env bash
#
# setup-pi.sh
# Run this ON THE RASPBERRY PI after copying the publish folder.
#
# Usage:
#   sudo bash setup-pi.sh            # installs for the invoking user
#   sudo bash setup-pi.sh <username> # installs for a specific user
#
# What it does:
#   1. Makes the binary executable
#   2. Templates and installs the systemd service (auto-start on boot)
#   3. Optionally installs the Chromium kiosk autostart
#
set -euo pipefail

APP_DIR="$(cd "$(dirname "$0")" && pwd)"
SERVICE_TEMPLATE="$APP_DIR/pc-hub.service"
KIOSK_FILE="$APP_DIR/pc-hub-kiosk.desktop"

# The redirect URI. Must be identical here, in appsettings.Production.json, in the
# kiosk .desktop entry, and in the Spotify dashboard.
#
# It is a loopback address deliberately. Spotify requires HTTPS for any non-loopback
# redirect URI, so http://<pi-ip>:5000/callback cannot be registered at all. And the
# oauth_state cookie is set on whichever host the browser used, so the browsing origin
# and the redirect origin must match. Consequence: the LAN serves the UI, but logging
# in only works from a browser running on the Pi itself.
REDIRECT_URI="http://127.0.0.1:5000/callback"

# --- Resolve the target user ---
# SUDO_USER is the human who ran sudo; USER would be root.
APP_USER="${1:-${SUDO_USER:-$USER}}"

if ! id -u "$APP_USER" >/dev/null 2>&1; then
    echo "Error: user '$APP_USER' does not exist." >&2
    echo "Pass an existing username: sudo bash setup-pi.sh <username>" >&2
    exit 1
fi

APP_GROUP="$(id -gn "$APP_USER")"
USER_HOME="$(getent passwd "$APP_USER" | cut -d: -f6)"

echo "==> Installing for user '$APP_USER' from '$APP_DIR'"

# --- 1. Make binary executable ---
echo "==> Making binary executable..."
chmod +x "$APP_DIR/PcHub.Api"
chown -R "$APP_USER:$APP_GROUP" "$APP_DIR"

# --- 2. Install systemd service ---
echo "==> Templating and installing systemd service..."
sed -e "s|__APP_USER__|$APP_USER|g" \
    -e "s|__APP_DIR__|$APP_DIR|g" \
    "$SERVICE_TEMPLATE" > /etc/systemd/system/pc-hub.service

systemctl daemon-reload
systemctl enable pc-hub.service
systemctl restart pc-hub.service

echo "==> Service installed and started!"
echo "    Check status: sudo systemctl status pc-hub"
echo "    View logs:    sudo journalctl -u pc-hub -f"

# --- 3. Chromium kiosk (optional) ---
read -rp "Install Chromium kiosk mode autostart? (y/N) " kiosk_answer
if [[ "${kiosk_answer,,}" == "y" ]]; then
    AUTOSTART_DIR="$USER_HOME/.config/autostart"
    mkdir -p "$AUTOSTART_DIR"
    cp "$KIOSK_FILE" "$AUTOSTART_DIR/pc-hub-kiosk.desktop"
    chown -R "$APP_USER:$APP_GROUP" "$USER_HOME/.config"
    echo "==> Kiosk autostart installed! Chromium will open on next login."

    # Raspberry Pi OS's labwc turns touches into mouse events (mouseEmulation="yes"), so
    # a drag in Chromium selects text instead of scrolling. Pass real touch through.
    LABWC_RC="$USER_HOME/.config/labwc/rc.xml"
    if [ -f "$LABWC_RC" ] && grep -q 'mouseEmulation="yes"' "$LABWC_RC"; then
        echo "==> Turning off touch-to-mouse emulation (labwc)..."
        sed -i 's/mouseEmulation="yes"/mouseEmulation="no"/' "$LABWC_RC"
    fi

    # Raspberry Pi OS ships no colour emoji font, so emoji in Discord message toasts
    # (and track names) render as empty boxes without it.
    echo "==> Installing the emoji font..."
    apt-get install -y --no-install-recommends fonts-noto-color-emoji
else
    echo "==> Skipped kiosk autostart."
fi

echo ""
echo "==> Setup complete!"
echo ""
echo "IMPORTANT: Before using the app, make sure you've configured:"
echo "  1. $APP_DIR/appsettings.Production.json"
echo "     - Spotify ClientId and ClientSecret"
echo "     - RedirectUri = $REDIRECT_URI"
echo ""
echo "  2. Spotify Developer Dashboard (https://developer.spotify.com)"
echo "     - Add exactly $REDIRECT_URI as a Redirect URI"
echo ""
echo "Note: other devices on the LAN can reach the UI at http://<pi-ip>:5000,"
echo "      but logging in only works from a browser on the Pi itself, because"
echo "      the redirect origin is fixed to 127.0.0.1."
echo ""
echo "The session is stored encrypted in $APP_DIR/data/ and survives reboots."
echo "To force a fresh login, stop the service and delete that folder."
echo ""
echo "Reboot to start everything: sudo reboot"
