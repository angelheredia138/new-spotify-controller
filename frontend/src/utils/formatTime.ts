/**
 * Converts milliseconds to a "m:ss" formatted time string.
 *
 * @example formatTime(83000) -> "1:23"
 * @example formatTime(0) -> "0:00"
 */
export function formatTime(ms: number): string {
  const totalSeconds = Math.floor(ms / 1000);
  const minutes = Math.floor(totalSeconds / 60);
  const seconds = totalSeconds % 60;
  return `${minutes}:${seconds.toString().padStart(2, "0")}`;
}
