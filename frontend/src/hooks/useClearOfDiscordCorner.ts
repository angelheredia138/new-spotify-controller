import { useEffect, useRef, useState } from "react";

/** Space left between the Discord corner and the content below it. */
const GAP_PX = 12;

/**
 * Keeps an element's content clear of the Discord corner (call box, calls in progress),
 * which floats over the top-left of every page and grows with the call.
 *
 * @returns a ref for the element, and the top padding it needs: zero when there's no
 *   corner or the element starts below it.
 */
export function useClearOfDiscordCorner<T extends HTMLElement>() {
  const ref = useRef<T>(null);
  const [padding, setPadding] = useState(0);

  useEffect(() => {
    let frame = 0;

    const measure = () => {
      cancelAnimationFrame(frame);
      frame = requestAnimationFrame(() => {
        const corner = document.querySelector<HTMLElement>("[data-discord-corner]");
        const element = ref.current;
        if (!corner || !element) {
          setPadding(0);
          return;
        }

        // The element's own top, before any padding this hook added.
        const top = element.getBoundingClientRect().top;
        setPadding(Math.max(0, Math.ceil(corner.getBoundingClientRect().bottom - top + GAP_PX)));
      });
    };

    measure();

    // The corner comes and goes with calls, and grows with their participants.
    const observer = new MutationObserver(measure);
    observer.observe(document.body, { childList: true, subtree: true });
    window.addEventListener("resize", measure);

    return () => {
      cancelAnimationFrame(frame);
      observer.disconnect();
      window.removeEventListener("resize", measure);
    };
  }, []);

  return { ref, padding };
}
