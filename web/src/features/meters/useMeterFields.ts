import { useRef, useState } from 'react';
import { ApiError } from '../../api/client';
import { useDates } from '../../shell/useDates';
import { clockTime, latestClearTime, onlyInstantOf } from '../../shell/zonedTime';

const BAD_REQUEST = 400;
const refused = (fields: Record<string, string[]>) => new ApiError(BAD_REQUEST, 'validation.failed', fields);

/** Reads numbers and times. A text that is none stays with its input, so it must stop the form instead of the value before it. */
export function useMeterFields() {
  const { timeZone } = useDates();
  const [now] = useState(() => clockTime(latestClearTime(Date.now(), timeZone), timeZone));
  const wrong = useRef<Record<string, boolean>>({});
  return {
    timeZone,
    /** The time at which the form was opened, as the clocks of the person show it. */
    now,
    watch: (name: string) => (error: object | null) => {
      wrong.current[name] = error !== null;
    },
    /** Stops the form while a shown input holds a text that it cannot read. */
    check: (names: readonly string[]) => {
      const found = names.filter((name) => wrong.current[name]);
      if (found.length > 0) {
        throw refused(Object.fromEntries(found.map((name) => [name, ['invalid']])));
      }
    },
    /** The instant of a time, or an error beside its field when the clocks show it twice or never. */
    instantFrom: (name: string, clock: string) => {
      const instant = onlyInstantOf(clock, timeZone);
      if (instant === null) {
        throw refused({ [name]: ['clock_change'] });
      }

      return instant;
    },
  };
}

export type MeterFields = ReturnType<typeof useMeterFields>;
