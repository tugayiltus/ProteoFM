import { useEffect, useState, type RefObject } from 'react';

const ADD = 'add';

/**
 * Gives the focus a new place after an entry of a list is removed: the entry before it, or the button that adds one. Where nothing
 * can be added, it is the entry that comes next, and in the end the part of the page around the list.
 */
export function useFocusAfterRemoval(home?: RefObject<HTMLElement | null>) {
  const [parts] = useState(() => new Map<string, HTMLElement>());
  const [target, setTarget] = useState<{ keys: (string | undefined)[] } | null>(null);
  useEffect(() => {
    if (target) {
      const part = target.keys.map((key) => key !== undefined && parts.get(key)).find(Boolean);
      (part || home?.current)?.focus();
    }
  }, [target, parts, home]);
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
    onRemoved: (keys: readonly string[], index: number) => setTarget({ keys: [keys[index - 1], ADD, keys[index + 1]] }),
  };
}
