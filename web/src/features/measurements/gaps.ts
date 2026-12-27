import type { MeasurementPoint } from './measurements';

const DAY_MS = 24 * 60 * 60 * 1000;
/** One reading may be left out. When two are missing, a line between the values would tell something that nobody measured. */
const MISSED = 2;

/** So many days without a reading are a gap. */
export const gapDays = (intervalDays: number) => MISSED * intervalDays;

/** Gives the points on both sides of a gap different lines. The points are the oldest first. */
export function withLines(points: readonly MeasurementPoint[], intervalDays: number) {
  const longest = gapDays(intervalDays) * DAY_MS;
  let line = 0;
  return points.map((point, index) => {
    const before = points[index - 1];
    if (before && Date.parse(point.observedAt) - Date.parse(before.observedAt) > longest) {
      line += 1;
    }

    return { ...point, line };
  });
}
