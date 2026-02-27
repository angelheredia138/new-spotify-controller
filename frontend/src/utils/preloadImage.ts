/**
 * Preloads an image by creating an offscreen Image element and waiting
 * for the browser to finish downloading it. This prevents a flash of
 * no-image when transitioning backgrounds.
 */
export function preloadImage(url: string): Promise<void> {
  return new Promise((resolve, reject) => {
    const img = new Image();
    img.onload = () => resolve();
    img.onerror = reject;
    img.src = url;
  });
}
