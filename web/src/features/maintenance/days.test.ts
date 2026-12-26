import { expect, test } from 'vitest';
import { addDays, addMonths, firstOfWeek, lastOfMonth, weekFrom, weeksOfMonth } from './days';

test('a step of a month never jumps over a short month', () => {
  expect(addMonths('2027-01-31', 1)).toBe('2027-02-01');
  expect(addMonths('2027-01-31', -1)).toBe('2026-12-01');
  expect(lastOfMonth('2027-01-31')).toBe('2027-01-31');
  expect(lastOfMonth('2028-02-10')).toBe('2028-02-29');
});

test('a week starts on Monday, also in another month and for a Sunday', () => {
  expect(firstOfWeek('2027-01-03', 'Monday')).toBe('2026-12-28');
  expect(firstOfWeek('2027-01-04', 'Monday')).toBe('2027-01-04');
  expect(weekFrom('2026-12-28').at(-1)).toBe('2027-01-03');
  // The clocks change on 28 March 2027 in many countries. A day stays a day.
  expect(addDays('2027-03-27', 2)).toBe('2027-03-29');
});

test('a month is shown in whole weeks', () => {
  const weeks = weeksOfMonth('2027-01-15', 'Monday');
  expect(weeks).toHaveLength(5);
  expect(weeks[0]?.[0]).toBe('2026-12-28');
  expect(weeks.at(-1)?.at(-1)).toBe('2027-01-31');
  // February 2027 starts on a Monday and has four weeks.
  expect(weeksOfMonth('2027-02-28', 'Monday')).toHaveLength(4);
});

test('another first day moves the start of the week and keeps the days of the month', () => {
  // 3 January 2027 is a Sunday.
  expect(firstOfWeek('2027-01-03', 'Sunday')).toBe('2027-01-03');
  expect(firstOfWeek('2027-01-03', 'Saturday')).toBe('2027-01-02');
  expect(firstOfWeek('2027-01-01', 'Saturday')).toBe('2026-12-26');
  const weeks = weeksOfMonth('2027-01-15', 'Sunday');
  expect(weeks[0]?.[0]).toBe('2026-12-27');
  expect(weeks.flat().filter((day) => day.startsWith('2027-01'))).toHaveLength(31);
});
