import { describe, it, expect } from "vitest";
import type { DiscordMessageMedia, DiscordNotification } from "../models/discord";
import {
  mediaNoun,
  MAX_TOASTS,
  MEDIA_TOAST_MS,
  splitCustomEmoji,
  TOAST_MS,
  dismissToast,
  emptyToastFeed,
  isAwaitingGif,
  toastDuration,
  toastText,
  updateToastFeed,
} from "./discordNotifications";

function message(id: string, overrides: Partial<DiscordNotification> = {}): DiscordNotification {
  return {
    id,
    channelId: "200",
    guildId: null,
    author: { id: "2", username: "friend", displayName: "Friend", avatarUrl: null },
    title: "Friend (PI Test)",
    body: "hello",
    media: [],
    receivedAt: "2026-12-02T12:00:00Z",
    ...overrides,
  };
}

const gif = {
  kind: "video" as const,
  url: "https://media.discordapp.net/x.mp4",
  posterUrl: null,
  width: 498,
  height: 280,
  isSpoiler: false,
};

describe("updateToastFeed", () => {
  it("treats what the first live state holds as old news", () => {
    const feed = updateToastFeed(emptyToastFeed, [message("a"), message("b")], true);

    expect(feed.toasts).toEqual([]);
    expect(feed.seen).toEqual(["a", "b"]);
  });

  it("waits for live state before taking the baseline", () => {
    // A stale store, then the reconnecting agent's snapshot replaying its history.
    const stale = updateToastFeed(emptyToastFeed, [], false);
    const live = updateToastFeed(stale, [message("a")], true);

    expect(stale.seen).toBeNull();
    expect(live.toasts).toEqual([]);
  });

  it("shows each new message once, newest on top", () => {
    let feed = updateToastFeed(emptyToastFeed, [message("a")], true);
    feed = updateToastFeed(feed, [message("b"), message("a")], true);
    feed = updateToastFeed(feed, [message("c"), message("b"), message("a")], true);

    expect(feed.toasts.map((t) => t.id)).toEqual(["c", "b"]);

    const again = updateToastFeed(feed, [message("c"), message("b"), message("a")], true);
    expect(again).toBe(feed);
  });

  it("never brings back a dismissed message, even after the backend restarts", () => {
    let feed = updateToastFeed(emptyToastFeed, [], true);
    feed = updateToastFeed(feed, [message("a")], true);
    feed = dismissToast(feed, "a");
    // The Pi restarted: an empty store, then the agent's snapshot.
    feed = updateToastFeed(feed, [], false);
    feed = updateToastFeed(feed, [message("a")], true);

    expect(feed.toasts).toEqual([]);
  });

  it("keeps only the newest few on screen", () => {
    let feed = updateToastFeed(emptyToastFeed, [], true);
    for (const id of ["1", "2", "3", "4", "5"]) {
      feed = updateToastFeed(feed, [message(id)], true);
    }

    expect(feed.toasts).toHaveLength(MAX_TOASTS);
    expect(feed.toasts[0].id).toBe("5");
  });

  it("forgets everything when logged out", () => {
    let feed = updateToastFeed(emptyToastFeed, [], true);
    feed = updateToastFeed(feed, [message("a")], true);

    expect(updateToastFeed(feed, null, false)).toEqual(emptyToastFeed);
  });
});

describe("toast content", () => {
  it("stays up longer when there is a picture", () => {
    expect(toastDuration(message("a"))).toBe(TOAST_MS);
    expect(toastDuration(message("a", { media: [gif] }))).toBe(MEDIA_TOAST_MS);
  });

  it("hides a bare link when the picture it points at is shown", () => {
    const link = "https://tenor.com/view/cat-gif-123";

    expect(toastText(message("a", { body: link, media: [gif] }))).toBe("");
    // An ordinary link with nothing to show stays; a GIF-host link waits for its GIF.
    expect(toastText(message("a", { body: "https://example.com/page" }))).toBe("https://example.com/page");
    expect(toastText(message("a", { body: `look ${link}`, media: [gif] }))).toBe(`look ${link}`);
  });
});

describe("splitCustomEmoji", () => {
  it("draws custom emoji from Discord's CDN and keeps the text around them", () => {
    expect(splitCustomEmoji("hi <:pepega:123> and <a:dance:456>!")).toEqual([
      { text: "hi " },
      { emoji: { name: "pepega", url: "https://cdn.discordapp.com/emojis/123.webp?size=48" } },
      { text: " and " },
      { emoji: { name: "dance", url: "https://cdn.discordapp.com/emojis/456.gif?size=48" } },
      { text: "!" },
    ]);
  });

  it("leaves plain text and Unicode emoji alone", () => {
    expect(splitCustomEmoji("hello 😂")).toEqual([{ text: "hello 😂" }]);
  });
});

describe("mediaNoun", () => {
  function media(url: string, kind: DiscordMessageMedia["kind"]): DiscordMessageMedia {
    return { kind, url, posterUrl: null, width: null, height: null, isSpoiler: false };
  }

  it("calls the GIF hosts' videos GIFs", () => {
    expect(mediaNoun(media("https://media.tenor.com/abc/AAAPo/cat.mp4", "video"))).toBe("GIF");
    expect(mediaNoun(media("https://static.klipy.com/ii/x/y.mp4", "video"))).toBe("GIF");
    expect(mediaNoun(media("https://media2.giphy.com/media/z/giphy.mp4", "video"))).toBe("GIF");
  });

  it("calls .gif files GIFs, ignoring the query", () => {
    expect(mediaNoun(media("https://media.discordapp.net/attachments/1/2/dance.gif?ex=1", "image"))).toBe("GIF");
  });

  it("calls the rest videos or images", () => {
    expect(mediaNoun(media("https://cdn.discordapp.com/attachments/1/2/clip.mp4", "video"))).toBe("Video");
    expect(mediaNoun(media("https://media.discordapp.net/attachments/1/2/photo.png", "image"))).toBe("Image");
  });

  it("doesn't mistake a lookalike host", () => {
    expect(mediaNoun(media("https://nottenor.com/x.mp4", "video"))).toBe("Video");
  });
});

describe("a GIF Discord attaches after sending its link", () => {
  const link = (id: string) => message(id, { body: "https://klipy.com/gifs/cat-123" });

  it("is awaited only for a bare GIF-host link with no media yet", () => {
    expect(isAwaitingGif(link("1"))).toBe(true);
    expect(isAwaitingGif(message("1", { body: "<https://tenor.com/view/cat-gif-123>" }))).toBe(true);
    expect(isAwaitingGif(message("1", { body: "https://klipy.com/gifs/cat-123", media: [gif] }))).toBe(false);
    expect(isAwaitingGif(message("1", { body: "look https://klipy.com/gifs/cat-123" }))).toBe(false);
    expect(isAwaitingGif(message("1", { body: "https://example.com/cat" }))).toBe(false);
  });

  it("hides the link and stays up as long as a picture would", () => {
    expect(toastText(link("1"))).toBe("");
    expect(toastDuration(link("1"))).toBe(MEDIA_TOAST_MS);
  });

  it("fills in the toast where it is when the GIF arrives", () => {
    let feed = updateToastFeed(emptyToastFeed, [], true);
    feed = updateToastFeed(feed, [link("1")], true);
    feed = updateToastFeed(feed, [message("2"), link("1")], true);

    const withGif = { ...link("1"), media: [gif] };
    feed = updateToastFeed(feed, [withGif, message("2")], true);

    expect(feed.toasts.map((t) => t.id)).toEqual(["2", "1"]);
    expect(feed.toasts[1].media).toEqual([gif]);
  });

  it("leaves the feed alone when nothing changed", () => {
    let feed = updateToastFeed(emptyToastFeed, [], true);
    feed = updateToastFeed(feed, [link("1")], true);

    expect(updateToastFeed(feed, [{ ...link("1") }], true)).toBe(feed);
  });
});
