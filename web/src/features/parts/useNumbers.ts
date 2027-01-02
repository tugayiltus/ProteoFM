import { useRef } from 'react';
import { ApiError } from '../../api/client';
import { explained } from '../../shell/explained';

const BAD_REQUEST = 400;

export const refused = (fields: Record<string, string[]>) => new ApiError(BAD_REQUEST, 'validation.failed', fields);

/** Reads numbers. A text that is none stays with its input, so it must stop the form instead of the value before it. */
export function useNumbers() {
  const wrong = useRef<Record<string, boolean>>({});
  return {
    watch: (name: string) => (error: object | null) => {
      wrong.current[name] = error !== null;
    },
    /** Stops the form while a shown input holds a text that is no number, or with the other code no value of its own kind. */
    check: (names: readonly string[], code = 'number') => {
      const found = names.filter((name) => wrong.current[name]);
      if (found.length > 0) {
        throw refused(Object.fromEntries(found.map((name) => [name, [code]])));
      }
    },
    /** Says beside the field what a quantity must be, or with another code what else is wrong. The general text would speak of a list. */
    explain: async (names: readonly string[], send: () => Promise<unknown>, code = 'stock_quantity') => {
      await explained(names, code, send);
    },
  };
}

export type Numbers = ReturnType<typeof useNumbers>;
