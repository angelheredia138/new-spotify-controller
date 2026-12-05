import { describe, expect, it } from "vitest";
import { centredOffset, clampOffset, coverScale, sourceSquare, zoomAround } from "./crop";

describe("circle cropper geometry", () => {
  it("covers the viewport with the picture's short side", () => {
    expect(coverScale(1000, 500, 250)).toBe(0.5);
    expect(coverScale(300, 600, 300)).toBe(1);
  });

  it("centres a wide picture", () => {
    expect(centredOffset(1000, 500, 0.5, 250)).toEqual({ x: -125, y: 0 });
  });

  it("never lets an edge show inside the viewport", () => {
    // 1000×500 at 0.5 is 500×250 on screen over a 250 viewport.
    expect(clampOffset({ x: 40, y: 10 }, 1000, 500, 0.5, 250)).toEqual({ x: 0, y: 0 });
    expect(clampOffset({ x: -400, y: -30 }, 1000, 500, 0.5, 250)).toEqual({ x: -250, y: 0 });
    expect(clampOffset({ x: -100, y: 0 }, 1000, 500, 0.5, 250)).toEqual({ x: -100, y: 0 });
  });

  it("zooms around a point that stays put", () => {
    const offset = { x: -100, y: -50 };
    const focal = { x: 125, y: 125 };
    const zoomed = zoomAround(offset, 0.5, 1, focal);
    // The picture point under the focal point is the same before and after.
    expect((focal.x - offset.x) / 0.5).toBe((focal.x - zoomed.x) / 1);
    expect((focal.y - offset.y) / 0.5).toBe((focal.y - zoomed.y) / 1);
  });

  it("reads back the picture square under the viewport", () => {
    expect(sourceSquare({ x: -125, y: 0 }, 0.5, 250)).toEqual({ x: 250, y: 0, size: 500 });
    expect(sourceSquare({ x: -300, y: -100 }, 2, 250)).toEqual({ x: 150, y: 50, size: 125 });
  });
});
