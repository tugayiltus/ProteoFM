import { expect, test } from 'vitest';
import { writeDay } from './dateText';

test('a day is written in the chosen order, and only without a choice as the language writes it', () => {
  expect(writeDay('2027-01-04', 'DayMonthYear', 'en')).toBe('04/01/2027');
  expect(writeDay('2027-01-04', 'MonthDayYear', 'de')).toBe('01/04/2027');
  expect(writeDay('2027-01-04', 'YearMonthDay', 'tr')).toBe('2027-01-04');
  expect(writeDay('2027-01-04', 'Language', 'en')).toBe('Jan 4, 2027');
});
