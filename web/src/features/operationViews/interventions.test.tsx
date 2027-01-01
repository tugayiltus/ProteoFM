// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { problem, type FakeApi } from '../../../test/fakeApi';
import { INSPECTION_ID, interventionServer, LATE_ANSWER } from '../../../test/interventions';
import { SITE } from '../../../test/locations';
import { BORA, MEMBERS } from '../../../test/members';
import { openApp } from '../../../test/openApp';
import { OPERATION_ROUTE } from '../../../test/operationViews';
import { NORTH } from '../../../test/people';
import { listOf } from '../../../test/queries';
import { NIGHT, OPERATIONS } from '../../../test/teams';
import { INSPECTION } from '../../../test/workCatalog';
import { CAN, DRIP, PUMP_CHECK } from '../../../test/workOrders';
import { DAY_SHIFT, SHIFTS } from '../../../test/workforce';
import { PAGE_SIZE } from '../../shell/useAddressFilter';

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
  // The rows of a second page. Without them the list goes back to its last page.
  const { items, total } = LATE_ANSWER.rows;
  const api = planner().on({ [route('V04')]: () => ({ ...LATE_ANSWER, rows: { items, total: PAGE_SIZE + total } }) });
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
  expect(parts[0]?.slice(1)).toEqual(['Nordwell', 'Air filter', 'Piece', 'January 2027', '10', '€12.50', '€125.00', '4', '2', 'Uncertain, no batch']);
  expect(parts[1]?.[1]).toBe('No purchase recorded');
});

test('the demand of each hour stands beside the labour of the shift, on the clock of its own site', async () => {
  const { user } = await openApp('/reports/operations/V01', interventionServer());
  const table = await screen.findByRole('table', { name: 'Demand by hour' });
  const rows = cellsOf(table);
  // Three requests and four new works at eight, but ninety minutes of labour: what came in is no labour.
  expect(rows[8]).toEqual(['Main site', '8:00 AM', 'Day', '3', '4', '2', '90 minutes', '120 minutes']);
  expect(rows[9]).toEqual(['Main site', '9:00 AM', 'Day', '0', '0', '1', '60 minutes', '60 minutes']);
  expect(rows[0]?.slice(-2)).toEqual(['No time entered', '0 minutes']);
  // The same moment is midnight at the other site, and nobody shows its shifts to this person.
  expect(rows[24]).toEqual(['West site', '12:00 AM', 'No permission', '0', '2', '0', 'No time entered', 'No permission']);
  expect(screen.getByRole('img', { name: /^Opened, Main site: a drawing of 24 values/ })).toBeInTheDocument();
  const capacity = screen.getByRole('img', { name: /^Labour of the shift, Main site: a drawing of 24 values/ });
  expect([...capacity.querySelectorAll('title')][8]?.textContent.replaceAll(/\s/g, ' ')).toBe('8:00 AM: 120 minutes');
  expect(screen.queryByRole('img', { name: /^Labour of the shift, West site/ })).not.toBeInTheDocument();
  expect(screen.getByText(/^Requests and new works stand at the hour in which they came in\./)).toBeInTheDocument();
  const sites = screen.getByRole('table', { name: 'Requests received by site' });
  expect(cellsOf(sites)[0]).toEqual(['12:00 AM', '0', '0']);
  expect(cellsOf(sites)[8]).toEqual(['8:00 AM', '3', 'Not on this page']);
  await user.click(screen.getByRole('button', { name: /next/i }));
  await waitFor(() => expect(cellsOf(screen.getByRole('table', { name: 'Demand by hour' }))).toHaveLength(23));
});

test('each kind of work leads to its works, and those lead back to the same filter', async () => {
  await openApp(`/reports/operations/V02?site=${SITE.id}`, interventionServer());
  const table = await screen.findByRole('table', { name: 'Work by kind and place' });
  expect(cellsOf(table)[0]).toEqual(['Inspection', 'Inspection', 'Main site', 'Laboratory', 'Nothing entered', 'Nothing entered', '4', '1', '3']);
  const works = within(table).getByRole('link', { name: 'Works: 4' });
  const query = new URLSearchParams(works.getAttribute('href')?.split('?')[1]);
  expect(Object.fromEntries(query)).toEqual({ site: SITE.id, figure: 'Works', row: 'inspection' });
});

test('a new fault, a planned repeat and a work that was opened again are three numbers', async () => {
  await openApp('/reports/operations/V03', interventionServer());
  const table = await screen.findByRole('table', { name: 'Repeated faults' });
  expect(within(table).getAllByRole('columnheader').slice(3).map(({ textContent }) => textContent)).toEqual([
    'Faults', 'New faults of the same kind', 'Planned repeats', 'Works opened again', 'Times opened again',
  ]);
  expect(cellsOf(table)).toEqual([
    ['Main site', 'Booster pump', 'Leak', '2', '1', '1', '1', '2'],
    ['Main site', 'Booster pump', 'Kind of fault not recorded', '1', 'Kind of fault not recorded', '0', '0', '0'],
  ]);
  expect(screen.getByText('A fault counts as a repeated one when the last of its kind is no more than 30 days old.')).toBeInTheDocument();
  expect(screen.getByText(/^A planned repeat is work that comes again because a plan says so\./)).toBeInTheDocument();
  expect(screen.getByText(/^A work that was opened again stays the same work\./)).toBeInTheDocument();
});

test('late work shows its first target, the one that counts now and the time left, each on the clock of its site', async () => {
  await openApp('/reports/operations/V04', interventionServer());
  const [late, open] = cellsOf(await screen.findByRole('table', { name: 'Late work and work without a person' }));
  expect(late?.slice(0, 2)).toEqual([PUMP_CHECK.number, PUMP_CHECK.title]);
  // The steps of the row stand beside its name.
  expect(late?.slice(7, 11)).toEqual(['Jan 3, 2027, 9:00 AM', 'Jan 4, 2027, 9:00 AM', '1,620 minutes late', CAN.name]);
  expect(open?.slice(1, 4)).toEqual([DRIP.title, '', 'West site']);
  expect(open?.slice(7, 11)).toEqual(['Jan 3, 2027, 1:00 AM', 'Jan 5, 2027, 5:00 AM', '60 minutes', 'Without a person']);
  // The total stands above the row, and each opens its own list.
  const [total] = screen.getAllByRole('link', { name: 'Without a person: 1' });
  expect(total).toHaveAttribute('href', expect.stringContaining('/reports/operations/V04/works?figure=Unassigned'));
});

test('the states of an asset are one strip, each with its word and its time, and unknown time stays unknown', async () => {
  await openApp('/reports/operations/V05', interventionServer());
  const table = await screen.findByRole('table', { name: 'States of the assets' });
  expect(cellsOf(table).map((cells) => cells[2])).toEqual(['Running', 'Planned stop', 'Unplanned stop', 'Unknown']);
  const strip = screen.getByRole('img', { name: /^Booster pump · Main site: Running: 480 minutes, Planned stop: 120 minutes, Unplanned stop: 240 minutes, Unknown: 600 minutes$/ });
  expect([...strip.querySelectorAll('title')].map(({ textContent }) => textContent.replaceAll(/\s/g, ' '))).toEqual([
    'Running: Jan 4, 2027, 12:00 AM to Jan 4, 2027, 8:00 AM', 'Planned stop: Jan 4, 2027, 8:00 AM to Jan 4, 2027, 10:00 AM',
    'Unplanned stop: Jan 4, 2027, 10:00 AM to Jan 4, 2027, 2:00 PM', 'Unknown: Jan 4, 2027, 2:00 PM to Jan 5, 2027, 12:00 AM',
  ]);
  // The words stand beside the drawing for everybody, not only for a screen reader.
  expect(screen.getByText(/^Unknown: 600\sminutes$/)).toBeInTheDocument();
  expect(screen.getByText(/^Unknown time is time in which nobody recorded a state\./)).toBeInTheDocument();
});

test('the change of a share stands beside the number of works that it is compared with', async () => {
  await openApp('/reports/operations/V06', interventionServer());
  const table = await screen.findByRole('table', { name: 'Late work against the period before' });
  expect(within(table).getAllByRole('columnheader').slice(-3).map(({ textContent }) => textContent)).toEqual([
    'Works with a target before', 'Share late before', 'Change of the share',
  ]);
  expect(cellsOf(table)[0]?.slice(-3)).toEqual(['4', '25%', '+25 points']);
  expect(screen.getByText(/Few works move a share a lot\.$/)).toBeInTheDocument();
});

test('prices and faults of parts judge no vendor', async () => {
  await openApp('/reports/operations/V07', interventionServer());
  expect(await screen.findByText('The numbers do not judge a vendor, and nothing is blocked because of them.')).toBeInTheDocument();
  expect(screen.getByText(/the link to the vendor is uncertain\.$/)).toBeInTheDocument();
});

test('the number of signatures is for everybody, the way to them only for whoever may read the inspection', async () => {
  await openApp('/reports/operations/V08', interventionServer());
  const table = await screen.findByRole('table', { name: 'Inspections and corrections' });
  const [read, closed] = cellsOf(table);
  expect(read?.slice(5)).toEqual(['Not passed', '80', '9', '90%', '1', '3', '2', '2,880 minutes', '1', '1']);
  expect(closed?.slice(-2)).toEqual(['1', '1']);
  expect(within(table).getByRole('link', { name: 'Fire doors' })).toHaveAttribute('href', `/inspections/${INSPECTION_ID}`);
  expect(within(table).queryByRole('link', { name: 'Pump room' })).not.toBeInTheDocument();
});

test('a paused work shows its reason, the age of the pause, all its waiting, the last action and the person', async () => {
  await openApp('/reports/operations/A13', interventionServer());
  const table = await screen.findByRole('table', { name: 'Paused work' });
  const [paused] = cellsOf(table);
  expect(within(table).getByRole('link', { name: PUMP_CHECK.number })).toBeInTheDocument();
  // The clock of the service level stands since the pause began, and the age of the pause goes on.
  expect(paused?.slice(6, 15)).toEqual([
    'Waiting for parts', 'The seal is on its way.', 'Jan 2, 2027, 12:00 PM', '4,320 minutes', '4,500 minutes', 'Comment written',
    'Jan 4, 2027, 9:00 AM', NIGHT.name, CAN.name,
  ]);
  expect(screen.getByText('The age of a pause goes on, also while the clock of the service level stands.')).toBeInTheDocument();
});

test('the use of a part is compared for each running hour, and without hours the reason stands there and no rate', async () => {
  await openApp('/reports/operations/A21', interventionServer());
  const table = await screen.findByRole('table', { name: 'Use of parts by running hour' });
  const [pumps, fans, boilers] = cellsOf(table);
  // The pumps used twice as many filters as the fans, but each of their hours needs far less.
  expect(pumps?.slice(6)).toEqual(['Uncertain, no batch', '10', '10', '4', '240,000 minutes', '0.0025', '€12.50', '6', '30']);
  expect(fans?.slice(8)).toEqual(['5', '2', '6,000 minutes', '0.05', '€12.50', '3', '12']);
  expect(boilers?.slice(8)).toEqual(['2', '1', '0 minutes', 'No running hours', 'No purchase recorded', '0', 'Nothing to compare with']);
  expect(screen.getByText('Compare the use for each running hour, not the use alone. Assets that run longer use more parts.')).toBeInTheDocument();
  expect(screen.getByText('The numbers do not judge a vendor, and nothing is blocked because of them.')).toBeInTheDocument();
});
