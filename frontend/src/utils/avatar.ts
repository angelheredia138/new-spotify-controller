/**
 * Initials for a contact name, as iOS draws them when a contact has no photo: the first
 * letter of the first word, plus the first letter of the last word when there are two
 * or more. Symbols and emoji are skipped, so "kit ♡" gives "K".
 *
 * @returns one or two upper-case letters, or "" when the name has no letters (a bare
 * phone number, say).
 */
export function initialsFor(name: string): string {
  const words = name
    .normalize("NFKC")
    .split(/\s+/)
    .map((word) => [...word].find((ch) => /\p{L}/u.test(ch)))
    .filter((letter): letter is string => letter !== undefined);

  if (words.length === 0) return "";
  const letters = words.length === 1 ? [words[0]] : [words[0], words[words.length - 1]];
  return letters.join("").toLocaleUpperCase();
}

/** Background colours for initials, all dark enough for white letters. */
export const AVATAR_COLORS = [
  "#e8590c", // orange
  "#d6336c", // pink
  "#7048e8", // violet
  "#1c7ed6", // blue
  "#0c8599", // teal
  "#2f9e44", // green
  "#c2255c", // raspberry
  "#5f3dc4", // indigo
] as const;

/**
 * The colour for a contact's initials. Stable per name, so the same person is always
 * the same colour and can be recognised at a glance.
 */
export function avatarColor(name: string): string {
  let hash = 0;
  for (const ch of name) {
    hash = (hash * 31 + ch.codePointAt(0)!) | 0;
  }
  return AVATAR_COLORS[Math.abs(hash) % AVATAR_COLORS.length];
}
