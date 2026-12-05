import { useCallback, useEffect, useRef } from "react";

/** How long a press must last to count as a long press. */
const LONG_PRESS_MS = 600;

/**
 * Eats the click that lifting the finger produces. A long press usually opens something
 * (a new screen, a sheet), and that click would otherwise land on whatever now sits
 * under the finger.
 */
function swallowNextClick(): void {
  const swallow = (e: MouseEvent) => {
    e.preventDefault();
    e.stopPropagation();
    window.removeEventListener("click", swallow, true);
  };
  window.addEventListener("click", swallow, true);
  // If no click comes (the finger slid off), stop waiting for one.
  setTimeout(() => window.removeEventListener("click", swallow, true), 1500);
}

/**
 * Pointer handlers that call `onLongPress` once a finger (or mouse button) has stayed
 * down long enough. Moving off the element or lifting early cancels it.
 */
export function useLongPress(onLongPress: () => void, ms: number = LONG_PRESS_MS) {
  const timer = useRef<ReturnType<typeof setTimeout> | null>(null);

  const cancel = useCallback(() => {
    if (timer.current !== null) {
      clearTimeout(timer.current);
      timer.current = null;
    }
  }, []);

  const start = useCallback(() => {
    cancel();
    timer.current = setTimeout(() => {
      timer.current = null;
      swallowNextClick();
      onLongPress();
    }, ms);
  }, [cancel, onLongPress, ms]);

  useEffect(() => cancel, [cancel]);

  return {
    onPointerDown: start,
    onPointerUp: cancel,
    onPointerLeave: cancel,
    onPointerCancel: cancel,
    onContextMenu: (e: React.MouseEvent) => e.preventDefault(),
  };
}
