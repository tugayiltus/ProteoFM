import { useRef } from 'react';

/** One answer can have several inputs. It is unread as long as one of them is, so the last word of a single one is not enough. */
export function usePartErrors(report: ((error: object | null) => void) | undefined) {
  const errors = useRef<Record<string, object | null>>({});
  return (part: string) => (error: object | null) => {
    errors.current[part] = error;
    report?.(Object.values(errors.current).find((one) => one !== null) ?? null);
  };
}
