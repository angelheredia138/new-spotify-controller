import type {
  DiscordCall,
  DiscordIncomingCall,
  DiscordOngoingCall,
  DiscordParticipant,
  DiscordState,
} from "../models/discord";
import { describeConnection } from "../context/discordReducer";

/** Discord channel types the kiosk distinguishes. */
export const DiscordChannelType = {
  Dm: 1,
  GroupDm: 3,
} as const;

/** How many avatars the slim call box shows before "+N". */
export const CALL_BOX_MAX_ROWS = 6;

/** Discord sends "" for an unnamed group (seen live); treat blank as no name. */
function cleanName(name: string | null | undefined): string | null {
  const trimmed = name?.trim();
  return trimmed ? trimmed : null;
}

function people(count: number): string {
  return count === 1 ? "1 person" : `${count} people`;
}

/**
 * The name for the call the user is in. A group shows its own name, as Discord does,
 * instead of every member's name; an unnamed group says how many are in it. A 1:1 call
 * shows the other person.
 */
export function callTitle(call: DiscordCall): string {
  const name = cleanName(call.name);
  const others = call.participants.filter((p) => !p.isSelf);

  if (call.channelType === DiscordChannelType.Dm) {
    return others[0]?.user.displayName ?? name ?? "Waiting for others…";
  }

  if (name) {
    return name;
  }

  if (call.channelType === DiscordChannelType.GroupDm || others.length > 1) {
    return `Group call · ${people(call.participants.length)}`;
  }

  return others[0]?.user.displayName ?? "Waiting for others…";
}

/** The name for a call going on without the user. */
export function ongoingCallTitle(call: DiscordOngoingCall): string {
  if (call.channelType === DiscordChannelType.Dm) {
    return call.participants[0]?.displayName ?? "Direct call";
  }

  return cleanName(call.name) ?? "Group call";
}

/** "2 in call", for a call going on without the user. */
export function ongoingCallSummary(call: DiscordOngoingCall): string {
  return `${call.participants.length} in call`;
}

/**
 * What the ring screen says above the caller: which group is calling, so a group ring
 * doesn't read as the caller ringing 1:1.
 */
export function incomingCallLabel(call: DiscordIncomingCall): string {
  if (call.channelType !== DiscordChannelType.GroupDm) {
    return "Incoming Discord call";
  }

  const name = cleanName(call.channelName);
  return name ? `Group call · ${name}` : "Incoming group call";
}

/** The rows the call box shows, and how many more are in the call. */
export function visibleRows(participants: DiscordParticipant[], maxRows: number = CALL_BOX_MAX_ROWS) {
  return {
    rows: participants.slice(0, maxRows),
    hidden: Math.max(0, participants.length - maxRows),
  };
}

/** How the call is doing, for the call box's coloured dot. */
export type CallHealth = "good" | "connecting" | "bad" | "stale";

/**
 * The call box's health dot: green once voice is connected, amber while connecting or
 * when the Pi isn't hearing from Discord, red when Discord has no route.
 */
export function callHealth(
  connectionState: DiscordState["connectionState"],
  isLive: boolean,
): { health: CallHealth; label: string } {
  if (!isLive) return { health: "stale", label: "Not live" };
  if (connectionState === "noRoute") return { health: "bad", label: "No route to Discord" };
  const connecting = describeConnection(connectionState);
  if (connecting) return { health: "connecting", label: connecting };
  return { health: "good", label: "Connected" };
}

/**
 * The Discord tile's second line while not in a call: whether Discord can be reached,
 * in as few words as fit under a tile.
 */
export function idleTileDetail(state: DiscordState | null, isDisabled: boolean): string {
  if (isDisabled) return "Off";
  if (!state) return "Connecting…";

  switch (state.agent.link) {
    case "offline":
      return "Agent off";
    case "lost":
      return "PC off";
    case "disabled":
      return "Off";
  }

  switch (state.agent.discord) {
    case "ready":
      return "No call";
    case "notRunning":
      return "Not open";
    case "needsAuthorization":
    case "scopeRevoked":
      return "Needs setup";
    case "connecting":
    case "unknown":
      return "Connecting…";
  }
}
