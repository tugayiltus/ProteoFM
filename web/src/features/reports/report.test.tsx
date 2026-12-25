// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { beforeEach, expect, test, vi } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { SITE, TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { rowOf } from '../../../test/queries';
import { REPORT } from '../../../test/reports';
import { NIGHT, TEAMS } from '../../../test/teams';
import { INSPECTION, WORK_TYPES } from '../../../test/workCatalog';
import { CAN, DRIP, PUMP_CHECK } from '../../../test/workOrders';
import { saveFile } from '../../shell/saveFile';

// The test browser cannot save a file.
vi.mock('../../shell/saveFile', () => ({ saveFile: vi.fn() }));
beforeEach(() => vi.mocked(saveFile).mockClear());

const ORG = `/orgs/${NORTH.id}`;
const REPORTS = `GET ${ORG}/reports/work-orders`;
const EXPORT = `${REPORTS}/export`;
const READER = ['ViewLocations', 'ViewTeams', 'ViewWorkOrders', 'ViewReports'] as const;

const may = (permissions: readonly (typeof READER)[number][]) =>
  account({ permissions: permissions.map((permission) => ({ permission, facilityIds: null })) });
const reports = (more: Record<string, Handler | Reply> = {}) => new FakeApi({
  'GET /me': may(READER),
  [REPORTS]: () => REPORT,
  [`GET ${ORG}/locations/tree`]: () => TREE,
  [`GET ${ORG}/teams`]: () => ({ items: TEAMS, total: TEAMS.length }),
  [`GET ${ORG}/work-types`]: () => ({ items: WORK_TYPES, total: WORK_TYPES.length }),
  ...more,
});
const file = (type: string, name: string) => new Response('content', {
  headers: { 'Content-Type': type, 'Content-Disposition': `attachment; filename=${name}; filename*=UTF-8''${name}` },
});
const asked = (server: FakeApi, route: string) => Object.fromEntries(new URLSearchParams(server.asked(route).at(-1)));

const FILTERS = `site=${SITE.id}&team=${NIGHT.id}&person=${CAN.id}&type=${INSPECTION.id}&status=Closed&priority=High&measure=Completed&from=2027-01-04&to=2027-01-05`;
const QUESTION = {
  facilityId: SITE.id, teamId: NIGHT.id, assigneeId: CAN.id, workTypeId: INSPECTION.id, status: 'Closed', priority: 'High', measure: 'Completed',
  from: '2027-01-04', to: '2027-01-05',
};

test('the filters of the address go to the server', async () => {
  const server = reports();
  await openApp(`/reports/work-orders?${FILTERS}&page=2`, server);
  await rowOf(PUMP_CHECK.title);
  expect(asked(server, REPORTS)).toEqual({ ...QUESTION, page: '2', pageSize: '25' });
});

test('what the address invents is left out', async () => {
  const server = reports();
  await openApp('/reports/work-orders?status=Gone&priority=Highest&measure=Everything&today=1&from=2027-02-31', server);
  await rowOf(PUMP_CHECK.title);
  expect(asked(server, REPORTS)).toEqual({ page: '1', pageSize: '25' });
});

test('the figures say what they are based on, and nothing to measure is not zero', async () => {
  await openApp('/reports/work-orders', reports());
  expect(await screen.findByText('75%')).toBeInTheDocument();
  expect(screen.getByText('3 of 4')).toBeInTheDocument();
  expect(screen.getByText('12.5 hr')).toBeInTheDocument();
  expect(screen.getByText('No work with a target')).toBeInTheDocument();
  expect(screen.getByText('No completed repair to measure.')).toBeInTheDocument();
  expect(screen.queryByText('0%')).not.toBeInTheDocument();
});

test('each row shows the work with the times of its site', async () => {
  await openApp('/reports/work-orders', reports());
  const row = await rowOf(PUMP_CHECK.title);
  expect(row.getByRole('link', { name: PUMP_CHECK.title })).toHaveAttribute('href', `/work-orders/${PUMP_CHECK.id}`);
  expect(row.getByText(/Jan 3, 2027.*12:30\sAM/)).toBeInTheDocument();
  expect(row.getByText('Night shift')).toBeInTheDocument();
  expect((await rowOf(DRIP.title)).getByText('1.5 hr')).toBeInTheDocument();
});

test('a person in the grouping narrows the report, is shown as a filter and can be taken away', async () => {
  const server = reports();
  const { address, user } = await openApp('/reports/work-orders?measure=Open&page=2', server);
  const groups = within(await screen.findByRole('table', { name: 'By person' }));
  expect(groups.getByText('Without a person')).toBeInTheDocument();
  expect(groups.queryByRole('link', { name: 'Without a person' })).not.toBeInTheDocument();
  await user.click(groups.getByRole('link', { name: CAN.name }));
  await waitFor(() => expect(address()).toBe(`/reports/work-orders?measure=Open&person=${CAN.id}`));
  await waitFor(() => expect(asked(server, REPORTS).assigneeId).toBe(CAN.id));
  await user.click(await screen.findByRole('button', { name: new RegExp(`Person: ${CAN.name}`) }));
  await waitFor(() => expect(address()).toBe('/reports/work-orders?measure=Open'));
});

test('a team in the grouping narrows the report', async () => {
  await openApp('/reports/work-orders', reports());
  const groups = within(await screen.findByRole('table', { name: 'By team' }));
  expect(groups.getByRole('link', { name: NIGHT.name })).toHaveAttribute('href', `/reports/work-orders?team=${NIGHT.id}`);
  expect(groups.getByText('Without a team')).toBeInTheDocument();
});

test.each([
  ['Export as CSV', 'Csv', 'text/csv', 'work-orders-2027-01-04.csv'],
  ['Export as Excel file', 'Xlsx', 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet', 'work-orders-2027-01-04.xlsx'],
])('%s asks for the same work as the page', async (button, format, type, name) => {
  const server = reports({ [EXPORT]: () => file(type, name) });
  const { user } = await openApp(`/reports/work-orders?${FILTERS}&page=2`, server);
  await rowOf(PUMP_CHECK.title);
  await user.click(screen.getByRole('button', { name: button }));
  expect(await screen.findByText(`The file ${name} was handed to the browser.`)).toBeInTheDocument();
  expect(asked(server, EXPORT)).toEqual({ ...QUESTION, format, language: 'en' });
  expect(saveFile).toHaveBeenCalledExactlyOnceWith(expect.objectContaining({ size: 'content'.length }), name);
});

test('the file is in the language of the interface', async () => {
  const server = reports({ [EXPORT]: () => file('text/csv', 'work-orders-2027-01-04.csv') });
  const { user } = await openApp('/reports/work-orders', server, 'de');
  await rowOf(PUMP_CHECK.title);
  await user.click(screen.getByRole('button', { name: 'Als CSV exportieren' }));
  await waitFor(() => expect(asked(server, EXPORT).language).toBe('de'));
});

test('a report that is too large for a file is refused in plain words, and nothing is saved', async () => {
  const { user } = await openApp('/reports/work-orders', reports({ [EXPORT]: () => problem(422, 'report.export_too_large') }));
  await rowOf(PUMP_CHECK.title);
  await user.click(screen.getByRole('button', { name: 'Export as CSV' }));
  await expectAlert('This report has more than 10,000 records. Choose a shorter period or more filters, then try again.');
  expect(saveFile).not.toHaveBeenCalled();
  expect(screen.getByRole('button', { name: 'Export as CSV' })).toBeEnabled();
});

test('nothing that matches is said, and the filters stay', async () => {
  const rows = { items: [], total: 0 };
  await openApp('/reports/work-orders?measure=Overdue', reports({ [REPORTS]: () => ({ ...REPORT, byTeam: [], byPerson: [], rows }) }));
  expect(await screen.findByText('No work order matches this selection.')).toBeInTheDocument();
  expect(screen.getByRole('button', { name: 'Today' })).toBeInTheDocument();
  expect(screen.queryByRole('table')).not.toBeInTheDocument();
});

test('without the right there is no report and no file', async () => {
  const server = reports({ 'GET /me': may(['ViewWorkOrders']), [REPORTS]: () => problem(403, 'auth.forbidden') });
  await openApp('/reports/work-orders', server);
  await expectAlert('You are not allowed to do this.');
  expect(screen.getByRole('button', { name: 'Export as CSV' })).toBeDisabled();
  expect(screen.queryByRole('link', { name: 'Reports' })).not.toBeInTheDocument();
});

test('whoever may see reports finds them in the navigation', async () => {
  await openApp('/reports/work-orders', reports());
  await rowOf(PUMP_CHECK.title);
  expect(screen.getAllByRole('link', { name: 'Reports' })[0]).toHaveAttribute('href', '/reports/work-orders');
});
