// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { SITE, TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { rowOf } from '../../../test/queries';
import { PUMP_CHECK, workItem } from '../../../test/workOrders';

const ORG = `/orgs/${NORTH.id}`;
const WEEK = `GET ${ORG}/work-orders/week`;

const work = (more: Record<string, Handler | Reply> = {}) => new FakeApi({
  'GET /me': account({ permissions: [{ permission: 'ViewWorkOrders', facilityIds: null }] }),
  [`GET ${ORG}/work-orders`]: () => ({ items: [workItem(PUMP_CHECK)], total: 1 }),
  [`GET ${ORG}/locations/tree`]: () => TREE,
  ...more,
});

test('a day shows what is due and what was completed, and each number opens its work', async () => {
  const server = work({ [WEEK]: () => [{ date: '2027-01-04', due: 1, completed: 0 }, { date: '2027-01-05', due: 3, completed: 2 }] });
  await openApp(`/work-orders?week=2027-01-06&show=MyTeams&site=${SITE.id}&status=Open`, server);
  const strip = within(await screen.findByRole('region', { name: 'The week' }));
  const day = within(await strip.findByRole('group', { name: 'Tuesday, Jan 5, 2027' }));
  const address = (measure: string) => `/work-orders?show=MyTeams&site=${SITE.id}&measure=${measure}&from=2027-01-05&to=2027-01-05&week=2027-01-05`;
  expect(day.getByRole('link', { name: '3 due' })).toHaveAttribute('href', address('Due'));
  expect(day.getByRole('link', { name: '2 completed' })).toHaveAttribute('href', address('Completed'));
  expect(Object.fromEntries(new URLSearchParams(server.asked(WEEK)[0]))).toEqual({ from: '2027-01-04', group: 'MyTeams', facilityId: SITE.id });
});

test('the strip goes to other weeks and keeps the filters', async () => {
  const server = work();
  const { user, address } = await openApp('/work-orders?priority=High&week=2027-01-06', server);
  await user.click(await screen.findByRole('button', { name: 'Next week' }));
  await waitFor(() => expect(address()).toBe('/work-orders?priority=High&week=2027-01-11'));
  await user.click(screen.getByRole('button', { name: 'Week before' }));
  await waitFor(() => expect(address()).toBe('/work-orders?priority=High&week=2027-01-04'));
  await user.click(screen.getByRole('button', { name: 'This week' }));
  await waitFor(() => expect(address()).toBe('/work-orders?priority=High'));
});

test('the week starts on the day that the person has chosen', async () => {
  const server = work({ [`GET ${ORG}/user-preferences`]: () => ({ dateFormat: 'Language', weekStart: 'Sunday' }) });
  await openApp('/work-orders?week=2027-01-06', server);
  expect(await screen.findByRole('group', { name: 'Sunday, Jan 3, 2027' })).toBeInTheDocument();
  expect(new URLSearchParams(server.asked(WEEK).at(-1)).get('from')).toBe('2027-01-03');
});

test('the week is read when somebody opens it, and without it the list still works', async () => {
  const server = work({ [WEEK]: () => problem(500, 'server.error') });
  const { user } = await openApp('/work-orders', server);
  expect(server.asked(WEEK)).toEqual([]);
  await user.click(await screen.findByRole('button', { name: 'The week' }));
  await waitFor(() => expect(server.asked(WEEK).length).toBeGreaterThan(0));
  await rowOf(PUMP_CHECK.title);
});
