import { expect, test } from 'vitest';
import { addDays, addMonths, lastOfMonth, mondayOf, weekFrom, weeksOfMonth } from './days';

test('a step of a month never jumps over a short month', () => {
  expect(addMonths('2027-01-31', 1)).toBe('2027-02-01');
  expect(addMonths('2027-01-31', -1)).toBe('2026-12-01');
  expect(lastOfMonth('2027-01-31')).toBe('2027-01-31');
  expect(lastOfMonth('2028-02-10')).toBe('2028-02-29');
});

test('a week starts on Monday, also in another month and for a Sunday', () => {
  expect(mondayOf('2027-01-03')).toBe('2026-12-28');
  expect(mondayOf('2027-01-04')).toBe('2027-01-04');
  expect(weekFrom('2026-12-28').at(-1)).toBe('2027-01-03');
  // The clocks change on 28 March 2027 in many countries. A day stays a day.
  expect(addDays('2027-03-27', 2)).toBe('2027-03-29');
});

test('a month is shown in whole weeks', () => {
  const weeks = weeksOfMonth('2027-01-15');
  expect(weeks).toHaveLength(5);
  expect(weeks[0]?.[0]).toBe('2026-12-28');
  expect(weeks.at(-1)?.at(-1)).toBe('2027-01-31');
  // February 2027 starts on a Monday and has four weeks.
  expect(weeksOfMonth('2027-02-28')).toHaveLength(4);
});
