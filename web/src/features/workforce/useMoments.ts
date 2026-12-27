import { useRef } from 'react';
import { ApiError } from '../../api/client';
import { instantFor, type Start } from './schedule';

const BAD_REQUEST = 400;

const refused = (names: readonly string[], code: string) => (
  new ApiError(BAD_REQUEST, 'validation.failed', Object.fromEntries(names.map((name) => [name, [code]])))
);

/**
 * Reads times that a person has entered for the clocks of a site. An input keeps a text that is no time to itself, so it must stop the form.
 * A time that the form offered and that nobody changed keeps its instant.
 */
export function useMoments<K extends string>(names: readonly K[], timeZone: string, offered: Partial<Record<K, Start>> = {}) {
  const wrong = useRef(new Set<string>());
  return {
    /** Also for other inputs of the same form that can hold a wrong text. */
    watch: (name: string) => (error: object | null) => {
      if (error) {
        wrong.current.add(name);
      } else {
        wrong.current.delete(name);
      }
    },
    /** The instants of all fields, or an error beside those that cannot be read. */
    read: (values: Record<K, string>): Record<K, string> => {
      if (wrong.current.size > 0) {
        throw refused([...wrong.current], 'invalid');
      }

      const found = names.map((name) => [name, instantFor(values[name], offered[name] ?? null, timeZone)] as const);
      const unclear = found.filter(([, instant]) => instant === null).map(([name]) => name);
      if (unclear.length > 0) {
        throw refused(unclear, 'clock_change');
      }

      return Object.fromEntries(found) as Record<K, string>;
    },
  };
}
