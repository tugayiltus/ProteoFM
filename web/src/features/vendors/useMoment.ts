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
    instantOf: (name: string, clock: string) => {
      const instant = onlyInstantOf(clock, timeZone);
      if (isWrong.current || instant === null) {
        throw refused({ [name]: [isWrong.current ? 'invalid' : 'clock_change'] });
      }

      return instant;
    },
  };
}
