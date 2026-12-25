import { expect, test } from 'vitest';
import { countedWorkAddress } from '../workOrders/workOrders';
import { periodOf, periodQuery, withDay } from './period';

const NONE = { today: false, from: null, to: null };
const read = (address: string) => {
  const names = new URLSearchParams(address);
  return periodOf((name) => names.get(name));
};

test('today and days never go to the server together', () => {
  expect(periodQuery(read('today=true&from=2027-01-04'))).toEqual({ today: true });
  expect(periodQuery(read('from=2027-01-04&to=2027-01-05'))).toEqual({ from: '2027-01-04', to: '2027-01-05' });
  expect(periodQuery(NONE)).toEqual({});
});

test.each([
  ['a day that no calendar has', 'from=2027-02-30'],
  ['a day before the first one that counts', 'from=1899-12-31'],
  ['a day after the last one that counts', 'to=3000-01-01'],
  ['a last day before the first one', 'from=2027-01-05&to=2027-01-04'],
  ['a word in place of true', 'today=yes'],
])('%s is no period', (_, address) => {
  expect(read(address)).toEqual(NONE);
});

test('a new day replaces today, and takes away the opposite day when it lies on the wrong side', () => {
  const week = { today: false, from: '2027-01-04', to: '2027-01-08' };
  expect(withDay({ today: true, from: null, to: null }, 'from', '2027-01-04')).toEqual({ ...NONE, from: '2027-01-04' });
  expect(withDay(week, 'from', '2027-01-09')).toEqual({ ...NONE, from: '2027-01-09' });
  expect(withDay(week, 'to', '2027-01-03')).toEqual({ ...NONE, to: '2027-01-03' });
  expect(withDay(week, 'to', null)).toEqual({ ...NONE, from: '2027-01-04' });
});

test('the address of a figure carries exactly the filters that were counted', () => {
  expect(countedWorkAddress({ period: { today: true, from: null, to: null }, site: 'north', measure: 'Overdue' }))
    .toBe('/work-orders?measure=Overdue&site=north&today=true');
  expect(countedWorkAddress({ period: NONE, site: null })).toBe('/work-orders');
});
