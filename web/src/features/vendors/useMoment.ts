import { useRef } from 'react';
import { onlyInstantOf } from '../../shell/zonedTime';
import { refused } from '../parts/useNumbers';

/** Reads a moment by the clocks of one time zone. A text that is no time stays with its input, so it must stop the form. */
export function useMoment(timeZone: string) {
  const isWrong = useRef(false);
  return {
    timeZone,
    watch: (error: object | null) => {
      isWrong.current = error !== null;
    },
    /** An unchanged time goes back as it came, because the field knows no seconds. An unread text leaves the value unchanged, too. */
    instantOf: (name: string, clock: string, before?: { clock: string; instant: string }) => {
      if (isWrong.current) {
        throw refused({ [name]: ['invalid'] });
      }

      if (clock === before?.clock) {
        return before.instant;
      }

      const instant = onlyInstantOf(clock, timeZone);
      if (instant === null) {
        throw refused({ [name]: ['clock_change'] });
      }

      return instant;
    },
  };
}
