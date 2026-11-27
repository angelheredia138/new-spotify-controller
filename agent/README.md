# DiscordAgent

The Windows-side half of Discord call control. It is the **only** component that talks to
Discord: it connects to the local Discord client over its IPC pipe and relays call state
and commands to the Pi.

```text
Raspberry Pi                                  Windows PC
┌────────────────────────┐                    ┌──────────────────────────┐
│ Chromium kiosk (React) │                    │  Discord desktop client  │
│          ↕  REST + WS  │                    │          ↕ named pipe    │
│ SpotifyController.Api  │ ←─── LAN WS ─────  │  DiscordAgent (.NET 8)   │
└────────────────────────┘   agent dials out  └──────────────────────────┘
                             bearer token
```

The agent **dials out** to the Pi. The PC exposes no listening port, so there's no
firewall rule to add. All reconnect logic lives here: to the Pi with 1–30 s jittered
backoff, and to Discord no more than once every 30 s (Discord allows two connections per
minute).

See [`docs/DISCORD_FEASIBILITY.md`](../docs/DISCORD_FEASIBILITY.md) for why it works this way.

## Setup

1. **Create a Discord application** at <https://discord.com/developers/applications>, using
   the Discord account you take calls on. The RPC scopes work only for the application's
   owner. Under **OAuth2**, add the redirect `http://127.0.0.1`.
2. **Generate an agent token** of at least 32 random characters. In PowerShell 7:
   `[Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(36))`.
   Any password generator also works; use only letters, digits and `-_.~+/=`.
3. **On the Pi, after `setup-pi.sh`**, enable Discord control. Pipe the token in so it
   stays out of your shell history:

   ```bash
   echo "<agent token>" | sudo bash ~/spotify-controller/setup-discord.sh
   ```

   This script:
   - generates a self-signed certificate on the Pi (its private key never leaves the Pi);
   - adds an HTTPS endpoint on `:5001` for the agent, with the kiosk keeping
     `http://…:5000`;
   - enables Discord with `RequireHttps`, through a root-only systemd drop-in that holds
     the token;
   - prints the agent URL and the certificate fingerprint.
4. **Create `src/DiscordAgent/appsettings.Local.json`** on the PC. It's gitignored, and it
   holds every secret:

   ```json
   {
     "Discord": { "ClientId": "<application id>", "ClientSecret": "<client secret>" },
     "Pi": {
       "Url": "wss://raspberrypi.local:5001/api/discord/agent",
       "AgentToken": "<same token>",
       "CertificateSha256": "<fingerprint printed by setup-discord.sh>"
     }
   }
   ```

   The agent accepts exactly that certificate and nothing else, so the hostname in `Url`
   doesn't need to match the certificate. A DHCP address change doesn't break the link
   while `raspberrypi.local` resolves.
5. **Install** from a normal (non-elevated) PowerShell, signed in as the Windows user who
   runs Discord:

   ```powershell
   .\agent\install\install-agent.ps1
   ```

   This publishes a self-contained exe to `%LOCALAPPDATA%\DiscordAgent\bin`. On the first
   run it also authorizes: **approve the dialog that appears in Discord**. Then it
   registers a Scheduled Task that starts the agent at logon and restarts it on failure.
   To remove everything: `install-agent.ps1 -Uninstall [-Purge]`.

It's a Scheduled Task and not a Windows Service on purpose. Services run as `LocalSystem`
in session 0, while Discord's pipe belongs to your own logon session, so a service
can't open it.

## Requirements and known limits

- **Don't use Do Not Disturb on the PC.** Incoming calls are detected from Discord's
  desktop notifications. With Do Not Disturb on, Discord sends no notification, so the Pi
  never sees the ring. Calls you're already in still work. *(Verified live, 2026-11-27.)*
- **Dismissing a ring on the PC doesn't clear it on the Pi.** Discord sends no event for
  that, so the Pi drops the ring after `Discord:IncomingCallTimeout` (60 s). The caller
  hanging up *is* detected, within milliseconds.
- **Only one app can change Discord voice settings at a time.** Stream Deck, Touch Portal
  and similar RPC tools take that lock, and the Pi then reports
  `DISCORD_VOICE_SETTINGS_LOCKED`.
- **The RPC scopes rely on an undocumented exemption for the application's owner.** If
  Discord withdraws it, the Pi reports `scopeRevoked` instead of crashing.
- **The agent ⇄ Pi link is TLS, pinned to the Pi's own certificate.** If the Pi's
  certificate is regenerated (by deleting `data/tls/` and rerunning
  `setup-discord.sh`), update `Pi:CertificateSha256` and rerun the installer. Until then
  the agent logs a certificate mismatch and keeps retrying. The browser-facing API is
  still plain HTTP on the LAN, behind the Spotify session cookie, exactly like the
  Spotify endpoints.
- **Rotating the token:** rerun `setup-discord.sh` on the Pi with the new token, update
  `Pi:AgentToken` and rerun the installer.

## Operating

| | |
| --- | --- |
| Logs | `%LOCALAPPDATA%\DiscordAgent\logs\agent-YYYYMMDD.log` (kept 7 days) |
| Grant | `%LOCALAPPDATA%\DiscordAgent\token.dat`, encrypted with DPAPI (this Windows user only) |
| Re-authorize | `%LOCALAPPDATA%\DiscordAgent\bin\DiscordAgent.exe --authorize \| Out-Host`. The running agent picks the new grant up within 10 s |
| Run from source | `dotnet run --project agent/src/DiscordAgent` (Debug builds keep a console window) |
| Tests | `dotnet test agent` |

The grant lasts 7 days and is refreshed automatically a day before it expires. If Discord
rejects the refresh, the Pi shows `needsAuthorization`: run `--authorize` again.

## Wire contract

JSON over WebSocket, defined in [`Models/AgentProtocol.cs`](src/DiscordAgent/Models/AgentProtocol.cs)
and duplicated in `backend/src/SpotifyController.Infrastructure/Discord/AgentProtocol.cs`.
**Change both together.**

- **Pi → agent**, commands: `{"id":"c1","cmd":"answer","channelId":"…"}`. The `cmd`
  values are `ping`, `getState`, `answer`, `leave`, `dismissIncoming`, `setSelfMute`,
  `setSelfDeaf`, `setUserVolume` and `setUserMute`.
- **Agent → Pi**, each message has a `type`:
  - `response`: `{id, ok, error?: {code, message, rpcCode?, discordState?}, snapshot?}`
  - `snapshot`: always sent first on every connection. Carries `instanceId` and `seq`.
  - Events, each with a `seq`: `agentStatus`, `voiceSettings`, `connectionState`
    (transitions only), `callState`, `speaking`, `incomingCall` and `incomingCallEnded`.

`seq` increases by one per event within an agent process. The Pi discards anything at or
below the last `seq` it applied, and asks for a fresh snapshot if it sees a gap.
Responses never carry state, so a slow response can't overwrite newer state.
