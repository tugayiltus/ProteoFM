/** A state with the way back and forth. */
export interface Steps<T> {
  past: readonly T[];
  now: T;
  next: readonly T[];
  /** Changes with the same name, one after the other, count as one step. */
  name?: string | undefined;
}

export const begin = <T>(now: T): Steps<T> => ({ past: [], now, next: [] });

export function change<T>(steps: Steps<T>, now: T, name?: string): Steps<T> {
  const goesOn = name !== undefined && name === steps.name;
  return { past: goesOn ? steps.past : [...steps.past, steps.now], now, next: [], name };
}

export function undo<T>(steps: Steps<T>): Steps<T> {
  const before = steps.past.at(-1);
  return before === undefined ? steps : { past: steps.past.slice(0, -1), now: before, next: [steps.now, ...steps.next] };
}

export function redo<T>(steps: Steps<T>): Steps<T> {
  const [after, ...rest] = steps.next;
  return after === undefined ? steps : { past: [...steps.past, steps.now], now: after, next: rest };
}
