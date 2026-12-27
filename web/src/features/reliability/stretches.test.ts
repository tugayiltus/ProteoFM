import { expect, test } from 'vitest';
import { marksOf, minutesOf, type Stretch } from './stretches';

const DAY: Stretch[] = [
  { from: '2026-12-01T00:00:00Z', to: '2026-12-01T06:00:00Z', condition: 'Running' },
  { from: '2026-12-01T06:00:00Z', to: '2026-12-01T12:00:00Z', condition: 'UnplannedStop' },
  { from: '2026-12-01T12:00:00Z', to: '2026-12-02T00:00:00Z', condition: 'Running' },
];

test('every stretch takes its part of the whole time', () => {
  expect(marksOf(DAY, 'Running').map(({ start, length }) => [start, length])).toEqual([[0, 25], [50, 50]]);
  expect(marksOf(DAY, 'UnplannedStop').map(({ start, length }) => [start, length])).toEqual([[25, 25]]);
  expect(marksOf(DAY, 'PlannedStop')).toEqual([]);
});

test('a very short stop at the end can be seen and stays inside', () => {
  const [mark] = marksOf([
    { from: '2026-01-01T00:00:00Z', to: '2026-12-31T23:59:00Z', condition: 'Running' },
    { from: '2026-12-31T23:59:00Z', to: '2027-01-01T00:00:00Z', condition: 'PlannedStop' },
  ], 'PlannedStop');
  expect(mark?.length).toBeGreaterThan(0.1);
  expect((mark?.start ?? 0) + (mark?.length ?? 0)).toBeLessThanOrEqual(100);
});

test('no stretches give no marks', () => {
  expect(marksOf([], 'Running')).toEqual([]);
});

test('the length counts real time', () => {
  expect(minutesOf({ from: '2026-03-29T00:30:00Z', to: '2026-03-29T02:00:00Z', condition: 'Running' })).toBe(90);
});
