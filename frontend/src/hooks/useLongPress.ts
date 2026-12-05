import { useCallback, useEffect, useRef } from "react";
import { swallowNextClick } from "../utils/swallowClick";

/** How long a press must last to count as a long press. */
const LONG_PRESS_MS = 600;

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
