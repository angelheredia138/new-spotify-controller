# PC Hub — Settings Screen and Themes

Read `prompts/13-pc-hub-roadmap.md` first. Best done after `14`–`17`, so the settings cover real features.

## What the developer asked for

- "i think id also like some more color on the pi, maybe some themes? like a setting menu where i can adjust some stuff on the fly? that could be cool, maybe its own feature"
- Contact photos: today the developer has to give a photo to a session to crop, then place it on the Pi with `contacts.json` by hand. A settings screen is the natural home for "add a photo for a contact". Cropping matters: their source was a screenshot of the iOS contact circle on grey, and it was cut to a transparent circle.

## Candidate settings (propose; the developer picks)

- **Theme:** accent colour, background style (current dark radial gradient; solid; **tint from the current album art** while music plays), maybe a few presets.
- **Weather:** °F/°C (location stays Pi-only).
- **Tiles:** which tiles show, and their order.
- **Contacts:** list of contact photos; add (upload, plus crop to circle, server-side or in the browser), rename, remove. Writes `~/spotify-controller/contacts/` and `contacts.json` (`ContactPhotoStore` already reloads on manifest change).
- **Phone:** connection status; **"Pair a new phone"** (runs ancs4linux advertising for a limited time, then turns discoverable back off). The backend runs as the app user; ancs4linux's D-Bus policy allows the `ancs4linux` group, so add the user to that group rather than using sudo.
- **Audio** (from `14`): which two devices the headphones/speakers toggle flips between.
- **Power** (from `15`): the PC's MAC for Turn on PC.

## Design questions

- **Where settings live:** a Pi-side JSON file next to the app (gitignored), served and changed through session-gated endpoints. Not the browser's localStorage: they're appliance settings, and the kiosk profile can be reset.
- **Entry point:** a gear in a corner of the home screen, or a long-press on the clock (cleaner). Ask.
- **Theme mechanics:** CSS variables on `:root`, set from settings at load. Tailwind 4 `@theme` tokens can reference them.

## Process

1. Present the candidate list and design questions; **stop for approval** on scope and entry point.
2. Build the settings store and endpoint first, then the screen, then each setting. Tests for the store and any pure helpers.
3. Deploy; verify on the Pi with screenshots of a few themes.
