# PC Hub — Bug: GIFs in Discord Toasts (Klipy, White Flashes, Failed Previews)

Read `prompts/13-pc-hub-roadmap.md` first.

## Report

The developer (2026-12-04): "randomly, klipy gifs dont load on discord". Discord message toasts on the Pi show media from messages; GIFs from **Klipy** (one of Discord's GIF providers, beside Tenor and Giphy) don't appear.

## More reports (2026-12-05)

- **The whole Pi screen sometimes flashes white**, then returns to the normal view. Seems to happen **only with GIFs**. The developer thinks GIFs are "a bit scuffed" in general: they usually show, but sometimes bug out. **It is probably not Klipy-specific**; treat this as a general GIF/media issue in toasts.
  - Suspects to check: the Chromium renderer/GPU process crashing or being OOM-killed on the Pi 4 (decoding a large animated GIF or MP4 into an 800×480 kiosk), which repaints the page white; a `<video>`/`<img>` swap or remount that blanks the layer; a toast that briefly stretches to full screen. Look at `journalctl --user`/`dmesg` for Chromium GPU-process or OOM messages around a flash, and watch `chrome://gpu`/DevTools `Inspector.targetCrashed` events over the remote-debugging tunnel while GIFs arrive.
- **New requirement: "GIF failed to preview" instead of a broken or glitchy GIF.** If a GIF can't preview, the toast should say so plainly ("GIF failed to preview") **rather than try and glitch**, and ideally **decide before trying to show it**: e.g. preload/probe the media off-screen (HEAD or a hidden element's `onerror`/`onloadeddata` with a timeout, a size/dimension cap) and only swap it in once it's known to be playable; otherwise show the text label.

## Context

- Toast media is rendered by `ToastMedia` in `frontend/src/components/discord/MessageToast.tsx`. Its comment says animated GIFs play as images, while Tenor/Klipy/Giphy GIFs (MP4s) play as video.
- The agent extracts media from Discord's notification payloads (`agent/src/DiscordAgent/Rpc/RpcPayloads.cs`; tests in `RpcPayloadsTests.cs`), and the frontend helpers live in `utils/discordNotifications.ts`.
- Git history: `00f81b1` changed GIF playback during toast polish, and **`f3bfc44` reverted those GIF changes**. Read both diffs before changing anything, so as not to repeat what was undone.

## Investigate

1. Reproduce: the developer sends a Klipy GIF in a DM from another account (`testingforpibot`) or from a friend. Capture the payload the agent receives (temporary Debug log of the embed/attachment URLs; don't log message text beyond what's needed, and remove the log afterwards).
2. Check what URL and type the toast receives for Klipy, compared with Tenor/Giphy: wrong field picked (embed thumbnail vs video), a URL that needs a `Referer` or blocks hotlinking, a content type the kiosk can't play, or an expired signed CDN URL.
3. Inspect the kiosk with Chromium remote debugging if needed (recipe in `prompts/12-…` §1).

## Fix

Smallest change that makes Klipy behave like Tenor, with a payload test in `RpcPayloadsTests.cs` (fixture from the captured shape, sanitized) and/or a frontend util test. Deploy; verify live with a real Klipy GIF.
