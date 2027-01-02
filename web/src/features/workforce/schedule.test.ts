import { afterEach, expect, test, vi } from 'vitest';
import { CAN_LOAD, DAY_SHIFT, ECE_LOAD, NIGHT_BOOKING, NIGHT_SHIFT, PUMP_BOOKING } from '../../../test/workforce';
import { placedAt, questionOf } from './booking';
import { daysOf, firstTimeOn, hoursOf, instantFor, partIn, placeBooking, sameTimeOn, startAt, stateIn, stepFrom } from './schedule';

const ZONE = 'Europe/Istanbul';
const PEOPLE = [CAN_LOAD, ECE_LOAD];

afterEach(() => void vi.useRealTimers());

const idsOf = (people: typeof PEOPLE) => people.map(({ bookings }) => bookings.map(({ id }) => id));

test('a view asks for its days, and a month for whole weeks', () => {
  expect(daysOf('day', '2027-01-20', 'Monday')).toEqual({ from: '2027-01-20', to: '2027-01-20', days: 1 });
  expect(daysOf('week', '2027-01-20', 'Monday')).toEqual({ from: '2027-01-18', to: '2027-01-24', days: 7 });
  expect(daysOf('month', '2027-01-20', 'Monday')).toEqual({ from: '2026-12-28', to: '2027-01-31', days: 35 });
  // The longest month still fits into what the server answers.
  expect(daysOf('month', '2027-05-20', 'Monday').days).toBe(42);
});

test('a week and a month begin on the first day that the person chose', () => {
  expect(daysOf('week', '2027-01-20', 'Sunday')).toEqual({ from: '2027-01-17', to: '2027-01-23', days: 7 });
  expect(daysOf('week', '2027-01-20', 'Saturday').from).toBe('2027-01-16');
  expect(daysOf('month', '2027-01-20', 'Sunday')).toEqual({ from: '2026-12-27', to: '2027-02-06', days: 42 });
});

test('a step goes one day, one week or one month', () => {
  expect(stepFrom('day', '2027-01-31', 1)).toBe('2027-02-01');
  expect(stepFrom('week', '2027-01-20', -1)).toBe('2027-01-13');
  expect(stepFrom('month', '2027-01-20', 1).slice(0, 7)).toBe('2027-02');
});

test('a moved booking stands at its new person, day and shift', () => {
  const placed = { id: PUMP_BOOKING.id, membershipId: ECE_LOAD.id, startsAt: '2027-01-20T23:30:00Z', endsAt: '2027-01-21T00:15:00Z' };
  const people = placeBooking(PEOPLE, placed, ZONE);
  expect(idsOf(people)[0]).not.toContain(PUMP_BOOKING.id);
  // It is Thursday on the clock, but the shift is the one of Wednesday.
  expect(people[1]?.bookings.find(({ id }) => id === PUMP_BOOKING.id)).toMatchObject({
    startsAt: placed.startsAt, endsAt: placed.endsAt, shiftOn: '2027-01-20', shiftId: NIGHT_SHIFT.id,
  });
});

test('a booking outside every shift stands on the day of the clock', () => {
  const placed = { id: PUMP_BOOKING.id, membershipId: CAN_LOAD.id, startsAt: '2027-01-23T21:30:00Z', endsAt: '2027-01-23T22:15:00Z' };
  expect(placeBooking(PEOPLE, placed, ZONE)[0]?.bookings.find(({ id }) => id === PUMP_BOOKING.id)?.shiftOn).toBe('2027-01-24');
});

test('without a new place every booking stands where the server has it', () => {
  expect(placeBooking(PEOPLE, null, ZONE)).toBe(PEOPLE);
  expect(placeBooking(PEOPLE, { id: 'gone', membershipId: ECE_LOAD.id, startsAt: '2027-01-20T23:30:00Z', endsAt: '2027-01-21T00:15:00Z' }, ZONE)).toBe(PEOPLE);
});

test('the day shows a night shift to its end on the next morning', () => {
  const hours = hoursOf(PEOPLE, '2027-01-20', ZONE);
  expect(hours[0]).toBe('2027-01-20T05:00:00.000Z');
  expect(hours.at(-1)).toBe('2027-01-21T02:00:00.000Z');
  expect(hours).toHaveLength(22);
});

test('a day without shifts shows the usual hours', () => {
  const hours = hoursOf([], '2027-01-24', ZONE);
  expect([hours[0], hours.at(-1)]).toEqual(['2027-01-24T05:00:00.000Z', '2027-01-24T14:00:00.000Z']);
});

test('an hour shows the start of a booking once and then that it goes on', () => {
  expect(partIn('2027-01-20T21:00:00Z', NIGHT_BOOKING)).toBeNull();
  expect(partIn('2027-01-20T22:00:00Z', NIGHT_BOOKING)).toBe('start');
  expect(partIn('2027-01-20T23:00:00Z', NIGHT_BOOKING)).toBe('rest');
  expect(partIn('2027-01-21T00:00:00Z', NIGHT_BOOKING)).toBeNull();
});

test('an hour is free, outside the shift or lost to an absence', () => {
  expect(stateIn('2027-01-20T05:00:00Z', CAN_LOAD)).toBe('free');
  expect(stateIn('2027-01-20T14:00:00Z', CAN_LOAD)).toBe('outside');
  expect(stateIn('2027-01-22T05:00:00Z', CAN_LOAD)).toBe('away');
});

test('work keeps its time on another day, and after midnight its night', () => {
  expect(sameTimeOn('2027-01-22', PUMP_BOOKING, ZONE).startsAt).toMatch(/^2027-01-22T09:00/);
  expect(sameTimeOn('2027-01-22', NIGHT_BOOKING, ZONE).startsAt).toMatch(/^2027-01-23T01:30/);
});

test('new work is offered at the start of the shift', () => {
  expect(DAY_SHIFT.startMinute).toBe(480);
  expect(firstTimeOn('2027-01-20', ECE_LOAD, ZONE)).toEqual({ startsAt: '2027-01-20T22:00', instant: '2027-01-20T19:00:00Z' });
  expect(firstTimeOn('2027-01-23', CAN_LOAD, ZONE)).toEqual({ startsAt: '2027-01-23T08:00', instant: null });
  expect(firstTimeOn('2027-01-23', undefined, ZONE)).toEqual({ startsAt: '2027-01-23T08:00', instant: null });
});

test('new work is offered soon when the start of the day has passed', () => {
  // It is 10:07 in Istanbul.
  vi.useFakeTimers({ now: new Date('2027-01-20T07:07:00Z'), toFake: ['Date'] });
  expect(firstTimeOn('2027-01-20', undefined, ZONE)).toEqual({ startsAt: '2027-01-20T10:15', instant: '2027-01-20T07:15:00.000Z' });
  expect(firstTimeOn('2027-01-20', CAN_LOAD, ZONE).startsAt).toBe('2027-01-20T10:15');
  // The night shift of this day is still to come, and another day keeps its usual time.
  expect(firstTimeOn('2027-01-20', ECE_LOAD, ZONE).startsAt).toBe('2027-01-20T22:00');
  expect(firstTimeOn('2027-01-21', undefined, ZONE).startsAt).toBe('2027-01-21T08:00');
  expect(firstTimeOn('2027-01-19', undefined, ZONE).startsAt).toBe('2027-01-19T08:00');
});

test('the server is asked only for a person and a time that exists', () => {
  const values = { membershipId: CAN_LOAD.id, startsAt: '2027-01-20T09:00', minutes: '45' };
  const offered = { startsAt: '2027-01-20T10:00', instant: '2027-01-20T07:00:00Z' };
  const question = questionOf('work', values, offered, ZONE);
  expect(question).toMatchObject({ workOrderId: 'work', membershipId: CAN_LOAD.id, minutes: 45 });
  expect(Date.parse(question?.startsAt ?? '')).toBe(Date.parse('2027-01-20T06:00:00Z'));
  expect(questionOf('work', { ...values, minutes: '' }, offered, ZONE)?.minutes).toBeNull();
  expect(questionOf('work', { ...values, membershipId: '' }, offered, ZONE)).toBeNull();
  expect(questionOf('work', { ...values, startsAt: '' }, offered, ZONE)).toBeNull();
  // In the night of the change to summer time the clocks of Berlin leave this hour out.
  expect(questionOf('work', { ...values, startsAt: '2027-03-28T02:30' }, offered, 'Europe/Berlin')).toBeNull();
});

test('a dropped booking keeps its length', () => {
  const placed = placedAt(PUMP_BOOKING, { membershipId: ECE_LOAD.id, startsAt: '2027-01-21T01:00', instant: null }, ZONE);
  expect(placed).toMatchObject({ id: PUMP_BOOKING.id, membershipId: ECE_LOAD.id, endsAt: '2027-01-20T22:45:00.000Z' });
});

/** In the night of 31 October 2027 the clocks of Berlin show the hour from 2:00 to 3:00 twice. This is 2:30 for the second time. */
const SECOND = '2027-10-31T01:30:00Z';

test('a time that nobody changed keeps its instant in the repeated hour', () => {
  const offered = startAt(SECOND, 'Europe/Berlin');
  expect(offered.startsAt).toBe('2027-10-31T02:30');
  expect(instantFor(offered.startsAt, offered, 'Europe/Berlin')).toBe(SECOND);
  expect(questionOf('work', { membershipId: CAN_LOAD.id, startsAt: offered.startsAt, minutes: '' }, offered, 'Europe/Berlin')?.startsAt).toBe(SECOND);
  // Whoever enters such a time has to choose another one, because nobody knows which of the two is meant.
  expect(instantFor('2027-10-31T02:45', offered, 'Europe/Berlin')).toBeNull();
});

test('work that only changes its person keeps its instant in the repeated hour', () => {
  const booking = { ...PUMP_BOOKING, startsAt: SECOND, endsAt: '2027-10-31T02:15:00Z', shiftOn: '2027-10-31' };
  const target = { membershipId: ECE_LOAD.id, ...sameTimeOn('2027-10-31', booking, 'Europe/Berlin') };
  expect(placedAt(booking, target, 'Europe/Berlin')).toMatchObject({ startsAt: SECOND, membershipId: ECE_LOAD.id });
});
