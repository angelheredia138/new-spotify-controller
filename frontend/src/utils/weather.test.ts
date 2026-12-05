import { describe, expect, it } from "vitest";
import { describeWeather, formatTemperature } from "./weather";

describe("describeWeather", () => {
  it.each([
    [0, "Clear", "clear"],
    [2, "Partly cloudy", "partly-cloudy"],
    [3, "Overcast", "cloudy"],
    [45, "Fog", "fog"],
    [53, "Drizzle", "drizzle"],
    [63, "Rain", "rain"],
    [65, "Heavy rain", "rain"],
    [81, "Showers", "rain"],
    [73, "Snow", "snow"],
    [95, "Thunderstorm", "storm"],
  ])("code %i is %s", (code, label, icon) => {
    expect(describeWeather(code)).toEqual({ label, icon });
  });

  it("falls back to a neutral description for unknown codes", () => {
    expect(describeWeather(42)).toEqual({ label: "Cloudy", icon: "cloudy" });
  });
});

describe("formatTemperature", () => {
  it("rounds to whole degrees", () => {
    expect(formatTemperature(64.34)).toBe("64°");
    expect(formatTemperature(64.5)).toBe("65°");
  });

  it("never prints negative zero", () => {
    expect(formatTemperature(-0.4)).toBe("0°");
  });

  it("keeps real negatives", () => {
    expect(formatTemperature(-3.6)).toBe("-4°");
  });
});
