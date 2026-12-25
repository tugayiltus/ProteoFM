import { useEffect, useState } from 'react';

const TYPING_PAUSE_MS = 250;

/** The value after the person has paused typing, so that not every key asks the server. */
export function useDebounced(value: string): string {
  const [settled, setSettled] = useState(value);
  useEffect(() => {
    const timer = setTimeout(() => setSettled(value), TYPING_PAUSE_MS);
    return () => clearTimeout(timer);
  }, [value]);
  return settled;
}
