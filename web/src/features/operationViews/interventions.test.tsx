// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { problem, type FakeApi } from '../../../test/fakeApi';
import { interventionServer } from '../../../test/interventions';
import { SITE } from '../../../test/locations';
import { BORA, MEMBERS } from '../../../test/members';
import { openApp } from '../../../test/openApp';
import { OPERATION_ROUTE } from '../../../test/operationViews';
import { NORTH } from '../../../test/people';
import { listOf } from '../../../test/queries';
import { NIGHT, OPERATIONS } from '../../../test/teams';
import { INSPECTION } from '../../../test/workCatalog';
import { DAY_SHIFT, SHIFTS } from '../../../test/workforce';

const route = (id: string) => `GET ${OPERATION_ROUTE}/${id}`;
const asked = (api: FakeApi, id: string) => Object.fromEntries(new URLSearchParams(api.asked(route(id)).at(-1)));
const pageOne = { page: '1', pageSize: '25' };
const planner = () => interventionServer('ViewLocations', 'ViewTeams', 'ViewWorkOrders', 'ManageWorkOrders', 'ViewMembers').on({
  [`GET ${SHIFTS}`]: () => ({ items: [DAY_SHIFT], total: 1 }),
  [`GET /orgs/${NORTH.id}/members`]: () => ({ items: MEMBERS, total: MEMBERS.length }),
});
const cellsOf = (table: HTMLElement) => within(table).getAllByRole('row').slice(1)
  .map((row) => within(row).getAllByRole('cell').map(({ textContent }) => textContent.replaceAll(/\s/g, ' ')));

test('every new view stands in the list with a name and a question of its own', async () => {
  await openApp('/reports/operations', interventionServer());
  const list = within(await screen.findByRole('list', { name: 'Operation reports' }));
  for (const [name, id] of [
    ['Demand by hour', 'V01'], ['Work by kind and place', 'V02'], ['Repeated faults', 'V03'], ['Late work and work without a person', 'V04'],
    ['States of the assets', 'V05'], ['Late work against the period before', 'V06'], ['Parts and their vendors', 'V07'], ['Inspections and corrections', 'V08'],
    ['Paused work', 'A13'], ['Use of parts by running hour', 'A21'],
  ]) {
    expect(list.getByRole('link', { name })).toHaveAttribute('href', `/reports/operations/${id}`);
  }
});

test('a reload asks for the priority, the person, the shift, the hour and the page again', async () => {
  const api = planner();
  const filters = `site=${SITE.id}&type=${INSPECTION.id}&status=Open&priority=High&department=${OPERATIONS.id}&team=${NIGHT.id}`;
  await openApp(`/reports/operations/V04?${filters}&person=${BORA.id}&shift=${DAY_SHIFT.id}&hour=0&page=2`, api);
  await waitFor(() => expect(asked(api, 'V04')).toEqual({
    page: '2', pageSize: '25', facilityId: SITE.id, workTypeId: INSPECTION.id, status: 'Open', priority: 'High', departmentId: OPERATIONS.id, teamId: NIGHT.id,
    assigneeId: BORA.id, shiftId: DAY_SHIFT.id, hour: '0',
  }));
  // A filter that works stands open, so nobody reads its numbers as the numbers of everything.
  expect(await screen.findByRole('combobox', { name: /^Hour of the day/ })).toHaveTextContent(/12:00\sAM/);
  await waitFor(() => expect(screen.getByRole('combobox', { name: /^Shift/ })).toHaveTextContent('Day'));
  expect(await within(screen.getByRole('list', { name: 'Responsible' })).findByText(BORA.displayName)).toBeInTheDocument();
});

test('the hour, the shift and the person are chosen on the page, and another site takes the shift away', async () => {
  const api = planner();
  const { address, user } = await openApp(`/reports/operations/V04?site=${SITE.id}`, api);
  await user.click(await screen.findByRole('button', { name: /^More filters/ }));
  const hour = await screen.findByRole('combobox', { name: /^Hour of the day/ });
  await user.click(hour);
  await user.click(await listOf(hour).findByRole('option', { name: /^8:00\sAM$/, hidden: true }));
  const shift = await screen.findByRole('combobox', { name: /^Shift/ });
  await user.click(shift);
  await user.click(await listOf(shift).findByRole('option', { name: DAY_SHIFT.name, hidden: true }));
  await user.click(await screen.findByRole('button', { name: `Choose ${BORA.displayName}` }));
  await waitFor(() => expect(asked(api, 'V04')).toEqual({ ...pageOne, facilityId: SITE.id, hour: '8', shiftId: DAY_SHIFT.id, assigneeId: BORA.id }));
  expect(address()).toContain(`shift=${DAY_SHIFT.id}`);
  await user.click(screen.getByRole('button', { name: 'Clear Site' }));
  await waitFor(() => expect(asked(api, 'V04')).toEqual({ ...pageOne, hour: '8', assigneeId: BORA.id }));
  expect(address()).not.toContain('shift=');
});

test('a view that takes no further filter asks for none and offers none', async () => {
  const api = planner();
  await openApp(`/reports/operations/V05?site=${SITE.id}&priority=High&team=${NIGHT.id}&status=Open&hour=8`, api);
  expect(await screen.findByRole('table', { name: 'States of the assets' })).toBeInTheDocument();
  expect(asked(api, 'V05')).toEqual({ ...pageOne, facilityId: SITE.id });
  for (const name of [/^State$/, /^Priority/, /^Team/, /^Department/, /^Kind of work/, /^Hour of the day/]) {
    expect(screen.queryByRole('combobox', { name })).not.toBeInTheDocument();
  }
  expect(screen.queryByRole('button', { name: /^More filters/ })).not.toBeInTheDocument();
});

test('whoever may not see the people or plan the work is not offered a person or a shift', async () => {
  const { user } = await openApp(`/reports/operations/V04?site=${SITE.id}`, interventionServer('ViewWorkOrders'));
  await user.click(await screen.findByRole('button', { name: /^More filters/ }));
  expect(await screen.findByRole('combobox', { name: /^Hour of the day/ })).toBeInTheDocument();
  expect(screen.queryByRole('combobox', { name: /^Shift/ })).not.toBeInTheDocument();
  expect(screen.queryByRole('list', { name: 'Responsible' })).not.toBeInTheDocument();
});

test('a refused filter of the new ones is named', async () => {
  const api = planner().on({ [route('V04')]: () => problem(400, 'validation.failed', { errors: { priority: ['not_supported'], hour: ['invalid'] } }) });
  await openApp('/reports/operations/V04?priority=High&hour=8', api);
  await expectAlert('Priority: Choose a value from the list. Hour of the day: Check this value.');
  expect(screen.getByRole('combobox', { name: /^Priority/ })).toBeInvalid();
});

test('shares, points, months, units and words of the server are written for people', async () => {
  const { router } = await openApp('/reports/operations/V06', interventionServer());
  const trend = cellsOf(await screen.findByRole('table', { name: 'Late work against the period before' }));
  expect(trend[0]?.slice(3)).toEqual(['12', '8', '4', '50%', '4', '25%', '+25 points']);
  expect(trend[1]?.slice(6)).toEqual(['50%', '0', 'Nothing to compare with', 'Nothing to compare with']);
  await router.navigate('/reports/operations/V07');
  const parts = cellsOf(await screen.findByRole('table', { name: 'Parts and their vendors' }));
  expect(parts[0]?.slice(1)).toEqual(['Nordwell', 'Air filter', 'Piece', 'January 2027', '10', '€12.50', '€125.00', '4', '2', 'Uncertain']);
  expect(parts[1]?.[1]).toBe('No purchase recorded');
});
