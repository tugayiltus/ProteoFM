// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { BOOSTER } from '../../../test/assets';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { SITE, TREE } from '../../../test/locations';
import {
  ACTIVE_PLAN, ALL_PERIODS, COMING_PERIOD, MOVED_PERIOD, onMaintenance, PERIODS, PLANS, SUSPENDED_PERIOD, SUSPENDED_PLAN,
} from '../../../test/maintenance';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { listOf, rowOf } from '../../../test/queries';
import { WATER } from '../../../test/workCatalog';
import type { Permission } from '../../api/session';

const LIST = `GET ${PERIODS}`;
const ASSET = `/orgs/${NORTH.id}/assets/${BOOSTER.id}`;
/** Monday is 18 January 2027. */
const WEEK = '/maintenance/calendar?view=week&day=2027-01-20';
const may = (...permissions: Permission[]) => account({ permissions: permissions.map((permission) => ({ permission, facilityIds: null })) });

const calendar = (more: Record<string, Handler | Reply> = {}) => onMaintenance(new FakeApi({
  'GET /me': may('ViewLocations', 'ViewAssets', 'ViewWorkOrders', 'ManageWorkOrders'),
  [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
  [`GET ${ASSET}`]: () => BOOSTER,
})).on(more);

type App = Awaited<ReturnType<typeof openApp>>;

/** The addresses of all periods that a table shows. */
const shownIn = async (name: string) => (await within(await screen.findByRole('table', { name })).findAllByRole('link'))
  .map((link) => link.getAttribute('href')).filter((href) => href?.includes('/periods/')).sort();
const addressOf = ({ planId, periodOn }: { planId: string; periodOn: string }) => `/maintenance/plans/${planId}/periods/${periodOn}`;

async function openMove({ user }: App) {
  const trigger = await screen.findByRole('button', { name: /^Actions for Check the pump, Jan 25, 2027/ });
  await user.click(trigger);
  await user.click(await listOf(trigger).findByRole('menuitem', { name: 'Move', hidden: true }));
  return within(await screen.findByRole('dialog', { name: 'Move' }));
}

test('week, month and list show the same periods', async () => {
  const app = await openApp(WEEK, calendar());
  expect(await shownIn('Maintenance of the week')).toEqual([addressOf(MOVED_PERIOD), addressOf(SUSPENDED_PERIOD)].sort());

  await app.user.click(screen.getByRole('radio', { name: 'Month' }));
  const everything = ALL_PERIODS.map(addressOf).sort();
  expect(await shownIn('Maintenance of the month')).toEqual(everything);
  expect(screen.getByRole('heading', { name: 'January 2027' })).toBeInTheDocument();

  await app.user.click(screen.getByRole('radio', { name: 'List' }));
  expect(await shownIn('Periods')).toEqual(everything);
});

test('the week has a row for each asset and shows a moved period on its new day', async () => {
  const server = calendar();
  await openApp(WEEK, server);
  const pump = await rowOf('Booster pump');
  const cells = pump.getAllByRole('cell').slice(-7);
  expect(cells.map((cell) => within(cell).queryAllByRole('link').length)).toEqual([0, 0, 1, 0, 0, 0, 0]);
  expect(pump.getByRole('link', { name: '08:00 Check the pump' })).toBeInTheDocument();
  expect(pump.getByText('Moved')).toBeInTheDocument();
  expect(pump.getByText('First due Jan 18, 2027, 8:00 AM')).toBeInTheDocument();
  expect((await rowOf('Pump motor')).getByText('Suspended')).toBeInTheDocument();
  expect(Object.fromEntries(new URLSearchParams(server.asked(LIST)[0]))).toMatchObject({ from: '2027-01-18', to: '2027-01-24' });
});

test('every state is a word, not only a color', async () => {
  await openApp('/maintenance/calendar?view=month&day=2027-01-20', calendar());
  const board = within(await screen.findByRole('table', { name: 'Maintenance of the month' }));
  for (const state of ['Done', 'Late', 'Missed', 'Suspended', 'Moved']) {
    expect(board.getByText(state)).toBeInTheDocument();
  }

  expect(board.getAllByText('Coming')).toHaveLength(2);
  expect(board.getAllByText('The first due date was missed.')).toHaveLength(2);
});

test('the steps go to the next week and month', async () => {
  const app = await openApp(WEEK, calendar());
  await app.user.click(await screen.findByRole('button', { name: 'Later' }));
  await waitFor(() => expect(app.address()).toContain('day=2027-01-27'));
  await waitFor(async () => expect(await shownIn('Maintenance of the week')).toEqual([addressOf(COMING_PERIOD)]));
  await app.user.click(screen.getByRole('radio', { name: 'Month' }));
  await app.user.click(await screen.findByRole('button', { name: 'Later' }));
  await waitFor(() => expect(app.address()).toContain('day=2027-02-01'));
  expect(await screen.findByText('No maintenance is due in this time.')).toBeInTheDocument();
});

test('a number of a category opens the list of what it counts', async () => {
  const server = calendar();
  const app = await openApp('/maintenance/calendar?view=month&day=2027-01-20', server);
  const counts = within(await screen.findByRole('table', { name: 'Periods by category' }));
  await app.user.click(counts.getByRole('link', { name: 'Water, Late: 1' }));
  await waitFor(() => expect(Object.fromEntries(new URLSearchParams(server.asked(LIST).at(-1)))).toMatchObject({
    from: '2026-12-28', to: '2027-01-31', status: 'Late', categoryId: WATER.id,
  }));
  await waitFor(async () => expect(await shownIn('Periods')).toEqual([addressOf({ planId: ACTIVE_PLAN.id, periodOn: '2027-01-11' })]));
});

test('the filters go to the server, and the numbers keep all states', async () => {
  const server = calendar();
  await openApp(`${WEEK}&site=${SITE.id}&status=Coming&asset=${BOOSTER.id}`, server);
  await rowOf('Booster pump');
  expect(Object.fromEntries(new URLSearchParams(server.asked(LIST)[0])))
    .toMatchObject({ facilityId: SITE.id, status: 'Coming', assetId: BOOSTER.id });
  await waitFor(() => expect(server.asked(`${LIST}/summary`)).not.toHaveLength(0));
  expect(server.asked(`${LIST}/summary`)[0]).not.toContain('status');
  expect(screen.getByRole('button', { name: 'Show all assets' })).toBeInTheDocument();
});

test('a board with too many periods asks for a filter instead of showing a part', async () => {
  await openApp(WEEK, calendar({ [LIST]: () => ({ items: ALL_PERIODS, total: 501 }) }));
  expect(await screen.findByText(/^501 periods are too many for one board\./)).toBeInTheDocument();
  expect(screen.queryByRole('table', { name: 'Maintenance of the week' })).not.toBeInTheDocument();
});

test('a time that is too long says what to change', async () => {
  const server = calendar({ [LIST]: () => problem(400, 'validation.failed', { errors: { to: ['maintenance.too_many_periods'] } }) });
  await openApp('/maintenance/calendar?view=list&from=2027-01-01&to=2027-12-31', server);
  expect(await screen.findByText('This is too much for one view. Choose a shorter time or one site.')).toBeInTheDocument();
});

test('a period is moved from the list, and a refusal keeps every entry', async () => {
  const move = `POST ${PLANS}/${ACTIVE_PLAN.id}/occurrences/${COMING_PERIOD.periodOn}/reschedule`;
  let isFree = false;
  const server = calendar({ [move]: () => (isFree ? COMING_PERIOD : problem(409, 'maintenance.conflict')) });
  const app = await openApp('/maintenance/calendar?view=list&day=2027-01-20', server);
  const dialog = await openMove(app);
  const day = await dialog.findByLabelText(/^New day/);
  await app.user.clear(day);
  await app.user.type(day, '2027-01-26{Enter}');
  await app.user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'Can is away.');
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  await expectAlert('Another plan needs the same asset, person or team at this time.');
  expect(dialog.getByRole('textbox', { name: /^Reason/ })).toHaveValue('Can is away.');

  isFree = true;
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
  expect(server.sent(move)).toHaveLength(2);
  expect(server.sent(move)[1]).toEqual({ version: 4, dueOn: '2027-01-26', localMinute: 480, reason: 'Can is away.' });
});

test('work that is done cannot be moved', async () => {
  await openApp('/maintenance/calendar?view=list&day=2027-01-20&status=Done', calendar());
  expect(await shownIn('Periods')).toHaveLength(1);
  expect(screen.queryByRole('button', { name: /^Actions for/ })).not.toBeInTheDocument();
});

test('the card of an asset shows the last and the next maintenance and its plans', async () => {
  const [suspend, resume] = [`POST ${PLANS}/${ACTIVE_PLAN.id}/suspend`, `POST ${PLANS}/${SUSPENDED_PLAN.id}/resume`];
  const server = calendar({ [suspend]: () => ACTIVE_PLAN, [resume]: () => SUSPENDED_PLAN });
  const app = await openApp(`/assets/${BOOSTER.id}?tab=maintenance`, server);
  const panel = within(await screen.findByRole('tabpanel', { name: 'Maintenance' }));
  expect(await panel.findAllByText('Jan 4, 2027, 10:00 AM')).toHaveLength(2);
  expect(panel.getAllByText('Jan 20, 2027, 8:00 AM')).toHaveLength(2);
  expect(panel.getByRole('link', { name: 'Check the pump' })).toHaveAttribute('href', `/maintenance/plans/${ACTIVE_PLAN.id}`);
  expect(panel.getByRole('link', { name: 'New maintenance plan' })).toHaveAttribute('href', `/maintenance/plans/new?asset=${BOOSTER.id}`);

  await app.user.click(panel.getByRole('button', { name: 'Suspend Check the pump' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Suspend' }));
  await app.user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'In repair.');
  await app.user.click(dialog.getByRole('button', { name: 'Suspend' }));
  await waitFor(() => expect(server.sent(suspend)).toEqual([{ version: 4, reason: 'In repair.' }]));
  await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
  await app.user.click(panel.getByRole('button', { name: 'Resume Grease the motor' }));
  await waitFor(() => expect(server.sent(resume)).toEqual([{ version: 7 }]));
});

test('people who do not plan work read the maintenance of an asset only', async () => {
  await openApp(`/assets/${BOOSTER.id}?tab=maintenance`, calendar({ 'GET /me': may('ViewAssets') }));
  const panel = within(await screen.findByRole('tabpanel', { name: 'Maintenance' }));
  expect(await panel.findByText('Check the pump')).toBeInTheDocument();
  expect(panel.queryByRole('link', { name: 'Check the pump' })).not.toBeInTheDocument();
  expect(panel.queryByRole('button')).not.toBeInTheDocument();
  expect(panel.queryByRole('link', { name: 'New maintenance plan' })).not.toBeInTheDocument();
});
