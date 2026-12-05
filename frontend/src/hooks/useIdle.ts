import { useCallback, useEffect, useRef, useState } from "react";

/** What counts as someone using the screen. */
const ACTIVITY_EVENTS = ["pointerdown", "keydown", "wheel"] as const;

/**
 * Whether nobody has touched the screen for `minutes` (0 or less: never idle).
 *
 * Activity only restarts the countdown while awake. Once idle, only `wake` ends it, so
 * the screen showing while idle decides what a tap does (a tap on a popup above it
 * stays a tap on the popup).
 */
export function useIdle(minutes: number): { isIdle: boolean; wake: () => void } {
  const [isIdle, setIsIdle] = useState(false);
  const timer = useRef<ReturnType<typeof setTimeout> | null>(null);
  const idleRef = useRef(false);

  const arm = useCallback(() => {
    if (timer.current !== null) clearTimeout(timer.current);
    timer.current = null;
    if (minutes > 0) {
      timer.current = setTimeout(() => {
        idleRef.current = true;
        setIsIdle(true);
      }, minutes * 60_000);
    }
  }, [minutes]);

  useEffect(() => {
    const onActivity = () => {
      if (!idleRef.current) arm();
    };
    arm();
    for (const name of ACTIVITY_EVENTS) window.addEventListener(name, onActivity, { capture: true, passive: true });
    return () => {
      for (const name of ACTIVITY_EVENTS) window.removeEventListener(name, onActivity, { capture: true });
      if (timer.current !== null) clearTimeout(timer.current);
    };
  }, [arm]);

  const wake = useCallback(() => {
    idleRef.current = false;
    setIsIdle(false);
    arm();
  }, [arm]);

  return { isIdle: isIdle && minutes > 0, wake };
}
