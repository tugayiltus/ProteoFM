// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { beforeEach, expect, test, vi } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { BOOSTER, itemOf } from '../../../test/assets';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { OTHER_SITE, SITE, TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { chooseEntry, listOf, rowOf } from '../../../test/queries';
import { CATALOGUE, COMPLETED_WORK, DUE_CONTROLS, figure, HEALTH, LATE_WORK, onReportCatalogue, ON_TIME, RESULT, USED_PARTS } from '../../../test/reportCatalogue';
import { NIGHT, TEAMS } from '../../../test/teams';
import { DRIP, PUMP_CHECK } from '../../../test/workOrders';
import { saveFile } from '../../shell/saveFile';
import { recordAddress } from './result';

// The test browser cannot save a file.
vi.mock('../../shell/saveFile', () => ({ saveFile: vi.fn() }));
beforeEach(() => vi.mocked(saveFile).mockClear());

const ORG = `/orgs/${NORTH.id}`;
const READER = ['ViewReports', 'ViewLocations', 'ViewTeams', 'ViewAssets'] as const;
const answer = (id: string) => `GET ${CATALOGUE}/${id}`;
const page = (id: string, query = '') => `/reports/${id}${query}`;
const reports = (more: Record<string, Handler | Reply> = {}) => onReportCatalogue(new FakeApi({
  'GET /me': account({ permissions: READER.map((permission) => ({ permission, facilityIds: null })) }),
  [`GET ${ORG}/locations/tree`]: () => TREE,
  [`GET ${ORG}/teams`]: () => ({ items: TEAMS, total: TEAMS.length }),
  [`GET ${ORG}/assets/${BOOSTER.id}`]: () => BOOSTER,
})).on(more);
const asked = (server: FakeApi, route: string) => Object.fromEntries(new URLSearchParams(server.asked(route).at(-1)));
const pageOne = { page: '1', pageSize: '25' };

test('a link opens the result with its days, site, team and groups', async () => {
  const server = reports();
  await openApp(page(COMPLETED_WORK.id, `?from=2026-12-06&to=2027-01-04&site=${SITE.id}&team=${NIGHT.id}&dimension=Site`), server);
  const table = await screen.findByRole('table', { name: 'By Site' });
  expect(asked(server, answer(COMPLETED_WORK.id))).toEqual({
    ...pageOne, from: '2026-12-06', to: '2027-01-04', facilityId: SITE.id, teamId: NIGHT.id, dimension: 'Site',
  });
  expect(within(table).getAllByRole('row').slice(1).map((row) => within(row).getAllByRole('cell').map(({ textContent }) => textContent)))
    .toEqual([[SITE.name, '9', '9 records'], [OTHER_SITE.name, '3', '3 records']]);
  expect(screen.getByRole('img', { name: /^By Site: a drawing of 2 values\./ })).toBeInTheDocument();
  expect(screen.getByRole('heading', { level: 1, name: COMPLETED_WORK.name })).toBeInTheDocument();
});

test('each record leads to its page', async () => {
  await openApp(page(COMPLETED_WORK.id), reports());
  const table = await screen.findByRole('table', { name: 'Records' });
  expect(within(table).getByRole('link', { name: PUMP_CHECK.title })).toHaveAttribute('href', `/work-orders/${PUMP_CHECK.id}`);
  expect((await rowOf(PUMP_CHECK.title)).getByText(NIGHT.name)).toBeInTheDocument();
  expect(within(table).getByRole('link', { name: DRIP.title })).toBeInTheDocument();
});

test('a share without anything to hold it against reads no data and never zero', async () => {
  const totals = [figure(null, { numerator: 0, denominator: 0, rows: 0 })];
  await openApp(page(ON_TIME.id), reports({ [answer(ON_TIME.id)]: () => ({ ...RESULT, id: ON_TIME.id, totals, slices: [], sliceCount: 0, rows: { items: [], total: 0 } }) }));
  expect(await screen.findByText('No data')).toBeInTheDocument();
  expect(screen.getByText('0 against 0')).toBeInTheDocument();
  expect(screen.queryByText(/%/)).not.toBeInTheDocument();
  expect(await screen.findByRole('heading', { name: 'No records match these filters.' })).toBeInTheDocument();
});

test('a share shows what it was made of', async () => {
  const totals = [figure(66.6667, { numerator: 2, denominator: 3, rows: 3 })];
  await openApp(page(ON_TIME.id), reports({ [answer(ON_TIME.id)]: () => ({ ...RESULT, totals }) }));
  expect(await screen.findByText('66.7%')).toBeInTheDocument();
  expect(screen.getByText('2 against 3')).toBeInTheDocument();
});

test('missing labour and missing values are said', async () => {
  const totals = [figure(120, { unit: 'EUR', hasGaps: true }), figure(80, { unit: 'USD' })];
  const report = { ...COMPLETED_WORK, unit: 'Money' };
  await openApp(page(COMPLETED_WORK.id), reports({
    [`GET ${CATALOGUE}`]: () => [report], [answer(COMPLETED_WORK.id)]: () => ({ ...RESULT, totals, isPartial: true }),
  }));
  expect(await screen.findByText('These amounts are without labour, because you may not see its costs.')).toBeInTheDocument();
  expect(screen.getByText('Some records have no value. They are not part of the figures.')).toBeInTheDocument();
  // Two currencies are never added.
  expect(screen.getByText('€120.00')).toBeInTheDocument();
  expect(screen.getByText('$80.00')).toBeInTheDocument();
});

test('a report about now takes no days, and what an address adds is left out', async () => {
  const server = reports();
  await openApp(page(LATE_WORK.id, '?from=2026-12-06&dimension=Day'), server);
  expect(await screen.findByText(/^This report shows how things are now/)).toBeInTheDocument();
  await waitFor(() => expect(asked(server, answer(LATE_WORK.id))).toEqual(pageOne));
  expect(screen.queryByLabelText('First day')).not.toBeInTheDocument();
  expect(screen.getByRole('button', { name: /^Team/ })).toBeInTheDocument();
});

test('a report without teams offers none and says that it looks ahead', async () => {
  const server = reports();
  await openApp(page(DUE_CONTROLS.id, `?team=${NIGHT.id}`), server);
  expect(await screen.findByText(/At most 366 days\. Without days it looks at the next 30 days\./)).toBeInTheDocument();
  await waitFor(() => expect(asked(server, answer(DUE_CONTROLS.id))).toEqual(pageOne));
  expect(screen.queryByRole('button', { name: /^Team/ })).not.toBeInTheDocument();
});

test('another site takes the asset of the old one away', async () => {
  const { address, user } = await openApp(page(COMPLETED_WORK.id, `?site=${SITE.id}&asset=${BOOSTER.id}`), reports());
  await chooseEntry(user, await screen.findByRole('button', { name: /^Site/ }), OTHER_SITE.name);
  await waitFor(() => expect(address()).toBe(page(COMPLETED_WORK.id, `?site=${OTHER_SITE.id}`)));
});

test('an asset chosen as a filter keeps the focus and stands in the address', async () => {
  const server = reports({ [`GET ${ORG}/assets`]: () => ({ items: [itemOf(BOOSTER)], total: 1 }) });
  const { address, user } = await openApp(page(COMPLETED_WORK.id, `?site=${SITE.id}`), server);
  await chooseEntry(user, await screen.findByRole('combobox', { name: /^Asset/ }), `${BOOSTER.name} (${BOOSTER.code})`);
  await waitFor(() => expect(address()).toBe(page(COMPLETED_WORK.id, `?site=${SITE.id}&asset=${BOOSTER.id}`)));
});

test('the chosen groups stand in the address, and days are drawn as a line', async () => {
  const { address, user } = await openApp(page(COMPLETED_WORK.id), reports());
  const groups = await screen.findByRole('combobox', { name: 'Group by' });
  await user.click(groups);
  await user.click(await listOf(groups).findByRole('option', { name: 'Day', hidden: true }));
  await waitFor(() => expect(address()).toBe(page(COMPLETED_WORK.id, '?dimension=Day')));
  const table = await screen.findByRole('table', { name: 'By Day' });
  expect(within(table).getByText('Jan 3, 2027')).toBeInTheDocument();
  expect(screen.getByRole('img', { name: /^By Day: a drawing of 2 values/ })).toBeInTheDocument();
});

test.each([['Export as CSV', 'Csv'], ['Export as Excel file', 'Xlsx'], ['Export as PDF', 'Pdf']])('%s asks with the same filter', async (label, format) => {
  const route = `${answer(COMPLETED_WORK.id)}/export`;
  const name = `R02.${format.toLowerCase()}`;
  const server = reports({
    [route]: () => new Response('content', { headers: { 'Content-Type': 'application/octet-stream', 'Content-Disposition': `attachment; filename=${name}` } }),
  });
  const { user } = await openApp(page(COMPLETED_WORK.id, `?from=2026-12-06&site=${SITE.id}&dimension=Site`), server);
  await screen.findByRole('table', { name: 'By Site' });
  await user.click(screen.getByRole('button', { name: label }));
  expect(await screen.findByText(`The file ${name} was handed to the browser.`)).toBeInTheDocument();
  expect(asked(server, route)).toEqual({ from: '2026-12-06', facilityId: SITE.id, format, language: 'en' });
  expect(vi.mocked(saveFile)).toHaveBeenCalledWith(expect.anything(), name);
});

test('days that are too long are explained', async () => {
  await openApp(page(COMPLETED_WORK.id, '?from=2020-01-01&to=2027-01-01'), reports({ [answer(COMPLETED_WORK.id)]: () => problem(422, 'report.range') }));
  await expectAlert('This period is too long for the report. Choose fewer days.');
});

test.each([[USED_PARTS, /You do not have the rights/], [HEALTH, /does not keep the records/]])('a report that is closed says why and asks nothing', async (report, reason) => {
  const server = reports();
  await openApp(page(report.id), server);
  expect(await screen.findByRole('heading', { name: reason })).toBeInTheDocument();
  expect(server.asked(answer(report.id))).toEqual([]);
});

test('an address without a report says so', async () => {
  await openApp(page('nowhere'), reports());
  expect(await screen.findByRole('heading', { name: 'There is no report with this address.' })).toBeInTheDocument();
  // The menu has the same link.
  expect(within(screen.getByRole('main')).getByRole('link', { name: 'All reports' })).toHaveAttribute('href', '/reports');
});

test('a person and a budget have no page to open', () => {
  expect(recordAddress('Person', 'x')).toBeNull();
  expect(recordAddress('Budget', 'x')).toBeNull();
  expect(recordAddress('Certificate', 'x')).toBe('/checks/certificates/x');
});

test('an asset whose name is refused says so and can be taken away', async () => {
  const server = reports({ [`GET ${ORG}/assets/${BOOSTER.id}`]: () => problem(404, 'not_found') });
  const { address } = await openApp(page(COMPLETED_WORK.id, `?site=${SITE.id}&asset=${BOOSTER.id}`), server);
  expect(await screen.findByRole('button', { name: /Chosen, but you cannot see its name/ })).toBeInTheDocument();
  expect(address()).toContain(BOOSTER.id);
});
