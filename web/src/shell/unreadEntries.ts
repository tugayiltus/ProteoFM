import { createContext, useCallback, useState } from 'react';

/** Takes the word of a number field whether it holds a text that is no number. The number before it stays in the editor then. */
export const UnreadEntries = createContext<(entry: string, isUnread: boolean) => void>(() => undefined);

/** Watches the number fields of an editor that has no form. While one of them cannot be read, the old number must not be saved. */
export function useUnreadEntries() {
  const [entries, setEntries] = useState<readonly string[]>([]);
  const report = useCallback((entry: string, isUnread: boolean) => {
    setEntries((current) => {
      if (current.includes(entry) === isUnread) {
        return current;
      }

      return isUnread ? [...current, entry] : current.filter((other) => other !== entry);
    });
  }, []);
  return { hasUnread: entries.length > 0, report };
}
