import { useRef } from 'react';
import { ApiError } from '../../api/client';
import { minuteOf } from '../workOrders/repetition';

const BAD_REQUEST = 400;

/** Reads the entries of `DateFields`. A text that is no date or no time stays with its input, so it must stop the form. */
export function useDateEntries() {
  const wrong = useRef({ day: false, localMinute: false });
  return {
    watch: (name: keyof typeof wrong.current) => (error: object | null) => {
      wrong.current[name] = error !== null;
    },
    /** The time of the day as the server wants it, or an error beside the field that cannot be read. */
    minuteFrom: (time: string) => {
      const minute = minuteOf(time);
      const names = [...(wrong.current.day ? ['day'] : []), ...(wrong.current.localMinute || minute === null ? ['localMinute'] : [])];
      if (names.length > 0 || minute === null) {
        throw new ApiError(BAD_REQUEST, 'validation.failed', Object.fromEntries(names.map((name) => [name, ['invalid']])));
      }

      return minute;
    },
  };
}
