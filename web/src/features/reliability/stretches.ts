/** What an asset did. The chart shows one lane for each of them, always in this order. */
export const CONDITIONS = ['Running', 'PlannedStop', 'UnplannedStop'] as const;
export type Condition = (typeof CONDITIONS)[number];
/** Words stand beside every one of them, so no color carries the meaning alone. */
export const CONDITION_COLORS = {
  Running: 'var(--color-success)', PlannedStop: 'var(--color-warning)', UnplannedStop: 'var(--color-error)',
} as const satisfies Record<Condition, string>;

/** Time without a change. The stretches of an answer have no gaps between them. */
export interface Stretch { from: string; to: string; condition: Condition }

/** The part of a lane that one stretch takes, from 0 to 100. */
export interface Mark { start: number; length: number; stretch: Stretch }

const WHOLE = 100;
/** A stop of minutes in a range of months still has to be seen. */
const SHORTEST = 0.4;
const MINUTE = 60_000;

export const minutesOf = ({ from, to }: Stretch) => (Date.parse(to) - Date.parse(from)) / MINUTE;

/** Where the stretches of one condition stand in the whole time. A very short one gets the shortest length that can be seen. */
export function marksOf(stretches: readonly Stretch[], condition: Condition): Mark[] {
  const first = stretches[0];
  const last = stretches.at(-1);
  if (!first || !last) {
    return [];
  }

  const beginning = Date.parse(first.from);
  const whole = Date.parse(last.to) - beginning;
  if (whole <= 0) {
    return [];
  }

  return stretches.filter((stretch) => stretch.condition === condition).map((stretch) => {
    const length = Math.max((minutesOf(stretch) * MINUTE * WHOLE) / whole, SHORTEST);
    const start = ((Date.parse(stretch.from) - beginning) * WHOLE) / whole;
    return { start: Math.min(start, WHOLE - length), length, stretch };
  });
}
