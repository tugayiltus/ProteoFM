import { expect, test } from 'vitest';
import { withLines } from './gaps';

const point = (day: string) => ({ readingId: day, observedAt: `${day}T08:00:00Z`, value: 5, isOutside: false, alarmId: null });
const linesOf = (days: string[], intervalDays: number) => withLines(days.map(point), intervalDays).map(({ line }) => line);

test('one reading that is missing keeps the line, two of them break it', () => {
  expect(linesOf(['2026-12-01', '2026-12-08', '2026-12-22'], 7)).toEqual([0, 0, 0]);
  expect(linesOf(['2026-12-01', '2026-12-08', '2026-12-23'], 7)).toEqual([0, 0, 1]);
});

test('every gap begins another line', () => {
  expect(linesOf(['2026-12-01', '2026-12-04', '2026-12-07', '2026-12-08'], 1)).toEqual([0, 1, 2, 2]);
  expect(linesOf([], 7)).toEqual([]);
});
