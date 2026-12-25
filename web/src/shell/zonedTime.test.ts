import { expect, test } from 'vitest';
import { clockTime, dayOf, instantOf, latestClearTime, onlyInstantOf, startOfDay } from './zonedTime';

test.each([
  ['Europe/Istanbul', '2027-01-05T09:00', '2027-01-05T06:00:00.000Z'],
  ['America/New_York', '2027-01-05T00:15', '2027-01-05T05:15:00.000Z'],
  ['Asia/Kolkata', '2027-01-05T00:00', '2027-01-04T18:30:00.000Z'],
  // The clocks of Berlin change on 2027-03-28 and on 2027-10-31, both at 01:00 UTC.
  ['Europe/Berlin', '2027-03-28T01:30', '2027-03-28T00:30:00.000Z'],
  ['Europe/Berlin', '2027-03-28T03:30', '2027-03-28T01:30:00.000Z'],
  ['Europe/Berlin', '2027-10-31T03:30', '2027-10-31T02:30:00.000Z'],
])('a clock in %s that shows %s means %s, and back', (zone, clock, instant) => {
  expect(instantOf(clock, zone)).toBe(instant);
  expect(clockTime(instant, zone)).toBe(clock);
});

test('a day starts at midnight of the time zone, also when the clocks have changed', () => {
  expect(startOfDay('2027-03-28', 'Europe/Berlin')).toBe('2027-03-27T23:00:00.000Z');
  expect(startOfDay('2027-03-28', 'Europe/Berlin', 1)).toBe('2027-03-28T22:00:00.000Z');
  expect(startOfDay('2026-12-31', 'Europe/Istanbul', 1)).toBe('2026-12-31T21:00:00.000Z');
});

test.each([[null, null], ['', null], ['soon', null], ['2027-02-31', null], ['2027-13-01', null], ['2027-02-28', '2027-02-28']])(
  'the day of %s is %s', (text, day) => expect(dayOf(text)).toBe(day),
);

test.each([
  ['2027-03-28T01:59', '2027-03-28T00:59:00.000Z'],
  ['2027-03-28T02:00', null],
  ['2027-03-28T02:59', null],
  ['2027-03-28T03:00', '2027-03-28T01:00:00.000Z'],
  ['2027-10-31T01:59', '2027-10-30T23:59:00.000Z'],
  ['2027-10-31T02:00', null],
  ['2027-10-31T02:59', null],
  ['2027-10-31T03:00', '2027-10-31T02:00:00.000Z'],
])('%s in Berlin means %s', (clock, instant) => expect(onlyInstantOf(clock, 'Europe/Berlin')).toBe(instant));

test.each([
  ['2027-10-31T00:10:30Z', '2027-10-31T01:59'],
  ['2027-10-31T01:40:00Z', '2027-10-31T01:59'],
  ['2027-10-31T02:05:00Z', '2027-10-31T03:05'],
])('at %s the latest clear time in Berlin is %s', (now, clock) => {
  expect(clockTime(latestClearTime(Date.parse(now), 'Europe/Berlin'), 'Europe/Berlin')).toBe(clock);
});
