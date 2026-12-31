const WHOLE = 100;
/** Something that lasted an hour in a range of months still has to be seen. */
const SHORTEST = 0.4;

/** What stood out and came back, or still stood out when the server looked last. */
export interface Lasting { observedAt: string; checkedAt: string; endedAt: string | null }

export const endOf = ({ checkedAt, endedAt }: Lasting) => endedAt ?? checkedAt;

/** The time from the first of them to the last one. */
export function rangeOf(rows: readonly Lasting[]): { from: string; to: string } | null {
  const [first] = rows;
  if (!first) {
    return null;
  }

  const earlier = (one: string, other: string) => (Date.parse(other) < Date.parse(one) ? other : one);
  const later = (one: string, other: string) => (Date.parse(other) > Date.parse(one) ? other : one);
  return {
    from: rows.map(({ observedAt }) => observedAt).reduce(earlier, first.observedAt),
    to: rows.map(endOf).reduce(later, endOf(first)),
  };
}

/** Where one of them stands in the range, from 0 to 100. A very short one gets the shortest length that can be seen. */
export function barOf(row: Lasting, { from, to }: { from: string; to: string }) {
  const beginning = Date.parse(from);
  const whole = Date.parse(to) - beginning;
  if (whole <= 0) {
    return { start: 0, length: WHOLE };
  }

  const start = ((Date.parse(row.observedAt) - beginning) * WHOLE) / whole;
  const length = Math.max(((Date.parse(endOf(row)) - Date.parse(row.observedAt)) * WHOLE) / whole, SHORTEST);
  return { start: Math.min(start, WHOLE - length), length };
}
