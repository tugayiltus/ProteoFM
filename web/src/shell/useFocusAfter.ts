import { useEffect, useRef, type RefObject } from 'react';

/**
 * Moves the focus to the title of the page, or to the given element while it is there, when something has ended and the button that started it is gone.
 * Without this a keyboard starts again at the top of the page, and a screen reader says nothing.
 */
export function useFocusAfter(isBusy: boolean, target?: RefObject<HTMLElement | null>) {
  const wasBusy = useRef(isBusy);
  useEffect(() => {
    const hasEnded = wasBusy.current && !isBusy;
    wasBusy.current = isBusy;
    if (!hasEnded) {
      return undefined;
    }
    // A dialog that closes gives the focus back to its button a moment later, and only while nothing else has taken it.
    const timer = setTimeout(() => {
      if (document.activeElement === null || document.activeElement === document.body) {
        (target?.current ?? document.querySelector('h1'))?.focus();
      }
    });
    return () => clearTimeout(timer);
  }, [isBusy, target]);
}
