import { useRef } from 'react';
import { ApiError } from '../../api/client';
import { onlyInstantOf } from '../../shell/zonedTime';

const BAD_REQUEST = 400;

const refused = (names: readonly string[], code: string) => (
  new ApiError(BAD_REQUEST, 'validation.failed', Object.fromEntries(names.map((name) => [name, [code]])))
);

/** A time that was recorded before, with its text on the clock. Unchanged it goes back as it came, with its seconds. */
export interface KnownTime { clock: string; instant: string }

/** Reads times of the clocks of a site, and refuses those that are no time or that happen twice or never on that day. */
export function useSiteTimes<N extends string>(timeZone: string, known: Partial<Record<N, KnownTime>> = {}) {
  // An input keeps a text that is no time to itself, so the form would send the time before it.
  const wrongEntries = useRef(new Set<N>());
  return {
    onEntry: (name: N, isWrong: boolean) => {
      if (isWrong) {
        wrongEntries.current.add(name);
      } else {
        wrongEntries.current.delete(name);
      }
    },
    /** The instants of the clock times. An empty time stays without one. */
    read: (values: Record<N, string>): Record<N, string | null> => {
      const names = Object.keys(values) as N[];
      const wrong = names.filter((name) => wrongEntries.current.has(name));
      if (wrong.length > 0) {
        throw refused(wrong, 'invalid');
      }

      const instants = names.map((name) => {
        const before = known[name];
        const clock = values[name];
        return [name, before && before.clock === clock ? before.instant : clock && onlyInstantOf(clock, timeZone)] as const;
      });
      const unclear = instants.filter(([, instant]) => instant === null).map(([name]) => name);
      if (unclear.length > 0) {
        throw refused(unclear, 'clock_change');
      }

      return Object.fromEntries(instants.map(([name, instant]) => [name, instant || null])) as Record<N, string | null>;
    },
  };
}
