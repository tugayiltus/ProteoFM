import { useEffect, useRef } from 'react';

/** Moves the focus to the heading of a part of the page each time somebody opens it. Zero means that nobody has. */
export function useFocusOnVisit(visit: number) {
  const heading = useRef<HTMLHeadingElement>(null);
  useEffect(() => {
    if (visit > 0) {
      heading.current?.focus();
    }
  }, [visit]);
  return heading;
}
