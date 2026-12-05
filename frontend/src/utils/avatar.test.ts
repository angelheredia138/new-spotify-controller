import { describe, expect, it } from "vitest";
import { AVATAR_COLORS, avatarColor, initialsFor } from "./avatar";

describe("initialsFor", () => {
  it.each([
    ["Alex", "A"],
    ["kit ♡", "K"],
    ["John Smith", "JS"],
    ["Mary Anne Jones", "MJ"],
    ["♡ kit", "K"],
    ["José", "J"],
    ["+1 (520) 555-0100", ""],
    ["", ""],
  ])("%s → %s", (name, expected) => {
    expect(initialsFor(name)).toBe(expected);
  });
});

describe("avatarColor", () => {
  it("is stable for a name", () => {
    expect(avatarColor("Alex")).toBe(avatarColor("Alex"));
  });

  it("always picks one of the palette", () => {
    for (const name of ["a", "Alex", "kit ♡", "John Smith", ""]) {
      expect(AVATAR_COLORS).toContain(avatarColor(name));
    }
  });

  it("spreads different names across the palette", () => {
    const names = ["Ann", "Ben", "Cat", "Dan", "Eve", "Fay", "Gus", "Hal", "Ivy", "Jo"];
    expect(new Set(names.map(avatarColor)).size).toBeGreaterThan(3);
  });
});
