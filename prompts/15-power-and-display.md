# PC Hub — Power Tile (incl. Turn on PC) and Display Tile

Read `prompts/13-pc-hub-roadmap.md` first. This builds on the general agent from `14-…`. If 14 isn't done, do the minimum protocol generalisation it describes first.

## Power tile

The developer: "power is cool, i like that". They **always shut down** the PC; they never use sleep.

- **Turn on PC (Wake-on-LAN). Verified working 2026-12-04:** a magic packet sent from the Pi booted the PC **from full shutdown** in about 30 s. Setup that made it work:
  - BIOS (ASUS): *Power On By PCI-E* enabled, *ErP Ready* disabled;
  - the Intel NIC's "Wake on Magic Packet" enabled;
  - Fast Startup is unavailable anyway (hibernation is off).
  - The Pi (Wi-Fi) and the PC (Ethernet) share a /24. Broadcast to the subnet's `.255` and to `255.255.255.255`, UDP port 9.
  - This needs **no agent**: the backend on the Pi sends it. Store the PC's MAC in the Pi's gitignored `appsettings.Production.json` (read it from the PC with `Get-NetAdapter`; **don't commit it**).
- **Lock, sleep, restart, shut down** go through the agent. It runs in the user's session, so `LockWorkStation` works. Sleep: `SetSuspendState` (hibernate is off, so it sleeps). Restart/shutdown: `shutdown /r|/s /t 0` or `ExitWindowsEx`.
  - **Confirm destructive actions** (shut down, restart): a confirm sheet, or press-and-hold. Ask which.
- The tile shows the PC's state: **On** (agent connected), **Off/asleep** (agent unreachable; offer *Turn on PC*), **Waking…** after a magic packet, until the agent connects.
- Offered earlier, not yet answered: a **"Goodnight"** action that shuts down the PC and then the Pi (the developer turns the Pi off nightly). Ask.

## Display tile

The developer has a **200 Hz main monitor and a 60 Hz second monitor**, and wants the second one **off with one tap while gaming**, then back on. They approved doing it as a **Windows detach** (like Win+P), which really stops Windows driving it. That's what can fix mixed-refresh stutter; a DDC/CI standby might not.

- Implement in the agent with `QueryDisplayConfig`/`SetDisplayConfig`: save the current configuration, deactivate the path of the **60 Hz monitor specifically**, and restore the saved configuration for "Both". **Don't** use `DisplaySwitch /internal` blindly: on a desktop, "PC screen only" keeps display 1, which may not be the 200 Hz one. Identify monitors by name/refresh rate and let the developer confirm which is which once.
- Windows moves windows off the detached monitor. Restoring usually puts them back; mention it.
- The tile is a toggle showing the current state: **Both / Main only**.

## Process

1. **Plan and stop for approval**, including the confirm style, Goodnight, and how monitors are identified.
2. Build the Wake-on-LAN endpoint first (Pi-only, quick, already proven), then the agent power commands, then display.
3. Verify live: turn the PC on from the Pi from full shutdown; detach and restore the second monitor; screenshots of the tiles in each state.
