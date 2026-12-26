import { useEffect, useState } from 'react';

const ADD = 'add';

/** Gives the focus a new place after an entry of a list is removed: the entry before it, or the button that adds one. */
export function useFocusAfterRemoval() {
  const [parts] = useState(() => new Map<string, HTMLElement>());
  const [target, setTarget] = useState<{ key: string } | null>(null);
  useEffect(() => {
    if (target) {
      (parts.get(target.key) ?? parts.get(ADD))?.focus();
    }
  }, [target, parts]);
  const partOf = (key: string) => (element: HTMLElement | null) => {
    if (element) {
      parts.set(key, element);
    } else {
      parts.delete(key);
    }
  };
  return {
    partOf,
    addButton: partOf(ADD),
    /** The keys of the list before the removal, and the place of the entry that goes. */
    onRemoved: (keys: readonly string[], index: number) => setTarget({ key: keys[index - 1] ?? ADD }),
  };
}
