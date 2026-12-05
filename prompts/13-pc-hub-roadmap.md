# PC Hub — Roadmap and Where to Start

**When the developer says "what's next for the pc-hub refactor" (or similar), start here.** Read this file, give a short status, recommend the next item from §3, and **wait for them to pick** before starting.

The project began as a Spotify remote on a Raspberry Pi kiosk. It is being turned into **PC Hub**: a small touchscreen hub that controls the developer's Windows PC. The repo was renamed to `pc-hub` on 2026-12-04. Code namespaces still say `SpotifyController`, and so does the `spotify-controller` service; renaming those is housekeeping (§4).

---

## 1. Shipped (all on `main`)

| Feature | Commit | Notes |
| --- | --- | --- |
| Home screen: centred clock, current weather (top right), now-playing bar with touch volume (only while Spotify has a track), tiles: Music, Discord, Audio, Display, Power | `d285c55`, `1d7e849` | Player moved to `/media`, with a Home button. Weather: `GET /api/weather` (Open-Meteo, no key). The location lives only in the Pi's gitignored `appsettings.Production.json` |
| Narrower Discord call box (240 px) so it clears the clock | `2821e6e` | A slimmer redesign is planned, see `17-…` |
| iPhone text popups over Bluetooth (ANCS), with contact photos and initials avatars | `61b3b4b` | Messages only. `deploy/setup-phone.sh` installs everything. Photos live only on the Pi in `~/spotify-controller/contacts/` (`contacts.json` maps name to file) |
| Wake-on-LAN from full shutdown | (tested, no code yet) | The Pi's magic packet booted the PC from a full shutdown. Built into the Power tile in `15-…` |

## 2. Operational facts every session needs

| Piece | How |
| --- | --- |
| Pi | Raspberry Pi 4 (4 GB), Debian 12, 800×480 DSI touchscreen, labwc Wayland. On Wi-Fi; the PC is wired on the same subnet. `angel@raspberrypi.local`, passwordless sudo |
| SSH | `ssh -i ~/.ssh/id_ed25519_pi -o BatchMode=yes angel@raspberrypi.local` from the PC |
| Deploy (full) | `bash deploy/build-for-pi.sh`, then `sudo systemctl stop spotify-controller`, copy `publish/*` to `~/spotify-controller/`, `chmod +x ~/spotify-controller/SpotifyController.Api`, `sudo systemctl start spotify-controller` |
| Deploy (frontend only) | `npm run build` in `frontend`, copy `frontend/dist/*` to `~/spotify-controller/wwwroot/`, relaunch the kiosk |
| Kiosk | Relaunch: `pkill -x chromium` (**never** `pkill -f`, which matches the SSH command itself), then start Chromium with the flags in `deploy/spotify-kiosk.desktop`, with `WAYLAND_DISPLAY=wayland-0 XDG_RUNTIME_DIR=/run/user/1000`. Screenshot: `grim /tmp/x.png` with the same variables, `scp` it back and view it |
| Pi-only settings | `~/spotify-controller/appsettings.Production.json` (gitignored): Spotify, Kestrel, `Weather`, `Phone`. Edit it with a JSON-aware script, and **never print it** (it holds secrets) |
| Bluetooth | Read §5 before touching it. **Reboot the Pi rather than restarting `bluetooth`** |
| Agent (PC) | `agent/`: .NET, Logon Scheduled Task `DiscordAgent`, dials the Pi over pinned TLS (`wss://raspberrypi.local:5001`). See `agent/README.md` |
| Tests | `dotnet test backend` (145), `dotnet test agent` (115), `npm test` in `frontend` (94). Frontend lint has **6 old errors** in untouched files; keep new code lint-clean |
| Git | Feature branch per item; the developer says when to fast-forward merge to `main` and push. **No PRs.** The repo is **public**: never commit secrets, the location, contact names, photos, or device MAC addresses |
| Working style | Plan first and stop for approval on anything non-trivial. Verify on the real Pi with screenshots. The developer gives quick, casual feedback and likes to see things running |

## 3. What's next (recommended order)

| # | Handoff | Size | Why this order |
| --- | --- | --- | --- |
| 1 | `14-pc-agent-and-audio.md`: general PC agent; now playing from **any** app; master volume; **headphones ⇄ speakers** switch; per-app mixer tucked away | Large | The core of the hub. The developer switches outputs "a lot" |
| 2 | `15-power-and-display.md`: Power tile (lock, sleep, restart, shut down, **Turn on PC** over Wake-on-LAN); Display tile ("Main only" detaches the 60 Hz second monitor while gaming) | Medium | Builds on 14's agent |
| 3 | `16-phone-popup-polish.md`: **missed-texts badge**; drop the "Messages" label from the popup | Small | Quick win; can go first if the developer wants something short |
| 4 | `17-discord-tile-and-slim-callbox.md`: slim call box (people + health dot only); mute/deafen/leave on the Discord tile; **call a person** from the Pi | Medium | |
| 5 | `18-bug-klipy-gifs.md`: Klipy GIFs don't load in Discord toasts | Small | Bug |
| 6 | `19-settings-and-themes.md`: settings screen, themes and more colour, contact photo management, pair-a-phone button | Medium–large | Wants 14–17 settled first, so it knows what to configure |

## 4. Housekeeping (fold into any item when convenient)

- **README** still describes a Spotify controller. Rewrite it for PC Hub: features, phone setup (`setup-phone.sh`), the weather and phone settings.
- Rename `SpotifyController.*` namespaces/projects, the `spotify-controller` service, and the kiosk desktop entry to PC Hub names, gradually. Spotify-specific code keeps "Spotify".
- **The whole app sits behind the Spotify login** (`ProtectedRoute`). For a hub, the home screen arguably shouldn't need Spotify. Discuss before changing; the session also gates Discord and phone data.

## 5. Bluetooth: hard-won facts (don't relearn these)

- iPhone notifications use **ANCS over BLE** via ancs4linux (pinned to commit `a428bbd`, installed with `--no-deps` because Debian 12's PyGObject 3.42 is older than its pin). ANCS carries **text only**: no images, no contact photos.
- **Keep `ControllerMode = dual`.** LE-only broke both auto-reconnect and tap-to-connect.
- **Bluetooth audio is off** (`~/.config/wireplumber/bluetooth.lua.d/80-pc-hub-no-bt-audio.lua`). Otherwise the iPhone treats the Pi as a headset and routes sounds to it. That swallowed a timer alarm and a text during testing.
- After boot the adapter isn't **connectable** until `pc-hub-bt-connectable.service` runs `btmgmt connectable on`. With that, the phone reconnects by itself within seconds of boot.
- Restarting `bluetoothd` under a live connection left the Pi **undiscoverable until a full reboot**. Prefer `sudo reboot`.
- To pair a new phone: `sudo ancs4linux-ctl enable-advertising --hci-address <addr> --name "PC Hub"`, pair from iOS Settings, then `disable-advertising`. Make sure `bluetoothctl show` ends with `Discoverable: no`.
- A ringing timer is an alarm, not an ANCS notification, so it's a useless test. Use a real text.

## 6. Parked and declined (don't re-propose)

**Parked: bedroom lights.** Two Monster smart bulbs. The Monster app is Tuya-based, but the bulbs expose **no local interface**: no open ports, no Tuya broadcasts, so they're cloud-only. The developer rejected routing through Alexa. Options if revived: replace them with locally controllable bulbs (e.g. WiZ), or re-pair them into Smart Life and use the Tuya cloud API. The living-room Govee light: the developer doesn't care.

**Declined:** night dimming, calendar, high/low forecast, system-wide mic mute, Discord server voice channels (the developer only uses group chats), sending Discord messages, a Discord unread badge, Stream-Deck-style macros, system stats, "task done" alerts, mirroring all PC notifications.
