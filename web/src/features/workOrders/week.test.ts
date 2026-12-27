import { expect, test } from 'vitest';
import { BOOSTER } from '../../../test/assets';
import { SITE } from '../../../test/locations';
import { dayAddress, startOfStrip, weekQuery, weeksAway } from './week';
import type { WorkFilter } from './workFilter';

const NOTHING: WorkFilter = {
  search: '', shown: null, status: null, priority: null, site: null, team: null, department: null, person: null, asset: null, category: null,
  type: null, source: null, stage: null, column: null, measure: null, period: { today: false, from: null, to: null }, dueFrom: null, dueUntil: null,
};

test.each([
  ['Monday', '2026-12-28'],
  ['Sunday', '2027-01-03'],
  ['Saturday', '2027-01-02'],
] as const)('the week of Sunday, January 3, 2027 starts with the %s that the person has chosen', (first, start) => {
  expect(startOfStrip(null, '2027-01-03', first)).toBe(start);
});

test('a chosen day shows its own week, not the one of today', () => {
  expect(startOfStrip('2027-02-10', '2027-01-03', 'Monday')).toBe('2027-02-08');
});

test('a step goes a whole week further, also into another year', () => {
  expect(weeksAway('2026-12-28', 1)).toBe('2027-01-04');
  expect(weeksAway('2027-01-04', -1)).toBe('2026-12-28');
});

test('the strip counts with the group and the records of the filter, and with nothing else', () => {
  const filter: WorkFilter = {
    ...NOTHING, shown: 'MyTeams', site: SITE.id, asset: BOOSTER.id, search: 'pump', status: 'Open', priority: 'High', stage: 'New', source: 'Event',
    measure: 'Overdue', dueFrom: '2027-01-04',
  };
  expect(weekQuery(filter)).toEqual({ group: 'MyTeams', facilityId: SITE.id, assetId: BOOSTER.id });
});

test('work without a person is no group that the server knows', () => {
  expect(weekQuery({ ...NOTHING, shown: 'Unassigned' })).toEqual({});
});

test('a number opens the work of this day with the same group and the same records', () => {
  const address = new URL(dayAddress({ ...NOTHING, shown: 'CreatedByMe', site: SITE.id, search: 'pump' }, '2027-01-05', 'Due'), 'http://localhost');
  expect(address.pathname).toBe('/work-orders');
  expect(Object.fromEntries(address.searchParams)).toEqual({
    show: 'CreatedByMe', site: SITE.id, measure: 'Due', from: '2027-01-05', to: '2027-01-05', week: '2027-01-05',
  });
});
