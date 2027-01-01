// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { beforeEach, expect, test, vi } from 'vitest';
import { alertText, expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { SITE, TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { listOf, rowOf } from '../../../test/queries';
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

/** Whether the report can be saved now. A button of Astryx stays in the tab order, so only this attribute says that it is off. */
const expectFile = (isOffered: boolean) => {
  const button = screen.getByRole('button', { name: 'Export as CSV' });
  if (isOffered) {
    expect(button).not.toHaveAttribute('aria-disabled');
  } else {
    expect(button).toHaveAttribute('aria-disabled', 'true');
  }
};

/** Keeps back the answers to addresses with this text until they are released. */
const holdBack = (server: FakeApi, text: string) => {
  let release = () => {};
  const gate = new Promise<void>((resolve) => { release = resolve; });
  const { handle } = server;
  server.handle = async (input, init) => {
    const answer = await handle(input, init);
    if ((input instanceof Request ? input.url : String(input)).includes(text)) {
      await gate;
    }

    return answer;
  };
  return () => release();
};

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

test.each(['PendingApproval', 'Rejected'])('%s is no state of a report, because no report counts such requests', async (status) => {
  const server = reports();
  const { user } = await openApp(`/reports/work-orders?status=${status}`, server);
  await rowOf(PUMP_CHECK.title);
  expect(asked(server, REPORTS)).toEqual({ page: '1', pageSize: '25' });
  const states = screen.getByRole('combobox', { name: /^State/ });
  await user.click(states);
  expect(await listOf(states).findByRole('option', { name: 'Closed', hidden: true })).toBeInTheDocument();
  expect(listOf(states).queryByRole('option', { name: /^(Waiting for a decision|Rejected)$/, hidden: true })).not.toBeInTheDocument();
});

test('what the address invents is left out', async () => {
  const server = reports();
  await openApp('/reports/work-orders?site=main&team=7&person=me&type=pump&status=Gone&priority=Highest&measure=Everything&today=1&from=2027-02-31', server);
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

test('only all is 100 percent, and only nothing is 0 percent', async () => {
  const withShares = (sla: typeof REPORT.totals.sla) =>
    reports({ [REPORTS]: () => ({ ...REPORT, totals: { ...REPORT.totals, sla } }) });
  const { unmount } = await openApp(
    '/reports/work-orders', withShares({ responseMet: 999, responseEligible: 1000, resolutionMet: 1, resolutionEligible: 1000 }),
  );
  expect(await screen.findByText('99%')).toBeInTheDocument();
  expect(screen.getByText('1%')).toBeInTheDocument();
  unmount();
  await openApp('/reports/work-orders', withShares({ responseMet: 5, responseEligible: 5, resolutionMet: 0, resolutionEligible: 5 }));
  expect(await screen.findByText('100%')).toBeInTheDocument();
  expect(screen.getByText('0%')).toBeInTheDocument();
});

test('each figure leads to its work with the other filters', async () => {
  await openApp('/reports/work-orders?priority=High&measure=Open&page=2', reports());
  const targetOf = (link: HTMLElement) => Object.fromEntries(new URLSearchParams(link.getAttribute('href')?.split('?')[1]));
  for (const [measure, value] of [['Open', 7], ['Overdue', 2], ['Completed', 4], ['Cancelled', 1]] as const) {
    expect(targetOf(await screen.findByRole('link', { name: `${measure}: ${value}` }))).toEqual({ priority: 'High', measure });
  }

  const teams = within(screen.getByRole('table', { name: 'By team' }));
  expect(targetOf(teams.getByRole('link', { name: `${NIGHT.name}, Overdue: 2` }))).toEqual({ priority: 'High', measure: 'Overdue', team: NIGHT.id });
  const people = within(screen.getByRole('table', { name: 'By person' }));
  expect(targetOf(people.getByRole('link', { name: `${CAN.name}, Completed: 4` })))
    .toEqual({ priority: 'High', measure: 'Completed', person: CAN.id });
  // There is no filter for work without a person.
  expect(people.queryByRole('link', { name: /Without a person/ })).not.toBeInTheDocument();
});

test('old figures never stand under a new filter, and there is no file until the new ones are there', async () => {
  const server = reports();
  const release = holdBack(server, 'measure=Overdue');
  const { address, user } = await openApp('/reports/work-orders', server);
  await user.click(await screen.findByRole('link', { name: 'Overdue: 2' }));
  await waitFor(() => expect(address()).toBe('/reports/work-orders?measure=Overdue'));
  await waitFor(() => expect(screen.queryByText('75%')).not.toBeInTheDocument());
  expectFile(false);
  release();
  expect(await screen.findByText('75%')).toBeInTheDocument();
  expectFile(true);
});

test('the figures stay while another page of the same report loads', async () => {
  const server = reports({ [REPORTS]: () => ({ ...REPORT, rows: { ...REPORT.rows, total: 60 } }) });
  const release = holdBack(server, 'page=2');
  const { router } = await openApp('/reports/work-orders', server);
  await screen.findByText('75%');
  await router.navigate('/reports/work-orders?page=2');
  await waitFor(() => expect(asked(server, REPORTS).page).toBe('2'));
  expect(screen.getByText('75%')).toBeInTheDocument();
  expectFile(true);
  release();
});

test('a page beyond the end leads back to the last one', async () => {
  const server = reports();
  server.on({
    [REPORTS]: () => ({ ...REPORT, rows: { items: asked(server, REPORTS).page === '2' ? REPORT.rows.items : [], total: 30 } }),
  });
  const { address } = await openApp('/reports/work-orders?measure=Open&page=9', server);
  await rowOf(PUMP_CHECK.title);
  expect(address()).toBe('/reports/work-orders?measure=Open&page=2');
  expect(screen.getByText('75%')).toBeInTheDocument();
  expect(screen.queryByText('No work order matches this selection.')).not.toBeInTheDocument();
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
  // The hidden bar beside the name has the same text.
  expect(groups.getByRole('cell', { name: 'Without a person' })).toBeInTheDocument();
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
  expect(groups.getByRole('cell', { name: 'Without a team' })).toBeInTheDocument();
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
  // The language of the person wins over the one that the app was opened in.
  const reader = may(READER);
  const server = reports({
    'GET /me': { ...reader, user: { ...reader.user, locale: 'de' } }, [EXPORT]: () => file('text/csv', 'work-orders-2027-01-04.csv'),
  });
  const { user } = await openApp('/reports/work-orders', server);
  await rowOf(PUMP_CHECK.title);
  await user.click(await screen.findByRole('button', { name: 'Als CSV exportieren' }));
  await waitFor(() => expect(asked(server, EXPORT).language).toBe('de'));
});

test('a report that is too large for a file is refused in plain words, and nothing is saved', async () => {
  const { user } = await openApp('/reports/work-orders', reports({ [EXPORT]: () => problem(422, 'report.export_too_large') }));
  await rowOf(PUMP_CHECK.title);
  await user.click(screen.getByRole('button', { name: 'Export as CSV' }));
  await expectAlert('This report has more than 10,000 records. Choose a shorter period or more filters, then try again.');
  expect(saveFile).not.toHaveBeenCalled();
  await waitFor(() => expectFile(true));
});

test('what was said about a file goes away with its filter, not with its page', async () => {
  const name = 'work-orders-2027-01-04.csv';
  const server = reports({ [EXPORT]: () => file('text/csv', name) });
  const { router, user } = await openApp('/reports/work-orders', server);
  await rowOf(PUMP_CHECK.title);
  await user.click(screen.getByRole('button', { name: 'Export as CSV' }));
  const saved = `The file ${name} was handed to the browser.`;
  await screen.findByText(saved);
  await router.navigate('/reports/work-orders?page=2');
  await waitFor(() => expect(asked(server, REPORTS).page).toBe('2'));
  expect(screen.getByText(saved)).toBeInTheDocument();
  await user.click(await screen.findByRole('link', { name: 'Open: 7' }));
  await waitFor(() => expect(screen.queryByText(saved)).not.toBeInTheDocument());

  server.on({ [EXPORT]: () => problem(422, 'report.export_too_large') });
  await rowOf(PUMP_CHECK.title);
  await user.click(screen.getByRole('button', { name: 'Export as CSV' }));
  const refused = /^This report has more than 10,000 records/;
  await screen.findByText(refused);
  await user.click(await screen.findByRole('link', { name: 'Overdue: 2' }));
  await waitFor(() => expect(screen.queryByText(refused)).not.toBeInTheDocument());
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
  expect(screen.queryByRole('button', { name: 'Export as CSV' })).toBeNull();
  expect(screen.queryByRole('link', { name: 'Reports', hidden: true })).not.toBeInTheDocument();
});

test('whoever may see reports finds them in the navigation', async () => {
  await openApp('/reports/work-orders', reports());
  await rowOf(PUMP_CHECK.title);
  expect(screen.getAllByRole('link', { name: 'Reports' })[0]).toHaveAttribute('href', '/reports/work-orders');
});

test('a list of a filter that cannot be read is an error, and the report stays', async () => {
  await openApp('/reports/work-orders', reports({ [`GET ${ORG}/teams`]: () => problem(403, 'auth.forbidden') }));
  await expectAlert('You are not allowed to do this.');
  expect(await rowOf(PUMP_CHECK.title)).toBeDefined();
});

test('the sites of a filter are read again after a failure', async () => {
  let isDown = true;
  const { user } = await openApp('/reports/work-orders', reports({
    [`GET ${ORG}/locations/tree`]: () => (isDown ? problem(503, 'server.unavailable') : TREE),
  }));
  const retry = await screen.findByRole('button', { name: 'Try again' }, { timeout: 5_000 });
  isDown = false;
  await user.click(retry);
  const site = screen.getByRole('button', { name: /^Site/ });
  await user.click(site);
  expect(await listOf(site).findByRole('option', { name: SITE.name, hidden: true })).toBeInTheDocument();
});

test('whoever may not see the places gets the report without a warning about them', async () => {
  await openApp('/reports/work-orders', reports({
    'GET /me': may(['ViewTeams', 'ViewWorkOrders', 'ViewReports']),
    [`GET ${ORG}/locations/tree`]: () => problem(403, 'auth.forbidden'),
  }));
  expect(await rowOf(PUMP_CHECK.title)).toBeDefined();
  expect(alertText()).toBe('');
});
