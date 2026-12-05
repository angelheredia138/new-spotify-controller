# PC Hub — Bug: Klipy GIFs Don't Load in Discord Toasts

Read `prompts/13-pc-hub-roadmap.md` first.

## Report

The developer (2026-12-04): "randomly, klipy gifs dont load on discord". Discord message toasts on the Pi show media from messages; GIFs from **Klipy** (one of Discord's GIF providers, beside Tenor and Giphy) don't appear.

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
