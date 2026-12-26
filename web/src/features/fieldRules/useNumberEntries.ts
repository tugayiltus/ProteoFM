import { useRef } from 'react';
import { ApiError } from '../../api/client';

const BAD_REQUEST = 400;

/** Watches the number fields of a dialog. A text that is no number stays with its field, so the number before it must not be saved. */
export function useNumberEntries() {
  const wrong = useRef(new Set<string>());
  return {
    /** The field reports nothing wrong any more when it goes away. */
    watch: (name: string) => (error: object | null) => {
      if (error) {
        wrong.current.add(name);
      } else {
        wrong.current.delete(name);
      }
    },
    requireReadable: () => {
      if (wrong.current.size > 0) {
        throw new ApiError(BAD_REQUEST, 'validation.failed', Object.fromEntries([...wrong.current].map((name) => [name, ['invalid']])));
      }
    },
  };
}

export type NumberEntries = ReturnType<typeof useNumberEntries>;
