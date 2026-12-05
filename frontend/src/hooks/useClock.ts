import { useEffect, useState } from "react";
import { msUntilNextMinute } from "../utils/clock";

/**
 * The current time, refreshed as each minute begins.
 *
 * Each wake-up is scheduled against the wall clock rather than with a fixed interval,
 * so the display never drifts behind over a day of uptime and catches up at once after
 * the screen or tab was throttled.
 */
export function useClock(): Date {
  const [now, setNow] = useState(() => new Date());

  useEffect(() => {
    let timeoutId: ReturnType<typeof setTimeout>;

    const schedule = () => {
      // A few ms past the boundary, so the new minute has definitely begun.
      timeoutId = setTimeout(() => {
        setNow(new Date());
        schedule();
      }, msUntilNextMinute(new Date()) + 20);
    };

    schedule();
    return () => clearTimeout(timeoutId);
  }, []);

  return now;
}
