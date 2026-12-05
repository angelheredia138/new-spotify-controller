/**
 * Eats the click that lifting a finger produces. A long press or a wake-up tap usually
 * changes what's on screen, and that click would otherwise land on whatever now sits
 * under the finger.
 */
export function swallowNextClick(): void {
  const swallow = (e: MouseEvent) => {
    e.preventDefault();
    e.stopPropagation();
    window.removeEventListener("click", swallow, true);
  };
  window.addEventListener("click", swallow, true);
  // If no click comes (the finger slid off), stop waiting for one.
  setTimeout(() => window.removeEventListener("click", swallow, true), 1500);
}
