// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { BOOSTER } from '../../../test/assets';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { SITE, TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { DASHBOARD, OVERVIEW, PORTAL_DASHBOARD, SUMMARY } from '../../../test/reports';
import { DISTRIBUTION, NO_WORK } from '../../../test/workBoard';
import { INSPECTION } from '../../../test/workCatalog';
import { PUMP_CHECK } from '../../../test/workOrders';

const ORG = `/orgs/${NORTH.id}`;
const FIGURES = `GET ${ORG}/dashboard`;
const DAILY = `GET ${ORG}/dashboard/overview`;
const PLANNER = ['ViewLocations', 'ViewAssets', 'ViewWorkOrders', 'ManageWorkOrders', 'ViewReports'] as const;

const may = (permissions: readonly (typeof PLANNER)[number][]) =>
  account({ permissions: permissions.map((permission) => ({ permission, facilityIds: null })) });
const figures = (more: Record<string, Handler | Reply> = {}) => new FakeApi({
  'GET /me': may(PLANNER),
  [FIGURES]: () => DASHBOARD,
  [DAILY]: () => OVERVIEW,
  [`GET ${ORG}/locations/tree`]: () => TREE,
  ...more,
});
const figure = (name: string | RegExp) => screen.findByRole('link', { name });
const targetOf = (link: HTMLElement) => {
  const [path, query] = (link.getAttribute('href') ?? '').split('?');
  return { path, filters: Object.fromEntries(new URLSearchParams(query)) };
};

test('without a period the page counts today, and each figure opens the list with the same filters', async () => {
  const server = figures();
  await openApp(`/dashboard?site=${SITE.id}`, server);
  expect(targetOf(await figure('Overdue: 2'))).toEqual({
    path: '/work-orders', filters: { measure: 'Overdue', site: SITE.id, today: 'true' },
  });
  expect(targetOf(await figure('Waiting for approval: 4')).filters.measure).toBe('WaitingForApproval');
  expect(targetOf(await figure('Cancelled: 0')).filters.measure).toBe('Cancelled');
  expect(await figure('Open: 1,240')).toBeInTheDocument();
  expect(Object.fromEntries(new URLSearchParams(server.asked(FIGURES)[0]))).toEqual({ facilityId: SITE.id, today: 'true' });
});

test('the figures of the work stand first and the short cuts last', async () => {
  await openApp('/dashboard', figures());
  await screen.findByRole('heading', { name: 'My open work' });
  const names = screen.getAllByRole('heading', { level: 2 }).map(({ textContent }) => textContent);
  expect(names[0]).toBe('Work orders in figures');
  expect(names.at(-1)).toBe('Short cuts');
});

test('the days of the address go to the server and into every link', async () => {
  const server = figures();
  await openApp('/dashboard?from=2027-01-04&to=2027-01-05', server);
  expect(targetOf(await figure('Completed: 9')).filters).toEqual({ measure: 'Completed', from: '2027-01-04', to: '2027-01-05' });
  expect(targetOf(await figure('Inspection'))).toEqual({
    path: '/work-orders', filters: { measure: 'Open', type: INSPECTION.id, from: '2027-01-04', to: '2027-01-05' },
  });
  expect(screen.getByText(/^Jan 4, 2027 to Jan 5, 2027, counted on Jan 4, 2027/)).toBeInTheDocument();
  expect(Object.fromEntries(new URLSearchParams(server.asked(FIGURES)[0]))).toEqual({ from: '2027-01-04', to: '2027-01-05' });
});

test('each department has a card with its work and its states', async () => {
  const columns = { new: 2, read: 0, started: 1, paused: 1, finished: 0, cancelled: 0, postponed: 0, inReview: 0 };
  const department = { id: '0199b3a0-0000-7000-8000-000000000091', name: 'Operations', total: 4, columns };
  const none = { id: null, name: null, total: 1, columns: { ...columns, new: 1, started: 0, paused: 0 } };
  const server = figures({ [DISTRIBUTION]: () => ({ ...NO_WORK, total: 5, departments: [department, none] }) });
  await openApp(`/dashboard?site=${SITE.id}`, server);
  expect(targetOf(await figure('Operations: 4'))).toEqual({ path: '/work-orders', filters: { department: department.id, site: SITE.id, today: 'true' } });
  expect(screen.getByText('New: 2, Started: 1, Paused: 1')).toBeInTheDocument();
  expect(screen.getByText('All departments together: 5')).toBeInTheDocument();
  expect(screen.getByText('Without a department')).toBeInTheDocument();
  // The list has no filter for work without a department, so this card leads nowhere.
  expect(screen.queryByRole('link', { name: /^Without a department/ })).not.toBeInTheDocument();
});

test('today takes the days away, and stays pressed because nothing else is chosen', async () => {
  const server = figures();
  const { address, user } = await openApp('/dashboard?from=2027-01-04', server);
  await figure('Overdue: 2');
  const today = screen.getByRole('button', { name: 'Today' });
  expect(today).toHaveAttribute('aria-pressed', 'false');
  await user.click(today);
  await waitFor(() => expect(address()).toBe('/dashboard'));
  expect(screen.getByRole('button', { name: 'Today' })).toHaveAttribute('aria-pressed', 'true');
  await waitFor(() => expect(server.asked(FIGURES).at(-1)).toBe('today=true'));
});

test('a figure that the server leaves empty is not shown as zero', async () => {
  const summary = { ...SUMMARY, waitingForApproval: null };
  await openApp('/dashboard', figures({ [FIGURES]: () => ({ ...DASHBOARD, summary, repairTime: null, criticalAssets: null }) }));
  await figure('Overdue: 2');
  expect(screen.queryByText('Waiting for approval')).not.toBeInTheDocument();
  expect(screen.queryByText('Average repair time')).not.toBeInTheDocument();
  expect(screen.queryByRole('heading', { name: 'Critical assets' })).not.toBeInTheDocument();
});

test('the average repair time of nothing is said in words', async () => {
  const { unmount } = await openApp('/dashboard', figures());
  expect(await screen.findByText('3.5 hr')).toBeInTheDocument();
  expect(screen.getByText('From 2 completed repairs.')).toBeInTheDocument();
  unmount();
  await openApp('/dashboard', figures({ [FIGURES]: () => ({ ...DASHBOARD, repairTime: { averageHours: null, count: 0 } }) }));
  expect(await screen.findByText('No completed repair to measure.')).toBeInTheDocument();
});

test('the open work by type is a table, so the bars say nothing that the numbers do not say', async () => {
  await openApp('/dashboard', figures());
  const table = within(await screen.findByRole('table', { name: 'Open work by type' }));
  const row = table.getByRole('row', { name: /Inspection/ });
  expect(within(row).getByText('7')).toBeInTheDocument();
  expect(table.queryByRole('progressbar')).not.toBeInTheDocument();
});

test('work of today, assets that do not run and the last activities lead to their records', async () => {
  await openApp(`/dashboard?site=${SITE.id}`, figures());
  const today = within(await screen.findByRole('list', { name: 'Due today' }));
  expect(today.getByRole('link', { name: new RegExp(PUMP_CHECK.title) })).toHaveAttribute('href', `/work-orders/${PUMP_CHECK.id}`);
  // The server counts six and shows the first ones.
  expect(targetOf(screen.getByRole('link', { name: 'All work due today' })).filters).toEqual({ measure: 'DueToday', site: SITE.id, today: 'true' });
  expect(screen.getByText('Not running now: 1 of 5')).toBeInTheDocument();
  const critical = within(screen.getByRole('list', { name: 'Critical assets' }));
  expect(critical.getByRole('link', { name: new RegExp(BOOSTER.name) })).toHaveAttribute('href', `/assets/${BOOSTER.id}`);
  expect(screen.getByRole('link', { name: 'All critical assets' })).toHaveAttribute('href', `/assets/critical?site=${SITE.id}`);
  expect(screen.getByRole('link', { name: 'All activity' })).toHaveAttribute('href', `/activity?site=${SITE.id}`);
});

test('there are only the short cuts that the server grants', async () => {
  await openApp('/dashboard', figures({ [FIGURES]: () => ({ ...DASHBOARD, shortcuts: ['AllWork'] }) }));
  expect(await screen.findByRole('link', { name: 'All work orders' })).toHaveAttribute('href', '/work-orders');
  for (const name of ['Invite a person', 'New work order', 'New request']) {
    expect(screen.queryByRole('link', { name })).not.toBeInTheDocument();
  }
});

test('every short cut leads to its page', async () => {
  await openApp('/dashboard', figures());
  expect(await screen.findByRole('link', { name: 'New work order' })).toHaveAttribute('href', '/work-orders/new');
  expect(screen.getByRole('link', { name: 'New request' })).toHaveAttribute('href', '/portal/requests/new');
  expect(screen.getByRole('link', { name: 'Invite a person' })).toHaveAttribute('href', '/admin/invitations');
  expect(screen.getByRole('link', { name: 'Work due today' })).toHaveAttribute('href', '/work-orders?measure=DueToday&today=true');
});

test('the short cuts keep the site where their page knows it', async () => {
  await openApp(`/dashboard?site=${SITE.id}`, figures());
  expect(targetOf(await screen.findByRole('link', { name: 'Work due today' })).filters).toEqual({ measure: 'DueToday', site: SITE.id, today: 'true' });
  const shortcuts = screen.getAllByRole('link').map((link) => link.getAttribute('href'));
  for (const path of ['/work-orders', '/operations/approvals', '/reports/work-orders', '/activity']) {
    expect(shortcuts).toContain(`${path}?site=${SITE.id}`);
  }

  for (const path of ['/work-orders/new', '/portal/requests/new', '/admin/invitations', '/scan']) {
    expect(shortcuts).toContain(path);
  }
});

test('a site that the address invents is left out', async () => {
  const server = figures();
  await openApp('/dashboard?site=main', server);
  expect(targetOf(await figure('Overdue: 2')).filters).toEqual({ measure: 'Overdue', today: 'true' });
  expect(server.asked(FIGURES)[0]).toBe('today=true');
});

test('somebody without figures gets the short cuts, no filters and no request for the sites', async () => {
  const server = figures({
    'GET /me': account({ permissions: [{ permission: 'CreateRequests', facilityIds: null }] }), [FIGURES]: () => PORTAL_DASHBOARD,
  });
  await openApp('/dashboard', server);
  expect(await screen.findByRole('link', { name: 'New request' })).toBeInTheDocument();
  expect(screen.getByRole('heading', { name: 'There are no figures for you here.' })).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Today' })).not.toBeInTheDocument();
  expect(server.asked(`GET ${ORG}/locations/tree`)).toEqual([]);
  expect(server.asked(DAILY)).toEqual([]);
});

test('empty lists say so', async () => {
  await openApp('/dashboard', figures({
    [FIGURES]: () => ({
      ...DASHBOARD, summary: { ...SUMMARY, dueToday: 0 }, dueToday: [], openByWorkType: [], activities: [],
      criticalAssets: { total: 0, notRunning: 0, assets: [] },
    }),
  }));
  for (const text of ['No work is due today.', 'There is no open work.', 'There are no critical assets.', 'Nothing matches these filters.']) {
    expect(await screen.findByText(text)).toBeInTheDocument();
  }
  expect(screen.queryByRole('link', { name: 'All work due today' })).not.toBeInTheDocument();
});

test('without a connection the page says so and reads the figures again', async () => {
  let isDown = true;
  const { user } = await openApp('/dashboard', figures({
    [FIGURES]: () => {
      if (isDown) {
        throw new TypeError('Failed to fetch');
      }

      return DASHBOARD;
    },
  }));
  const retry = await screen.findByRole('button', { name: 'Try again' }, { timeout: 5000 });
  isDown = false;
  await user.click(retry);
  expect(await figure('Overdue: 2')).toBeInTheDocument();
});

test('a lost right is said, and no figure is shown', async () => {
  await openApp('/dashboard', figures({ [FIGURES]: () => problem(403, 'auth.forbidden') }));
  await expectAlert('You are not allowed to do this.');
  expect(screen.queryByRole('link', { name: /^Overdue/ })).not.toBeInTheDocument();
});

test('today and all time stand side by side, and every figure opens exactly its records', async () => {
  const server = figures();
  await openApp(`/dashboard?site=${SITE.id}`, server);
  expect(targetOf(await figure('New, Today: 3'))).toEqual({ path: '/work-orders', filters: { stage: 'New', site: SITE.id, today: 'true' } });
  expect(targetOf(await figure('New, All time: 1,200')).filters).toEqual({ stage: 'New', site: SITE.id });
  expect(targetOf(await figure('Completed, All time: 5,000')).filters).toEqual({ stage: 'Completed', site: SITE.id });
  const table = within(screen.getByRole('table', { name: 'Work by stage' }));
  expect(table.getAllByRole('columnheader').map(({ textContent }) => textContent)).toEqual(['Stage', 'Today', 'All time']);
  expect(Object.fromEntries(new URLSearchParams(server.asked(DAILY)[0]))).toEqual({ facilityId: SITE.id, today: 'true' });
});

test('chosen days get a column of their own and count for the departments', async () => {
  await openApp('/dashboard?from=2027-01-04&to=2027-01-05', figures());
  const days = { from: '2027-01-04', to: '2027-01-05' };
  expect(targetOf(await figure('Started, Jan 4, 2027 to Jan 5, 2027: 6')).filters).toEqual({ stage: 'Started', ...days });
  expect(targetOf(await figure('Technical services, New: 2')).filters).toEqual({ stage: 'New', department: OVERVIEW.departments[0]?.id, ...days });
});

test('the groups of the person open their work, whatever the days are', async () => {
  await openApp('/dashboard?from=2027-01-04', figures());
  for (const [name, show] of [
    ['Assigned to me: 5', 'AssignedToMe'], ['With my teams: 11', 'MyTeams'], ['With my departments: 12', 'MyDepartments'],
    ['From my requests: 1', 'MyRequests'], ['Entered by me: 0', 'CreatedByMe'], ['Mine in any way: 21', 'AllMine'],
  ] as const) {
    expect(targetOf(await figure(name)).filters).toEqual({ measure: 'Open', show });
  }
});

test('urgent work, decisions and the types lead to their records', async () => {
  await openApp(`/dashboard?site=${SITE.id}`, figures());
  expect(targetOf(await figure('High priority: 14')).filters).toEqual({ measure: 'Open', site: SITE.id, priority: 'High' });
  expect(targetOf(await figure('Very high priority: 15')).filters).toEqual({ measure: 'Open', site: SITE.id, priority: 'VeryHigh' });
  expect(targetOf(await figure('Requests to decide: 16'))).toEqual({ path: '/operations/approvals', filters: { site: SITE.id } });
  expect(targetOf(await figure('Inspection, Not begun: 6')).filters).toEqual({ stage: 'New', site: SITE.id, type: INSPECTION.id });
  expect(targetOf(await figure('Inspection, Completed: 13')).filters).toEqual({
    measure: 'CompletedLastSevenDays', site: SITE.id, type: INSPECTION.id,
  });
});

test.each([
  [{ actualHours: 2.5, targetHours: 4, count: 8, state: 'Reached' }, /^Target reached\. Promised: 4 hr\./],
  [{ actualHours: 6, targetHours: 4, count: 8, state: 'Missed' }, /^Target missed\. Promised: 4 hr\./],
  [{ actualHours: null, targetHours: null, count: 0, state: 'NoData' }, /^No completed repair had a promised time\.$/],
])('the repair time says in words whether the target was reached: %o', async (repairTarget, words) => {
  await openApp('/dashboard', figures({ [DAILY]: () => ({ ...OVERVIEW, repairTarget }) }));
  expect(await screen.findByText(words)).toBeInTheDocument();
});

test('critical assets show their warning in words and their last fault', async () => {
  await openApp('/dashboard', figures());
  const table = within(await screen.findByRole('table', { name: 'Warnings of critical assets' }));
  const booster = within(table.getByRole('row', { name: new RegExp(BOOSTER.name) }));
  expect(booster.getByText('It stands')).toBeInTheDocument();
  expect(booster.getByText(/Jan 3, 2027/)).toBeInTheDocument();
  expect(booster.getByRole('link', { name: BOOSTER.name })).toHaveAttribute('href', `/assets/${BOOSTER.id}`);
  const generator = within(table.getByRole('row', { name: /Generator/ }));
  expect(generator.getByText('No warning')).toBeInTheDocument();
  expect(generator.getByText('No fault known')).toBeInTheDocument();
});

test('what the person may not see is left out, not shown as zero', async () => {
  await openApp('/dashboard', figures({
    [DAILY]: () => ({ ...OVERVIEW, waitingForApproval: null, repairTarget: null, criticalAssets: [], departments: [], types: [] }),
  }));
  await figure('High priority: 14');
  expect(screen.queryByText('Requests to decide')).not.toBeInTheDocument();
  expect(screen.queryByText('Repair time and target')).not.toBeInTheDocument();
  for (const name of ['Warnings of critical assets', 'Work by department', 'Work by type']) {
    expect(screen.queryByRole('table', { name })).not.toBeInTheDocument();
  }
});

test('a refused daily view is said beside the figures', async () => {
  await openApp('/dashboard', figures({ [DAILY]: () => problem(403, 'auth.forbidden') }));
  expect(await figure('Overdue: 2')).toBeInTheDocument();
  await expectAlert('You are not allowed to do this.');
  await waitFor(() => expect(screen.queryByRole('status', { name: 'Loading' })).toBeNull());
});
