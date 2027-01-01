import { useCallback, useEffect, useState } from 'react';

/** Says under a name whether something of the page is not saved yet. */
export type MarkPending = (name: string, isPending: boolean) => void;

/** What is entered for the work that follows. It goes with the hand-in, so neither a signature nor the hand-in waits for it. */
export const FOLLOW_UP = 'follow-up';

/** Everything of the page that waits to be saved, beside the answers. */
export function usePending(): [ReadonlySet<string>, MarkPending] {
  const [pending, setPending] = useState<ReadonlySet<string>>(new Set());
  const mark = useCallback<MarkPending>((name, isPending) => setPending((current) => {
    if (current.has(name) === isPending) {
      return current;
    }

    return new Set(isPending ? [...current, name] : [...current].filter((one) => one !== name));
  }), []);
  return [pending, mark];
}

/** Reports one part of the page as long as it is shown. */
export function useMarkPending(mark: MarkPending, name: string, isPending: boolean) {
  useEffect(() => {
    mark(name, isPending);
    return () => mark(name, false);
  }, [mark, name, isPending]);
}
