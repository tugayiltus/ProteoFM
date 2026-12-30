import { useEffect, useEffectEvent } from 'react';

/** The clocks of the device and the server are never quite the same. */
const MARGIN_MS = 1000;
/** A timer of the browser cannot wait longer than this. No page stays open so long. */
const LONGEST_WAIT_MS = 2 ** 31 - 1;

/** Calls once when a time is over, also when that is already so. */
export function useAfterEnd(endsAt: string | null, call: () => void) {
  const end = useEffectEvent(call);
  useEffect(() => {
    if (endsAt === null) {
      return undefined;
    }

    const wait = Math.max(0, Date.parse(endsAt) - Date.now()) + MARGIN_MS;
    if (wait > LONGEST_WAIT_MS) {
      return undefined;
    }

    const timer = setTimeout(end, wait);
    return () => clearTimeout(timer);
  }, [endsAt]);
}
