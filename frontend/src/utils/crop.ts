/**
 * The circle cropper's geometry. The picture sits under a square viewport of side `view`
 * (the circle is inscribed in it), drawn at `scale` screen pixels per picture pixel with
 * its top-left corner at `offset` from the viewport's. The picture always covers the
 * viewport, so the circle never shows an empty edge.
 */

export interface Point {
  x: number;
  y: number;
}

/** The scale at which the picture just covers the viewport (zoom 1). */
export function coverScale(width: number, height: number, view: number): number {
  return view / Math.min(width, height);
}

/** Keeps the picture covering the viewport. */
export function clampOffset(offset: Point, width: number, height: number, scale: number, view: number): Point {
  const clamp = (value: number, size: number) => Math.min(0, Math.max(view - size * scale, value));
  return { x: clamp(offset.x, width), y: clamp(offset.y, height) };
}

/** The offset that keeps `focal` (a viewport point) on the same picture point across a zoom. */
export function zoomAround(offset: Point, oldScale: number, newScale: number, focal: Point): Point {
  const ratio = newScale / oldScale;
  return {
    x: focal.x - (focal.x - offset.x) * ratio,
    y: focal.y - (focal.y - offset.y) * ratio,
  };
}

/** The picture's centred offset at a scale. */
export function centredOffset(width: number, height: number, scale: number, view: number): Point {
  return { x: (view - width * scale) / 2, y: (view - height * scale) / 2 };
}

/** The square of the picture (in its own pixels) under the viewport. */
export function sourceSquare(offset: Point, scale: number, view: number): { x: number; y: number; size: number } {
  // "0 -" rather than a bare minus, so an offset of 0 reads back as 0, not -0.
  return { x: 0 - offset.x / scale, y: 0 - offset.y / scale, size: view / scale };
}
