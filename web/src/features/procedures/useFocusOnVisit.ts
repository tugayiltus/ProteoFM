import { useEffect, useRef } from 'react';

/** Moves the focus to the heading or the button of a part of the page each time somebody is led there. Zero means that nobody is. */
export function useFocusOnVisit<T extends HTMLElement = HTMLHeadingElement>(visit: number) {
  const target = useRef<T>(null);
  useEffect(() => {
    if (visit > 0) {
      target.current?.focus();
    }
  }, [visit]);
  return target;
}
