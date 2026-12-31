import { useEffect, useRef } from 'react';

/**
 * Moves the focus to the title when an action of this person has taken its own button away. A question that closes then leads
 * the focus to a neighbour, which can be a field further down that has nothing to do with the result.
 * When somebody else causes the same change, the focus stays where it is.
 */
export function useTitleAfter(isDone: boolean) {
  const isOwn = useRef(false);
  useEffect(() => {
    if (!isDone || !isOwn.current) {
      return undefined;
    }
    isOwn.current = false;
    const timer = setTimeout(() => document.querySelector('h1')?.focus());
    return () => clearTimeout(timer);
  }, [isDone]);
  return async (action: () => Promise<void>) => {
    isOwn.current = true;
    try {
      await action();
    } catch (error) {
      isOwn.current = false;
      throw error;
    }
  };
}
