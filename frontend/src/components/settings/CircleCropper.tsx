import { forwardRef, useImperativeHandle, useRef, useState } from "react";
import { centredOffset, clampOffset, coverScale, sourceSquare, zoomAround, type Point } from "../../utils/crop";

/** The viewport's side on screen, in CSS pixels. */
const VIEW = 280;
/** The saved photo's side, in pixels. */
const OUTPUT = 512;
const MAX_ZOOM = 5;

/** What the parent can ask of the cropper. */
export interface CircleCropperHandle {
  /** The circle as a PNG, transparent outside it. */
  toBlob: () => Promise<Blob>;
}

/**
 * Fits a picture into a circle: drag to move, pinch or use the slider to zoom. Made for
 * screenshots of the iOS contact circle on grey, which zoom in until the circle fills
 * the ring. Give it a `key` per picture so a new one starts centred.
 */
export const CircleCropper = forwardRef<CircleCropperHandle, { image: HTMLImageElement }>(
  function CircleCropper({ image }, ref) {
    const width = image.naturalWidth;
    const height = image.naturalHeight;
    const base = coverScale(width, height, VIEW);

    const [zoom, setZoom] = useState(1);
    const [offset, setOffset] = useState<Point>(() => centredOffset(width, height, base, VIEW));
    const pointers = useRef(new Map<number, Point>());
    const gesture = useRef<{ distance: number; zoom: number } | null>(null);

    const scale = base * zoom;

    const applyZoom = (nextZoom: number, focal: Point) => {
      const clamped = Math.min(MAX_ZOOM, Math.max(1, nextZoom));
      setOffset((current) =>
        clampOffset(zoomAround(current, base * zoom, base * clamped, focal), width, height, base * clamped, VIEW),
      );
      setZoom(clamped);
    };

    useImperativeHandle(ref, () => ({
      toBlob: () =>
        new Promise<Blob>((resolve, reject) => {
          const canvas = document.createElement("canvas");
          canvas.width = OUTPUT;
          canvas.height = OUTPUT;
          const context = canvas.getContext("2d");
          if (!context) {
            reject(new Error("This browser can't crop pictures."));
            return;
          }

          context.beginPath();
          context.arc(OUTPUT / 2, OUTPUT / 2, OUTPUT / 2, 0, Math.PI * 2);
          context.clip();
          const square = sourceSquare(offset, scale, VIEW);
          context.drawImage(image, square.x, square.y, square.size, square.size, 0, 0, OUTPUT, OUTPUT);
          canvas.toBlob((blob) => (blob ? resolve(blob) : reject(new Error("Couldn't make the photo."))), "image/png");
        }),
    }));

    const local = (e: React.PointerEvent): Point => {
      const rect = e.currentTarget.getBoundingClientRect();
      return { x: e.clientX - rect.left, y: e.clientY - rect.top };
    };

    const onPointerDown = (e: React.PointerEvent) => {
      e.currentTarget.setPointerCapture(e.pointerId);
      pointers.current.set(e.pointerId, local(e));
      gesture.current = null;
    };

    const onPointerMove = (e: React.PointerEvent) => {
      const previous = pointers.current.get(e.pointerId);
      if (!previous) return;
      const point = local(e);
      pointers.current.set(e.pointerId, point);

      const all = [...pointers.current.values()];
      if (all.length === 1) {
        setOffset((current) =>
          clampOffset({ x: current.x + point.x - previous.x, y: current.y + point.y - previous.y }, width, height, scale, VIEW),
        );
      } else if (all.length === 2) {
        const [a, b] = all;
        const distance = Math.hypot(a.x - b.x, a.y - b.y);
        gesture.current ??= { distance, zoom };
        applyZoom(gesture.current.zoom * (distance / gesture.current.distance), { x: (a.x + b.x) / 2, y: (a.y + b.y) / 2 });
      }
    };

    const onPointerUp = (e: React.PointerEvent) => {
      pointers.current.delete(e.pointerId);
      gesture.current = null;
    };

    return (
      <div className="flex flex-col items-center gap-4">
        <div
          className="relative cursor-grab touch-none select-none overflow-hidden rounded-2xl bg-black"
          style={{ width: VIEW, height: VIEW }}
          onPointerDown={onPointerDown}
          onPointerMove={onPointerMove}
          onPointerUp={onPointerUp}
          onPointerCancel={onPointerUp}
        >
          <img
            src={image.src}
            alt=""
            draggable={false}
            className="pointer-events-none absolute left-0 top-0 max-w-none origin-top-left"
            style={{ width, height, transform: `translate(${offset.x}px, ${offset.y}px) scale(${scale})` }}
          />
          {/* Darkens everything outside the circle. */}
          <div
            className="pointer-events-none absolute inset-0 rounded-full ring-2 ring-white/80"
            style={{ boxShadow: "0 0 0 9999px rgb(0 0 0 / 0.6)" }}
          />
        </div>
        <input
          type="range"
          min={1}
          max={MAX_ZOOM}
          step={0.01}
          value={zoom}
          onChange={(e) => applyZoom(Number(e.target.value), { x: VIEW / 2, y: VIEW / 2 })}
          className="w-64 accent-accent"
          aria-label="Zoom"
        />
      </div>
    );
  },
);
