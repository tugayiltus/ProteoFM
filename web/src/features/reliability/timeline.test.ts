import { expect, test } from 'vitest';
import { barOf, rangeOf } from './timeline';

const at = (day: number) => `2027-01-${String(day).padStart(2, '0')}T00:00:00Z`;
const ended = { observedAt: at(1), checkedAt: at(3), endedAt: at(3) };
const open = { observedAt: at(6), checkedAt: at(11), endedAt: null };

test('the range goes from the first unusual value to the last check, in any order', () => {
  expect(rangeOf([open, ended])).toEqual({ from: at(1), to: at(11) });
  expect(rangeOf([])).toBeNull();
});

test('a bar ends where the values came back, and an open one at its last check', () => {
  const range = { from: at(1), to: at(11) };

  expect(barOf(ended, range)).toEqual({ start: 0, length: 20 });
  expect(barOf(open, range)).toEqual({ start: 50, length: 50 });
});

test('a very short one can still be seen and stays inside the drawing', () => {
  const short = { observedAt: at(11), checkedAt: at(11), endedAt: null };

  expect(barOf(short, { from: at(1), to: at(11) })).toEqual({ start: 99.6, length: 0.4 });
  expect(barOf(short, { from: at(11), to: at(11) })).toEqual({ start: 0, length: 100 });
});
