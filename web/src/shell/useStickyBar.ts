import { useRef, type FocusEvent } from 'react';

/** What a form needs for the bar with its next step: the place of the bar, and the handler that keeps the focus out from behind it. */
export function useStickyBar() {
  const bar = useRef<HTMLDivElement>(null);
  /** An input that gets the focus behind the bar is moved to where it can be seen. */
  const uncover = ({ target }: FocusEvent<HTMLElement>) => {
    if (bar.current && !bar.current.contains(target) && target.getBoundingClientRect().bottom > bar.current.getBoundingClientRect().top) {
      target.scrollIntoView({ block: 'center' });
    }
  };
  return { bar, uncover };
}
