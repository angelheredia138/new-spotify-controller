import { describe, expect, it } from "vitest";
import type { DiscordCall, DiscordIncomingCall, DiscordParticipant, DiscordState, DiscordUser } from "../models/discord";
import {
  callTitle,
  incomingCallLabel,
  ongoingCallSummary,
  ongoingCallTitle,
  visibleRows,
  callHealth,
  idleTileDetail,
} from "./discordCall";

function user(id: string, displayName: string): DiscordUser {
  return { id, username: displayName, displayName, avatarUrl: null };
}

function participant(u: DiscordUser, isSelf = false): DiscordParticipant {
  return {
    user: u,
    isSelf,
    volume: 100,
    isMuted: false,
    isSelfMuted: false,
    isSelfDeafened: false,
    isSpeaking: false,
  };
}

const me = participant(user("1", "angel"), true);
const phone = participant(user("2", "testingforpibot"));
const laptop = participant(user("3", "testpibot2"));

function call(channelType: number, name: string | null, participants: DiscordParticipant[]): DiscordCall {
  return { channelId: "100", channelType, name, participants };
}

describe("callTitle", () => {
  it("names a named group by its own name, not its members", () => {
    expect(callTitle(call(3, "PI Test", [me, phone, laptop]))).toBe("PI Test");
  });

  it("counts everyone in an unnamed group, which Discord sends as an empty name", () => {
    expect(callTitle(call(3, "", [me, phone, laptop]))).toBe("Group call · 3 people");
    expect(callTitle(call(3, null, [me]))).toBe("Group call · 1 person");
  });

  it("shows the other person in a 1:1 call", () => {
    expect(callTitle(call(1, null, [me, phone]))).toBe("testingforpibot");
    expect(callTitle(call(1, null, [me]))).toBe("Waiting for others…");
  });

  it("treats an unknown channel type with several others as a group", () => {
    expect(callTitle(call(0, null, [me, phone, laptop]))).toBe("Group call · 3 people");
    expect(callTitle(call(0, null, [me, phone]))).toBe("testingforpibot");
  });

  it("uses a server channel's name", () => {
    expect(callTitle(call(2, "General", [me, phone]))).toBe("General");
  });
});

describe("ongoing calls", () => {
  it("names groups by name, falling back to Group call", () => {
    const named = { channelId: "1", channelType: 3, name: "PI Test", participants: [phone.user, laptop.user] };
    expect(ongoingCallTitle(named)).toBe("PI Test");
    expect(ongoingCallTitle({ ...named, name: "" })).toBe("Group call");
    expect(ongoingCallSummary(named)).toBe("2 in call");
  });

  it("names a DM by the person in it", () => {
    expect(ongoingCallTitle({ channelId: "1", channelType: 1, name: null, participants: [phone.user] })).toBe(
      "testingforpibot",
    );
  });
});

describe("incomingCallLabel", () => {
  const ring: DiscordIncomingCall = {
    channelId: "1",
    caller: laptop.user,
    receivedAt: "2026-11-27T12:00:00Z",
    channelType: 3,
    channelName: "PI Test",
  };

  it("says which group is calling", () => {
    expect(incomingCallLabel(ring)).toBe("Group call · PI Test");
    expect(incomingCallLabel({ ...ring, channelName: null })).toBe("Incoming group call");
  });

  it("keeps the plain label for DMs and before the channel is read", () => {
    expect(incomingCallLabel({ ...ring, channelType: 1, channelName: null })).toBe("Incoming Discord call");
    expect(incomingCallLabel({ ...ring, channelType: null, channelName: null })).toBe("Incoming Discord call");
  });
});

describe("visibleRows", () => {
  const many = ["a", "b", "c", "d", "e", "f", "g", "h"].map((id) => participant(user(id, id)));

  it("shows everyone up to six", () => {
    expect(visibleRows(many.slice(0, 6))).toEqual({ rows: many.slice(0, 6), hidden: 0 });
  });

  it("collapses the rest into +N", () => {
    expect(visibleRows(many)).toEqual({ rows: many.slice(0, 6), hidden: 2 });
  });
});

describe("callHealth", () => {
  it("is green once voice is connected", () => {
    expect(callHealth("voiceConnected", true)).toEqual({ health: "good", label: "Connected" });
  });

  it("is amber while connecting", () => {
    expect(callHealth("connecting", true)).toEqual({ health: "connecting", label: "Connecting…" });
    expect(callHealth("voiceDisconnected", true)).toEqual({ health: "connecting", label: "Reconnecting…" });
  });

  it("is red with no route", () => {
    expect(callHealth("noRoute", true).health).toBe("bad");
  });

  it("is stale whenever the Pi isn't live, whatever Discord last said", () => {
    expect(callHealth("voiceConnected", false).health).toBe("stale");
  });
});

describe("idleTileDetail", () => {
  function state(link: DiscordState["agent"]["link"], discord: DiscordState["agent"]["discord"]): DiscordState {
    return {
      agent: { link, discord } as DiscordState["agent"],
      isStale: false,
      selfMute: false,
      selfDeaf: false,
      connectionState: "disconnected",
      call: null,
      incomingCall: null,
      ongoingCalls: [],
    } as DiscordState;
  }

  it("says there's no call when Discord is ready", () => {
    expect(idleTileDetail(state("connected", "ready"), false)).toBe("No call");
  });

  it("says why Discord can't be reached", () => {
    expect(idleTileDetail(state("offline", "unknown"), false)).toBe("Agent off");
    expect(idleTileDetail(state("lost", "ready"), false)).toBe("PC off");
    expect(idleTileDetail(state("connected", "notRunning"), false)).toBe("Not open");
    expect(idleTileDetail(state("connected", "needsAuthorization"), false)).toBe("Needs setup");
  });

  it("says off when Discord control is disabled, and connecting before the first push", () => {
    expect(idleTileDetail(null, true)).toBe("Off");
    expect(idleTileDetail(null, false)).toBe("Connecting…");
  });
});
