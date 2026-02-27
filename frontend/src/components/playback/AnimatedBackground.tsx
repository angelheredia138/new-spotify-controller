import { useEffect, useRef, useState, useCallback } from "react";
import { preloadImage } from "../../utils/preloadImage";

/** Swipe direction for background transitions. */
export type SwipeDirection = "left" | "right" | "none";

interface AnimatedBackgroundProps {
  /** The image URL to display. */
  imageUrl: string | null;
  /** Direction of the swipe transition. */
  swipeDirection: SwipeDirection;
  /** Called when the transition animation completes. */
  onTransitionEnd?: () => void;
}

/**
 * Animation phase:
 * - idle:      only currentImage is shown, no animation
 * - preparing: new image is positioned off-screen (enter-from) with transitions
 *              disabled; old image is at center with transitions disabled
 * - animating: transitions enabled — new image slides to center, old slides out
 */
type Phase = "idle" | "preparing" | "animating";

/**
 * Animated full-screen background with directional swipe transitions.
 *
 * Uses a two-phase approach: first position layers without transition,
 * then enable transitions on the next frame so the browser animates
 * from the start position to the end position.
 */
export function AnimatedBackground({
  imageUrl,
  swipeDirection,
  onTransitionEnd,
}: AnimatedBackgroundProps) {
  const [currentImage, setCurrentImage] = useState<string | null>(imageUrl);
  const [previousImage, setPreviousImage] = useState<string | null>(null);
  const [phase, setPhase] = useState<Phase>("idle");

  // Persist direction across the prepare -> animate phase change
  const directionRef = useRef<SwipeDirection>("none");
  const prevUrlRef = useRef<string | null>(imageUrl);

  // Detect imageUrl changes and kick off the transition sequence
  useEffect(() => {
    if (imageUrl === prevUrlRef.current) return;

    const oldUrl = prevUrlRef.current;
    const newUrl = imageUrl;
    prevUrlRef.current = newUrl;

    // No image — clear everything, no animation
    if (!newUrl) {
      setCurrentImage(null);
      setPreviousImage(null);
      setPhase("idle");
      directionRef.current = "none";
      return;
    }

    // Use the swipe direction prop; fall back to "left" if not set
    directionRef.current = swipeDirection === "none" ? "left" : swipeDirection;

    preloadImage(newUrl)
      .then(() => {
        // Swap: old image becomes previousImage, new becomes currentImage
        setPreviousImage(oldUrl);
        setCurrentImage(newUrl);
        // Phase 1: position layers instantly (no CSS transition)
        setPhase("preparing");
      })
      .catch(() => {
        // Failed to load — update without animation
        setCurrentImage(newUrl);
      });
  }, [imageUrl, swipeDirection]);

  // Phase 2: on the next animation frame after "preparing", enable transitions
  useEffect(() => {
    if (phase !== "preparing") return;

    // Double-rAF ensures the browser has painted the "preparing" classes
    // (off-screen positions) before we switch to "animating" (on-screen targets).
    const id = requestAnimationFrame(() => {
      requestAnimationFrame(() => {
        setPhase("animating");
      });
    });
    return () => cancelAnimationFrame(id);
  }, [phase]);

  /** Called when the entering layer's CSS transition finishes. */
  const handleTransitionEnd = useCallback(() => {
    setPhase("idle");
    setPreviousImage(null);
    directionRef.current = "none";
    onTransitionEnd?.();
  }, [onTransitionEnd]);

  const dir = directionRef.current;

  /** Inline background-image style for a layer. */
  const bgStyle = (url: string | null): React.CSSProperties =>
    url ? { backgroundImage: `url(${url})` } : {};

  // --- CSS class computation ---

  /** Classes for the CURRENT (entering) image layer. */
  const currentClasses = (): string => {
    const base = "bg-layer";
    if (phase === "preparing") {
      // Instantly jump to off-screen enter position (no transition)
      return `${base} swipe-${dir}-enter no-transition`;
    }
    if (phase === "animating") {
      // Transition enabled -> slide to center
      return `${base} bg-layer-active`;
    }
    // idle — settled at center
    return `${base} bg-layer-active`;
  };

  /** Classes for the PREVIOUS (exiting) image layer. */
  const previousClasses = (): string => {
    const base = "bg-layer";
    if (phase === "preparing") {
      // Still at center, no transition
      return `${base} bg-layer-active no-transition`;
    }
    if (phase === "animating") {
      // Transition enabled -> slide out
      return `${base} swipe-${dir}-exit`;
    }
    // idle — hidden
    return `${base} no-transition opacity-0`;
  };

  return (
    <div className="pointer-events-none absolute inset-0 z-0 overflow-hidden">
      {/* Previous image layer (exits during transition) */}
      {previousImage && (
        <div
          className={previousClasses()}
          style={bgStyle(previousImage)}
          aria-hidden="true"
        />
      )}
      {/* Current image layer (enters during transition) */}
      <div
        className={currentClasses()}
        style={bgStyle(currentImage)}
        onTransitionEnd={
          phase === "animating" ? handleTransitionEnd : undefined
        }
        aria-hidden="true"
      />
    </div>
  );
}
