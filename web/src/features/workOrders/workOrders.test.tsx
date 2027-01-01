// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test, vi } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { ASSETS, BOOSTER, itemOf } from '../../../test/assets';
import { HEARD } from '../../../test/assistance';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { CREATE_NEAR, CREATE_READ, DEVICE_PLACE } from '../../../test/fieldRules';
import { BUILDING, OTHER_SITE, ROOM, SITE, TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { chooseEntry, rowOf } from '../../../test/queries';
import { SUMMARY } from '../../../test/reports';
import { SENT_FORM } from '../../../test/requestCatalog';
import { NIGHT, TEAMS } from '../../../test/teams';
import { enterNoTime, expectUnreadRefused } from '../../../test/unreadTime';
import { INSPECTION, WATER, WORK_TYPES } from '../../../test/workCatalog';
import { CAN, DRIP, ECE, MEASURED, PUMP_CHECK, sideRoutes, WORK_HISTORY, workItem } from '../../../test/workOrders';
import type { components } from '../../api/schema';

type CreationProof = components['schemas']['CreationProof'];

const ORG = `/orgs/${NORTH.id}`;
const LIST = `GET ${ORG}/work-orders`;
const SUMMARY_OF_WORK = `GET ${ORG}/work-orders/summary`;
const CREATE = `POST ${ORG}/work-orders`;
const ONE = `${ORG}/work-orders/${PUMP_CHECK.id}`;
const PLANNER = ['ViewLocations', 'ViewTeams', 'ViewAssets', 'ViewWorkOrders', 'ManageWorkOrders'] as const;
const TECHNICIAN = ['ViewLocations', 'ViewWorkOrders'] as const;

const may = (permissions: readonly (typeof PLANNER)[number][], sites: string[] | null = null) =>
  account({ permissions: permissions.map((permission) => ({ permission, facilityIds: sites })) });

const work = (more: Record<string, Handler | Reply> = {}) => new FakeApi({
  'GET /me': may(PLANNER),
  [LIST]: () => ({ items: [workItem(PUMP_CHECK), workItem(DRIP)], total: 2 }),
  [`GET ${ONE}`]: () => PUMP_CHECK,
  [`GET ${ONE}/history`]: () => ({ items: WORK_HISTORY, total: WORK_HISTORY.length }),
  [`GET ${ONE}/time-entries`]: () => ({ items: [], total: 0 }),
  [`GET ${ONE}/files`]: () => ({ items: [], total: 0 }),
  ...sideRoutes(ONE),
  [`GET ${ORG}/locations/tree`]: () => TREE,
  [`GET ${ORG}/work-types`]: () => ({ items: WORK_TYPES, total: WORK_TYPES.length }),
  [`GET ${ORG}/request-categories`]: () => ({ items: [WATER], total: 1 }),
  [`GET ${ORG}/assets`]: () => ({ items: ASSETS.map(itemOf), total: ASSETS.length }),
  [`GET ${ORG}/assets/${BOOSTER.id}`]: () => BOOSTER,
  [`GET ${ORG}/teams`]: () => ({ items: TEAMS, total: TEAMS.length }),
  [`GET ${ORG}/departments`]: () => ({ items: [], total: 0 }),
  [`GET ${ORG}/work-orders/assignees`]: () => ({ items: [CAN, ECE], total: 2 }),
  ...more,
});

type App = Awaited<ReturnType<typeof openApp>>;

async function chooseSite({ user }: App, name: string) {
  await user.click(await screen.findByRole('button', { name: /^Site/ }));
  await user.click(await screen.findByRole('option', { name, hidden: true }));
}

async function fillIn({ user }: App) {
  await user.type(screen.getByRole('textbox', { name: /^Subject/ }), ' Clean the filter ');
  await user.type(screen.getByRole('textbox', { name: /^Description/ }), 'The one behind the door.');
  await chooseEntry(user, screen.getByRole('combobox', { name: /^Work type/ }), 'Inspection');
}

test('the filters go to the server, and the days become times of the person', async () => {
  const server = work();
  await openApp(
    `/work-orders?search=pump&show=MyTeams&status=Open&priority=High&site=${SITE.id}&team=${NIGHT.id}&dueFrom=2027-01-04&dueUntil=2027-01-05`,
    server,
  );
  await rowOf(PUMP_CHECK.title);
  const asked = Object.fromEntries(new URLSearchParams(server.asked(LIST)[0]));
  expect(asked).toMatchObject({ search: 'pump', group: 'MyTeams', status: 'Open', priority: 'High', facilityId: SITE.id, teamId: NIGHT.id });
  // Both days count in full.
  expect(Date.parse(asked.dueTo ?? '') - Date.parse(asked.dueFrom ?? '')).toBe(48 * 3_600_000);
  expect(asked).not.toHaveProperty('unassigned');
});

test('an asset chosen under the further filters keeps the focus and goes to the server', async () => {
  const server = work();
  const { user } = await openApp('/work-orders', server);
  await user.click(await screen.findByRole('button', { name: /^More filters/ }));
  await chooseEntry(user, await screen.findByRole('combobox', { name: /^Asset/ }), `${BOOSTER.name} (${BOOSTER.code})`);
  await waitFor(() => expect(new URLSearchParams(server.asked(LIST).at(-1)).get('assetId')).toBe(BOOSTER.id));
});

test('the button of the further filters says how many of them are set', async () => {
  await openApp(`/work-orders?team=${NIGHT.id}&dueFrom=2027-01-04&priority=High`, work());
  expect(await screen.findByRole('button', { name: 'More filters (2)' })).toHaveAttribute('aria-expanded', 'false');
});

test('each figure above the list opens the work that it has counted, at the same site and in the same view', async () => {
  const server = work({ [SUMMARY_OF_WORK]: () => SUMMARY });
  await openApp(`/work-orders?site=${SITE.id}&type=${INSPECTION.id}&measure=Overdue&priority=High&view=board`, server);
  const figures = within(await screen.findByRole('group', { name: 'The work in figures' }));
  const address = (measure: string) => `/work-orders?measure=${measure}&type=${INSPECTION.id}&site=${SITE.id}&view=board`;
  const links = figures.getAllByRole('link');
  expect(links.map((link) => link.getAttribute('href'))).toEqual(
    ['Open', 'Overdue', 'DueToday', 'Unassigned', 'WaitingForApproval'].map(address),
  );
  expect(figures.getByText('1,240')).toBeInTheDocument();
  expect(links.filter((link) => link.getAttribute('aria-current') === 'true')).toEqual([links[1]]);
  expect(Object.fromEntries(new URLSearchParams(server.asked(SUMMARY_OF_WORK)[0]))).toEqual({ facilityId: SITE.id, workTypeId: INSPECTION.id });
});

test('whoever decides about no work sees no figure for it, and the list works without the figures', async () => {
  const first = await openApp('/work-orders', work({ [SUMMARY_OF_WORK]: () => ({ ...SUMMARY, waitingForApproval: null }) }));
  const figures = within(await screen.findByRole('group', { name: 'The work in figures' }));
  expect(figures.getAllByRole('link')).toHaveLength(4);
  first.unmount();
  await openApp('/work-orders', work({ [SUMMARY_OF_WORK]: () => problem(500, 'server.error') }));
  await rowOf(PUMP_CHECK.title);
});

test('on a narrow screen the filters stand behind one button that counts them', async () => {
  const wide = window.matchMedia('print');
  vi.spyOn(window, 'matchMedia').mockImplementation((media) => ({ ...wide, media, matches: media === '(max-width: 40rem)' }));
  const { user } = await openApp(`/work-orders?priority=High&site=${SITE.id}&search=pump&page=2`, work());
  const button = await screen.findByRole('button', { name: 'Filters (2)' });
  expect(screen.getByRole('searchbox', { name: /^Search/ })).toHaveValue('pump');
  expect(screen.queryByRole('button', { name: /^Priority/ })).not.toBeInTheDocument();
  await user.click(button);
  expect(await screen.findByRole('button', { name: /^Priority/ })).toBeInTheDocument();
  expect(screen.getByRole('button', { name: 'More filters' })).toBeInTheDocument();
});

test('work without a person is a choice of its own', async () => {
  const server = work();
  await openApp('/work-orders?show=Unassigned', server);
  await rowOf(PUMP_CHECK.title);
  const asked = new URLSearchParams(server.asked(LIST)[0]);
  expect(asked.get('unassigned')).toBe('true');
  expect(asked.has('group')).toBe(false);
});

test('an empty list of the own requests leads to the portal, and another empty list does not', async () => {
  const me = account({
    permissions: (['ViewWorkOrders', 'CreateRequests'] as const).map((permission) => ({ permission, facilityIds: [SITE.id] })),
  });
  const server = () => work({ 'GET /me': me, [LIST]: () => ({ items: [], total: 0 }) });

  const own = await openApp('/work-orders?show=MyRequests', server());
  await screen.findByRole('heading', { name: 'No work order matches this selection.' });
  const main = screen.getByRole('main');
  expect(within(main).getByRole('link', { name: 'My requests' })).toHaveAttribute('href', '/portal/requests');
  own.unmount();

  await openApp('/work-orders?show=MyTeams', server());
  await screen.findByRole('heading', { name: 'No work order matches this selection.' });
  const other = screen.getByRole('main');
  expect(within(other).queryByRole('link', { name: 'My requests' })).not.toBeInTheDocument();
});

test('a filter that the address invents is left out', async () => {
  const server = work();
  await openApp('/work-orders?site=main&team=7&type=pump&show=Everybody&status=PendingApproval&dueFrom=2027-02-31&measure=Everything&today=no&from=2027-02-31', server);
  await rowOf(PUMP_CHECK.title);
  expect([...new URLSearchParams(server.asked(LIST)[0]).keys()].sort()).toEqual(['page', 'pageSize']);
});

test('the filters of a figure go to the server, are shown and can be taken away one by one', async () => {
  const server = work();
  const { address, user } = await openApp(`/work-orders?measure=Overdue&type=${INSPECTION.id}&from=2027-01-04&to=2027-01-05&page=2`, server);
  const filters = within(await screen.findByRole('group', { name: 'Also filtered by' }));
  expect(await filters.findByText('Inspection')).toBeInTheDocument();
  expect(filters.getByText('Jan 4, 2027 to Jan 5, 2027')).toBeInTheDocument();
  expect(Object.fromEntries(new URLSearchParams(server.asked(LIST)[0]))).toMatchObject({
    measure: 'Overdue', workTypeId: INSPECTION.id, from: '2027-01-04', to: '2027-01-05', page: '2',
  });

  await user.click(filters.getByRole('button', { name: /Overdue/ }));
  await waitFor(() => expect(address()).toBe(`/work-orders?type=${INSPECTION.id}&from=2027-01-04&to=2027-01-05`));
  await user.click(filters.getByRole('button', { name: /Jan 4/ }));
  await waitFor(() => expect(address()).toBe(`/work-orders?type=${INSPECTION.id}`));
  await user.click(filters.getByRole('button', { name: /Inspection/ }));
  await waitFor(() => expect(address()).toBe('/work-orders'));
  expect(screen.queryByRole('group', { name: 'Also filtered by' })).not.toBeInTheDocument();
  expect([...new URLSearchParams(server.asked(LIST).at(-1)).keys()].sort()).toEqual(['page', 'pageSize']);
});

test('today goes to the server as today, because each site has its own', async () => {
  const server = work();
  await openApp('/work-orders?measure=DueToday&today=true', server);
  await rowOf(PUMP_CHECK.title);
  const asked = new URLSearchParams(server.asked(LIST)[0]);
  expect([asked.get('measure'), asked.get('today'), asked.has('from')]).toEqual(['DueToday', 'true', false]);
  expect(server.asked(`GET ${ORG}/work-types`)).toEqual([]);
});

test('the list shows who has the work and when it is due at the site', async () => {
  await openApp('/work-orders', work());
  const row = await rowOf(PUMP_CHECK.title);
  expect(row.getByText('Night shift')).toBeInTheDocument();
  expect(row.getByText(/12:30\sAM/)).toBeInTheDocument();
  expect(row.getByRole('link', { name: PUMP_CHECK.title })).toHaveAttribute('href', `/work-orders/${PUMP_CHECK.id}`);
});

test('whoever only does the work gets no button for new work and no filter for teams', async () => {
  const server = work({ 'GET /me': may(TECHNICIAN) });
  const { user } = await openApp('/work-orders', server);
  await rowOf(PUMP_CHECK.title);
  await user.click(screen.getByRole('button', { name: 'More filters' }));
  expect(await screen.findByRole('combobox', { name: /^Work type/ })).toBeInTheDocument();
  expect(screen.queryByRole('link', { name: 'New work order' })).not.toBeInTheDocument();
  expect(screen.queryByRole('combobox', { name: /^Team/ })).not.toBeInTheDocument();
  expect(server.asked(`GET ${ORG}/teams`)).toEqual([]);
});

test('new work needs a site, a subject, a description and a type', async () => {
  const server = work();
  const { user } = await openApp('/work-orders/new', server);
  await user.click(await screen.findByRole('button', { name: 'Create the work order' }));
  const needed = [
    screen.getByRole('button', { name: /^Site/ }), screen.getByRole('textbox', { name: /^Subject/ }),
    screen.getByRole('textbox', { name: /^Description/ }), screen.getByRole('combobox', { name: /^Work type/ }),
  ];
  await waitFor(() => needed.forEach((field) => expect(field).toHaveAccessibleDescription(/Fill in this field\./)));
  expect(screen.getByRole('combobox', { name: /^Category/ })).not.toHaveAccessibleDescription(/Fill in this field\./);
  expect(server.sent(CREATE)).toEqual([]);
});

test('new work goes to a team of the site', async () => {
  const server = work({ [CREATE]: () => ({ id: PUMP_CHECK.id, number: PUMP_CHECK.number, status: 'Open', version: 1 }) });
  const app = await openApp('/work-orders/new', server);
  await chooseSite(app, 'Main site');
  await fillIn(app);
  await chooseEntry(app.user, screen.getByRole('combobox', { name: /^Team/ }), NIGHT.name);
  await app.user.click(screen.getByRole('button', { name: 'Create the work order' }));
  await waitFor(() => expect(app.address()).toBe(`/work-orders/${PUMP_CHECK.id}`));
  expect(server.sent(CREATE)).toEqual([{
    facilityId: SITE.id, locationId: null, assetId: null, categoryId: null, workTypeId: INSPECTION.id, priority: 'None', title: 'Clean the filter',
    description: 'The one behind the door.', dueAt: null, estimateMinutes: null, remindAt: null, assignment: { assigneeId: null, teamId: NIGHT.id, departmentId: null },
  }]);
  expect(new URLSearchParams(server.asked(`GET ${ORG}/teams`)[0]).get('facilityId')).toBe(SITE.id);
});

test('another site forgets the asset and the team of the site before', async () => {
  const server = work({ [CREATE]: () => problem(409, 'work_order.number_taken') });
  const app = await openApp(`/work-orders/new?asset=${BOOSTER.id}`, server);
  expect(await screen.findByRole('button', { name: /P-1/ })).toBeInTheDocument();
  await chooseEntry(app.user, screen.getByRole('combobox', { name: /^Team/ }), NIGHT.name);
  await chooseSite(app, OTHER_SITE.name);
  expect(screen.getByText(/^Not taken over: /)).toBeInTheDocument();
  await fillIn(app);
  await app.user.click(screen.getByRole('button', { name: 'Create the work order' }));
  await waitFor(() => expect(server.sent(CREATE)).toHaveLength(1));
  expect(server.sent(CREATE)[0]).toMatchObject({
    facilityId: OTHER_SITE.id, assetId: null, locationId: null, assignment: { teamId: null },
  });
});

test.each([
  ['a building', BUILDING.id, BUILDING.id],
  ['a site', SITE.id, null],
])('the address of a place fills the form (%s)', async (_, place, locationId) => {
  const server = work({ [CREATE]: () => problem(409, 'work_order.number_taken') });
  const app = await openApp(`/work-orders/new?location=${place}`, server);
  expect(await screen.findByRole('button', { name: /^Site/ })).toHaveTextContent('Main site');
  await fillIn(app);
  await app.user.click(screen.getByRole('button', { name: 'Create the work order' }));
  await waitFor(() => expect(server.sent(CREATE)).toHaveLength(1));
  expect(server.sent(CREATE)[0]).toMatchObject({ facilityId: SITE.id, locationId, assetId: null });
});

test.each([
  ['an inactive place', ROOM.id, null],
  ['a place in the site of somebody else', OTHER_SITE.id, [SITE.id]],
])('%s takes no new work, and the form says so', async (_, place, sites) => {
  await openApp(`/work-orders/new?location=${place}`, work({ 'GET /me': may(PLANNER, sites) }));
  expect(await screen.findByText(/^Nothing new can be recorded at this place/)).toBeInTheDocument();
  expect(screen.getByRole('button', { name: /^Site/ })).toHaveTextContent('Choose');
});

test('only sites where the person plans work are offered', async () => {
  const { user } = await openApp('/work-orders/new', work({ 'GET /me': may(PLANNER, [SITE.id]) }));
  await user.click(await screen.findByRole('button', { name: /^Site/ }));
  expect(await screen.findByRole('option', { name: 'Main site', hidden: true })).toBeInTheDocument();
  expect(screen.queryByRole('option', { name: 'West site', hidden: true })).not.toBeInTheDocument();
});

test('a change sends the version and leaves an untouched due date as it was', async () => {
  const change = `PUT ${ONE}`;
  const server = work({ [change]: () => ({ id: PUMP_CHECK.id, number: PUMP_CHECK.number, status: 'Open', version: 5 }) });
  const app = await openApp(`/work-orders/${PUMP_CHECK.id}/edit`, server);
  const subject = await screen.findByRole('textbox', { name: /^Subject/ });
  await app.user.clear(subject);
  await app.user.type(subject, 'Check both pumps');
  await app.user.click(screen.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(app.address()).toBe(`/work-orders/${PUMP_CHECK.id}`));
  expect(server.sent(change)).toEqual([{
    version: 4, locationId: BUILDING.id, assetId: BOOSTER.id, categoryId: null, workTypeId: INSPECTION.id, priority: 'High', title: 'Check both pumps',
    description: PUMP_CHECK.description, dueAt: '2027-01-04T21:30:15Z', estimateMinutes: 45, remindAt: null,
  }]);
});

test('a reminder counts at the site, and an untouched one stays as it was', async () => {
  const change = `PUT ${ONE}`;
  const remindAt = '2027-01-04T06:00:15Z';
  const server = work({
    [`GET ${ONE}`]: () => ({ ...PUMP_CHECK, remindAt }),
    [change]: () => ({ id: PUMP_CHECK.id, number: PUMP_CHECK.number, status: 'Open', version: 5 }),
  });
  const app = await openApp(`/work-orders/${PUMP_CHECK.id}/edit`, server);
  const time = await screen.findByDisplayValue(/9:00/);
  await app.user.click(screen.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(server.sent(change)).toHaveLength(1));
  expect(server.sent(change)[0]).toMatchObject({ remindAt });
  expect(time).toHaveAccessibleName(/Reminder/);
});

test('a new reminder is sent as a time at the site', async () => {
  const change = `PUT ${ONE}`;
  const server = work({
    [`GET ${ONE}`]: () => ({ ...PUMP_CHECK, remindAt: '2027-01-04T06:00:15Z' }),
    [change]: () => ({ id: PUMP_CHECK.id, number: PUMP_CHECK.number, status: 'Open', version: 5 }),
  });
  const app = await openApp(`/work-orders/${PUMP_CHECK.id}/edit`, server);
  const time = await screen.findByDisplayValue(/9:00/);
  await app.user.clear(time);
  await app.user.type(time, '10:15 AM');
  await app.user.tab();
  await app.user.click(screen.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(server.sent(change)).toHaveLength(1));
  expect(Date.parse((server.sent(change)[0] as { remindAt: string }).remindAt)).toBe(Date.parse('2027-01-04T07:15:00Z'));
});

test('a new due date counts at the site', async () => {
  const change = `PUT ${ONE}`;
  const server = work({ [change]: () => ({ id: PUMP_CHECK.id, number: PUMP_CHECK.number, status: 'Open', version: 5 }) });
  const app = await openApp(`/work-orders/${PUMP_CHECK.id}/edit`, server);
  const time = await screen.findByDisplayValue(/12:30/);
  await app.user.clear(time);
  await app.user.type(time, '8:15 AM');
  await app.user.tab();
  await app.user.click(screen.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(server.sent(change)).toHaveLength(1));
  expect(Date.parse((server.sent(change)[0] as { dueAt: string }).dueAt)).toBe(Date.parse('2027-01-05T05:15:00Z'));
});

test.each([
  ['due date', /12:30/],
  ['reminder', /9:00/],
] as const)('a work order is not saved while the time of its %s cannot be read', async (_, shown) => {
  const change = `PUT ${ONE}`;
  const server = work({ [`GET ${ONE}`]: () => ({ ...PUMP_CHECK, remindAt: '2027-01-04T06:00:15Z' }) });
  const app = await openApp(`/work-orders/${PUMP_CHECK.id}/edit`, server);
  await enterNoTime(app.user, await screen.findByDisplayValue(shown));
  await app.user.click(screen.getByRole('button', { name: 'Save' }));
  await expectUnreadRefused();
  expect(server.sent(change)).toEqual([]);
});

test.each([
  ['a due date', 'dueAt'],
  ['a reminder', 'remindAt'],
] as const)('%s at which the clocks change is refused at the field', async (_, field) => {
  const change = `PUT ${ONE}`;
  const timeZone = 'Europe/Berlin';
  const server = work({
    [`GET ${ONE}`]: () => ({ ...PUMP_CHECK, timeZone, dueAt: null, [field]: '2027-10-31T08:30:00Z' }),
    [`GET ${ORG}/locations/tree`]: () => TREE.map((item) => ({ ...item, timeZone })),
  });
  const app = await openApp(`/work-orders/${PUMP_CHECK.id}/edit`, server);
  const time = await screen.findByDisplayValue(/9:30/);
  await app.user.clear(time);
  await app.user.type(time, '2:30 AM');
  await app.user.tab();
  await app.user.click(screen.getByRole('button', { name: 'Save' }));
  expect(await screen.findByText(/^The clocks change at this time/)).toBeInTheDocument();
  expect(server.sent(change)).toEqual([]);
});

test('an estimate that is no whole number is not sent', async () => {
  const server = work();
  const app = await openApp(`/work-orders/${PUMP_CHECK.id}/edit`, server);
  const estimate = await screen.findByDisplayValue('45');
  await app.user.clear(estimate);
  await app.user.type(estimate, '4.5');
  await app.user.click(screen.getByRole('button', { name: 'Save' }));
  await expectAlert('Check the marked fields.');
  expect(server.sent(`PUT ${ONE}`)).toEqual([]);
});

test('an estimate out of range goes to the server as typed, and its answer stands at the field', async () => {
  const change = `PUT ${ONE}`;
  const server = work({ [change]: () => problem(400, 'validation.failed', { errors: { estimateMinutes: ['work_order.estimate_range'] } }) });
  const app = await openApp(`/work-orders/${PUMP_CHECK.id}/edit`, server);
  const estimate = await screen.findByDisplayValue('45');
  await app.user.clear(estimate);
  await app.user.type(estimate, '20000');
  await app.user.click(screen.getByRole('button', { name: 'Save' }));
  expect(await screen.findByText('Enter 1 to 10,080 minutes.')).toBeInTheDocument();
  expect(server.sent(change)[0]).toMatchObject({ estimateMinutes: 20_000 });
});

test('due date and estimate can be taken away', async () => {
  const change = `PUT ${ONE}`;
  const server = work({ [change]: () => ({ id: PUMP_CHECK.id, number: PUMP_CHECK.number, status: 'Open', version: 5 }) });
  const app = await openApp(`/work-orders/${PUMP_CHECK.id}/edit`, server);
  await app.user.clear(await screen.findByDisplayValue('45'));
  await app.user.click(screen.getByRole('button', { name: /^Clear Due/ }));
  await app.user.click(screen.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(server.sent(change)).toHaveLength(1));
  expect(server.sent(change)[0]).toMatchObject({ dueAt: null, estimateMinutes: null });
});

test('a conflict offers the newest state', async () => {
  let title = PUMP_CHECK.title;
  const server = work({
    [`GET ${ONE}`]: () => ({ ...PUMP_CHECK, title }),
    [`PUT ${ONE}`]: () => {
      title = 'Changed by somebody else';
      return problem(409, 'version.conflict');
    },
  });
  const app = await openApp(`/work-orders/${PUMP_CHECK.id}/edit`, server);
  await app.user.type(await screen.findByRole('textbox', { name: /^Subject/ }), ' now');
  await app.user.click(screen.getByRole('button', { name: 'Save' }));
  await app.user.click(await screen.findByRole('button', { name: 'Load the current version' }));
  const question = within(await screen.findByRole('alertdialog'));
  expect(screen.getByDisplayValue(`${PUMP_CHECK.title} now`)).toBeInTheDocument();
  await app.user.click(question.getByRole('button', { name: 'Load the current version' }));
  await waitFor(() => expect(screen.getByDisplayValue('Changed by somebody else')).toBeInTheDocument());
});

test('what was typed stays when the work ends meanwhile, and nothing can be saved any more', async () => {
  let canEdit = true;
  const server = work({
    [`GET ${ONE}`]: () => ({ ...PUMP_CHECK, canEdit }),
    [`PUT ${ONE}`]: () => {
      canEdit = false;
      return problem(409, 'version.conflict');
    },
  });
  const app = await openApp(`/work-orders/${PUMP_CHECK.id}/edit`, server);
  await app.user.type(await screen.findByRole('textbox', { name: /^Subject/ }), ' now');
  await app.user.click(screen.getByRole('button', { name: 'Save' }));
  await expectAlert('Someone else has changed this in the meantime.');
  // The window comes back into view, so the page reads the work again.
  window.dispatchEvent(new Event('visibilitychange'));
  expect(await screen.findByText(/it cannot be changed here/)).toBeInTheDocument();
  expect(screen.getByDisplayValue(`${PUMP_CHECK.title} now`)).toBeInTheDocument();
  expect(screen.getByRole('button', { name: 'Save' })).toHaveAttribute('aria-disabled', 'true');
});

test('work that has ended cannot be changed by its address', async () => {
  await openApp(`/work-orders/${PUMP_CHECK.id}/edit`, work({ [`GET ${ONE}`]: () => ({ ...PUMP_CHECK, canEdit: false }) }));
  expect(await screen.findByText(/it cannot be changed here/)).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Save' })).not.toBeInTheDocument();
});

test('the page shows the work and its history', async () => {
  await openApp(`/work-orders/${PUMP_CHECK.id}`, work());
  expect(await screen.findByRole('heading', { name: PUMP_CHECK.title })).toBeInTheDocument();
  expect(screen.getByText(/12:30\sAM \(Europe\/Istanbul\)/)).toBeInTheDocument();
  expect(screen.getByRole('link', { name: /P-1/ })).toHaveAttribute('href', `/assets/${BOOSTER.id}`);
  const history = within(await screen.findByRole('table', { name: 'History' }));
  expect(history.getByText('Work order changed')).toBeInTheDocument();
  expect(history.getByText('Work order entered')).toBeInTheDocument();
});

test('work that a guest asked for names a guest in place of a person', async () => {
  const asked = { ...PUMP_CHECK, isGuest: true, requesterName: null };
  await openApp(`/work-orders/${PUMP_CHECK.id}`, work({
    [`GET ${ONE}`]: () => asked,
    [`GET ${ONE}/history`]: () => ({
      items: [
        { id: 'approved', action: 'request.approved', actorName: 'Bora Kaya', occurredAt: '2026-12-24T10:00:00Z', fromName: null, toName: null },
        { id: 'created', action: 'request.created', actorName: null, occurredAt: '2026-12-24T09:00:00Z', fromName: null, toName: null },
      ],
      total: 2,
    }),
  }));
  const history = within(await screen.findByRole('table', { name: 'History' }));
  expect(history.getAllByText('A guest without an account')).toHaveLength(1);
  // The other place is the one of the requester.
  expect(screen.getAllByText('A guest without an account')).toHaveLength(2);
});

test('ended work shows its reason and offers no action', async () => {
  const path = `${ORG}/work-orders/${DRIP.id}`;
  await openApp(`/work-orders/${DRIP.id}`, work({
    ...sideRoutes(path), [`GET ${path}`]: () => DRIP, [`GET ${path}/history`]: () => ({ items: [], total: 0 }),
    [`GET ${path}/time-entries`]: () => ({ items: [], total: 0 }), [`GET ${path}/files`]: () => ({ items: [], total: 0 }), [`GET ${ORG}/files/${DRIP.files[0]?.id}`]: () => ({}),
  }));
  expect(await screen.findByText('The pipe was replaced.')).toBeInTheDocument();
  expect(screen.getByText('We come today.')).toBeInTheDocument();
  expect(screen.queryByRole('link', { name: 'Edit' })).not.toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Cancel the work order' })).not.toBeInTheDocument();
});

test('a cancellation needs a reason', async () => {
  const cancel = `POST ${ONE}/cancel`;
  const server = work({ [cancel]: () => ({ id: PUMP_CHECK.id, number: PUMP_CHECK.number, status: 'Cancelled', version: 5 }) });
  const { user } = await openApp(`/work-orders/${PUMP_CHECK.id}`, server);
  await user.click(await screen.findByRole('button', { name: 'Cancel the work order' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Cancel the work order' }));
  // "Cancel" beside "Cancel the work order" could be taken for the same.
  expect(dialog.getByRole('button', { name: 'Do not cancel' })).toBeInTheDocument();
  expect(dialog.queryByRole('button', { name: 'Cancel' })).not.toBeInTheDocument();
  await user.click(dialog.getByRole('button', { name: 'Cancel the work order' }));
  expect(await dialog.findByText('Fill in this field.')).toBeInTheDocument();
  expect(server.sent(cancel)).toEqual([]);
  await user.type(dialog.getByRole('textbox', { name: /^Reason/ }), ' Not needed any more ');
  await user.click(dialog.getByRole('button', { name: 'Cancel the work order' }));
  await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
  expect(server.sent(cancel)).toEqual([{ version: 4, reason: 'Not needed any more' }]);
});

test('a planner gives the work to a technician of the site', async () => {
  const server = work({ [`PUT ${ONE}/assignment`]: () => ({ ...PUMP_CHECK, assignee: ECE, status: 'Assigned', version: 5 }) });
  const { user } = await openApp(`/work-orders/${PUMP_CHECK.id}`, server);
  await user.click(await screen.findByRole('button', { name: 'Assign the work' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Assign the work' }));
  await chooseEntry(user, dialog.getByRole('combobox', { name: /^Person/ }), ECE.name);
  await user.click(dialog.getByRole('button', { name: 'Assign the work' }));
  await waitFor(() => expect(server.sent(`PUT ${ONE}/assignment`)).toEqual([
    { version: 4, assigneeId: ECE.id, teamId: NIGHT.id, departmentId: null },
  ]));
  expect(new URLSearchParams(server.asked(`GET ${ORG}/work-orders/assignees`)[0]).get('facilityId')).toBe(SITE.id);
  await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
});

test('the history names the person before and after', async () => {
  await openApp(`/work-orders/${PUMP_CHECK.id}`, work());
  const history = within(await screen.findByRole('table', { name: 'History' }));
  expect(history.getByText('Work assigned')).toBeInTheDocument();
  expect(history.getByText('From Can Demir to Ece Arslan')).toBeInTheDocument();
});

test('a planner sees that the person can no longer do the work', async () => {
  await openApp(`/work-orders/${PUMP_CHECK.id}`, work({ [`GET ${ONE}`]: () => ({ ...PUMP_CHECK, assignee: { ...CAN, isActive: false } }) }));
  expect(await screen.findByText('Can Demir (no longer a technician here)')).toBeInTheDocument();
});

test('a technician takes work out of the queue', async () => {
  let taken = false;
  const own = { ...PUMP_CHECK, canEdit: false, canCancel: false, canAssign: false, canClaim: true };
  const server = work({
    'GET /me': may(TECHNICIAN),
    [`GET ${ONE}`]: () => (taken ? { ...own, canClaim: false, assignee: CAN, status: 'Assigned', version: 5 } : own),
    [`POST ${ONE}/claim`]: () => {
      taken = true;
      return own;
    },
  });
  const { user } = await openApp(`/work-orders/${PUMP_CHECK.id}`, server);
  await user.click(await screen.findByRole('button', { name: 'Take this work' }));
  expect(await screen.findByText(CAN.name, { selector: 'dd' })).toBeInTheDocument();
  expect(server.sent(`POST ${ONE}/claim`)).toEqual([{ version: 4 }]);
  expect(screen.queryByRole('button', { name: 'Take this work' })).not.toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Assign the work' })).not.toBeInTheDocument();
});

test('whoever comes second learns that the work is taken', async () => {
  let taken = false;
  const server = work({
    'GET /me': may(TECHNICIAN),
    [`GET ${ONE}`]: () => (taken ? problem(404, 'not_found') : { ...PUMP_CHECK, canClaim: true }),
    [`POST ${ONE}/claim`]: () => {
      taken = true;
      return problem(409, 'work_order.wrong_status');
    },
  });
  const { user } = await openApp(`/work-orders/${PUMP_CHECK.id}`, server);
  await user.click(await screen.findByRole('button', { name: 'Take this work' }));
  await expectAlert('This work is no longer waiting in the queue.');
  expect(screen.queryByRole('button', { name: 'Take this work' })).not.toBeInTheDocument();
});

const BULK_ASSIGN = `POST ${ORG}/work-orders/bulk/assign`;
const BULK_CANCEL = `POST ${ORG}/work-orders/bulk/cancel`;
const DOOR = { ...PUMP_CHECK, id: 'door', number: '2026-00030', title: 'Repair the door', version: 2 };
const both = () => ({ items: [workItem(PUMP_CHECK), workItem(DOOR)], total: 2 });

const choose = async ({ user }: App, name: string) => user.click(await screen.findByRole('checkbox', { name: `Select ${name}` }));

test('several records go to one technician, and the refused one stays chosen with its reason', async () => {
  const server = work({
    [LIST]: both,
    [BULK_ASSIGN]: () => [
      { id: PUMP_CHECK.id, isDone: true, code: null },
      { id: DOOR.id, isDone: false, code: 'version.conflict' },
    ],
  });
  const app = await openApp('/work-orders', server);
  await choose(app, PUMP_CHECK.title);
  await choose(app, DOOR.title);
  await app.user.click(screen.getByRole('button', { name: 'Assign the work' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Assign the work' }));
  expect(dialog.getByText('2 records chosen')).toBeInTheDocument();
  await chooseEntry(app.user, dialog.getByRole('combobox', { name: /^Person/ }), ECE.name);
  await app.user.click(dialog.getByRole('button', { name: 'Assign the work' }));

  const refused = await screen.findByRole('list', { name: '1 record was not changed.' });
  expect(within(refused).getByText(DOOR.title)).toBeInTheDocument();
  expect(within(refused).getByText('Someone else has changed this in the meantime.')).toBeInTheDocument();
  expect(screen.getByText('1 record was changed.')).toBeInTheDocument();
  expect(server.sent(BULK_ASSIGN)).toEqual([{
    items: [{ id: PUMP_CHECK.id, version: PUMP_CHECK.version }, { id: DOOR.id, version: 2 }],
    assigneeId: ECE.id, teamId: null, departmentId: null,
  }]);
  await waitFor(() => expect(screen.queryByRole('dialog', { name: 'Assign the work' })).toBeNull());
  expect(screen.getByRole('checkbox', { name: `Select ${DOOR.title}` })).toBeChecked();
  expect(screen.getByRole('checkbox', { name: `Select ${PUMP_CHECK.title}` })).not.toBeChecked();
});

test('an empty choice takes the work away from nobody', async () => {
  const server = work({ [LIST]: both, [BULK_ASSIGN]: () => [{ id: DOOR.id, isDone: true, code: null }] });
  const app = await openApp('/work-orders', server);
  await choose(app, DOOR.title);
  await app.user.click(screen.getByRole('button', { name: 'Assign the work' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Assign the work' }));
  await app.user.click(dialog.getByRole('button', { name: 'Assign the work' }));
  expect(await dialog.findByText('Fill in this field.')).toBeInTheDocument();
  expect(server.sent(BULK_ASSIGN)).toEqual([]);

  await app.user.click(dialog.getByRole('button', { name: 'Remove the assignment' }));
  const question = within(await screen.findByRole('alertdialog'));
  expect(question.getByText(/^Person, team and department are removed from 1 record\./)).toBeInTheDocument();
  await app.user.click(question.getByRole('button', { name: 'Remove the assignment' }));
  await waitFor(() => expect(server.sent(BULK_ASSIGN)).toEqual([
    { items: [{ id: DOOR.id, version: 2 }], assigneeId: null, teamId: null, departmentId: null },
  ]));
  await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
});

test('several records are cancelled for one reason', async () => {
  const server = work({ [LIST]: both, [BULK_CANCEL]: () => [{ id: DOOR.id, isDone: true, code: null }] });
  const app = await openApp('/work-orders', server);
  await choose(app, DOOR.title);
  await app.user.click(screen.getByRole('button', { name: 'Cancel the work order' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Cancel the work order' }));
  await app.user.click(dialog.getByRole('button', { name: 'Cancel the work order' }));
  expect(server.sent(BULK_CANCEL)).toEqual([]);
  await app.user.type(dialog.getByRole('textbox', { name: /^Reason/ }), ' Sold ');
  await app.user.click(dialog.getByRole('button', { name: 'Cancel the work order' }));
  await waitFor(() => expect(server.sent(BULK_CANCEL)).toEqual([{ items: [{ id: DOOR.id, version: 2 }], reason: 'Sold' }]));
  expect(await screen.findByText('1 record was changed.')).toBeInTheDocument();
});

test('work of two sites is not given to one person together', async () => {
  const server = work({ [LIST]: () => ({ items: [workItem(PUMP_CHECK), workItem({ ...DOOR, facilityId: OTHER_SITE.id })], total: 2 }) });
  const app = await openApp('/work-orders', server);
  await choose(app, PUMP_CHECK.title);
  await choose(app, DOOR.title);
  expect(screen.queryByRole('button', { name: 'Assign the work' })).toBeNull();
  expect(screen.getByText('Choose work of one site to assign it.')).toBeInTheDocument();
  expect(screen.getByRole('button', { name: 'Cancel the work order' })).toBeInTheDocument();
});

test('only work that the person plans can be chosen', async () => {
  const server = work({
    'GET /me': account({ permissions: [
      { permission: 'ViewWorkOrders', facilityIds: null },
      { permission: 'ManageWorkOrders', facilityIds: [SITE.id] },
    ] }),
    [LIST]: () => ({ items: [workItem(PUMP_CHECK), workItem({ ...DOOR, facilityId: OTHER_SITE.id })], total: 2 }),
  });
  await openApp('/work-orders', server);
  expect(await screen.findByRole('checkbox', { name: `Select ${PUMP_CHECK.title}` })).toBeInTheDocument();
  expect(screen.queryByRole('checkbox', { name: `Select ${DOOR.title}` })).toBeNull();
});

test('a technician has nothing to choose in the list', async () => {
  await openApp('/work-orders', work({ 'GET /me': may(TECHNICIAN) }));
  await rowOf(PUMP_CHECK.title);
  expect(screen.queryByRole('checkbox')).toBeNull();
});

const FINISHED = { ...PUMP_CHECK, status: 'PendingReview', solution: 'Pressure is right.', submittedAt: '2026-12-24T12:00:00Z', canReview: true } as const;

test('a reviewer sees the time and the summary, and closes the work', async () => {
  const close = `POST ${ONE}/close`;
  const server = work({
    [`GET ${ONE}`]: () => FINISHED,
    [`GET ${ONE}/time-entries`]: () => ({ items: [MEASURED], total: 1 }),
    [close]: () => ({ ...FINISHED, status: 'Closed', version: 5 }),
  });
  const { user } = await openApp(`/work-orders/${PUMP_CHECK.id}`, server);
  expect(await screen.findByText('Pressure is right.')).toBeInTheDocument();
  expect(await screen.findByText('25 minutes in total')).toBeInTheDocument();
  await user.click(screen.getByRole('button', { name: 'Close the work' }));
  expect(await screen.findByText('Your changes are saved.')).toBeInTheDocument();
  expect(server.sent(close)).toEqual([{ version: 4 }]);
});

test.each([
  ['PendingReview', 'Return the work', 'return'],
  ['Closed', 'Reopen the work', 'reopen'],
] as const)('%s work goes back only with a reason', async (status, name, step) => {
  const route = `POST ${ONE}/${step}`;
  const server = work({ [`GET ${ONE}`]: () => ({ ...FINISHED, status }), [route]: () => ({ ...FINISHED, status: 'InProgress', version: 5 }) });
  const { user } = await openApp(`/work-orders/${PUMP_CHECK.id}`, server);
  await user.click(await screen.findByRole('button', { name }));
  const dialog = within(await screen.findByRole('dialog', { name }));
  await user.click(dialog.getByRole('button', { name }));
  const reason = dialog.getByRole('textbox', { name: /^Reason/ });
  await waitFor(() => expect(reason).toHaveAccessibleDescription(/Fill in this field\./));
  expect(server.sent(route)).toEqual([]);
  await user.type(reason, 'The photo is missing.');
  await user.click(dialog.getByRole('button', { name }));
  await waitFor(() => expect(server.sent(route)).toEqual([{ version: 4, reason: 'The photo is missing.' }]));
  await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
});

test.each([
  ['PendingReview', 'Return the work', 'return'],
  ['Closed', 'Reopen the work', 'reopen'],
] as const)('%s work without an answer goes back with the same key', async (status, name, step) => {
  const route = `POST ${ONE}/${step}`;
  let current: object = { ...FINISHED, status };
  const server = work({
    [`GET ${ONE}`]: () => current,
    [route]: () => {
      throw new TypeError('The connection is lost');
    },
  });
  const { user } = await openApp(`/work-orders/${PUMP_CHECK.id}`, server);
  await user.click(await screen.findByRole('button', { name }));
  const dialog = within(await screen.findByRole('dialog', { name }));
  await user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'The pump leaks again.');
  await user.click(dialog.getByRole('button', { name }));
  await dialog.findByText(/^It is not certain that this was saved/);

  server.on({ [route]: () => {
    current = { ...FINISHED, status: 'InProgress', canReview: false, version: 5 };
    return current;
  } });
  await user.click(dialog.getByRole('button', { name }));
  await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
  const [first, second] = server.calls.filter((call) => call.route === route).map(({ headers }) => headers.get('Idempotency-Key'));
  expect(first).toMatch(/^[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}$/);
  expect(second).toBe(first);
  await waitFor(() => expect(screen.getByRole('heading', { level: 1 })).toHaveFocus());
});

test('whoever may not review gets no review button', async () => {
  await openApp(`/work-orders/${PUMP_CHECK.id}`, work({ [`GET ${ONE}`]: () => ({ ...FINISHED, canReview: false }) }));
  await screen.findByText('Pressure is right.');
  expect(screen.queryByRole('button', { name: /^(Close|Return|Reopen) the work$/ })).not.toBeInTheDocument();
});

test('new work says what the rules of its type ask for, and measures the place only when asked', async () => {
  const getCurrentPosition = vi.fn((found: PositionCallback) => found({ coords: DEVICE_PLACE, timestamp: Date.now() } as unknown as GeolocationPosition));
  Object.defineProperty(navigator, 'geolocation', { configurable: true, value: { getCurrentPosition } });
  const server = work({
    [`GET ${ORG}/field-rules/creation`]: () => [CREATE_READ, CREATE_NEAR],
    [CREATE]: ({ proof }: { proof?: CreationProof }) => (proof?.declared?.length
      ? { id: PUMP_CHECK.id, number: PUMP_CHECK.number, status: 'Open', version: 1 }
      : problem(422, 'field_rule.document_required', { errors: { [CREATE_READ.id]: ['field_rule.document_required'] } })),
  });
  const app = await openApp('/work-orders/new', server);
  await chooseSite(app, 'Main site');
  expect(server.asked(`GET ${ORG}/field-rules/creation`)).toEqual([]);
  await fillIn(app);
  // Only the chosen type is asked about.
  await waitFor(() => expect(server.asked(`GET ${ORG}/field-rules/creation`)).toEqual([`workTypeId=${INSPECTION.id}`]));
  const read = within(await screen.findByRole('group', { name: 'Document read' }));
  expect(read.getByText('House rules')).toBeInTheDocument();
  await app.user.click(screen.getByRole('button', { name: 'Create the work order' }));
  expect(await read.findByText('Read the document and confirm it first.')).toBeInTheDocument();
  // Nobody has pressed the button yet, so nothing was measured or sent.
  expect(getCurrentPosition).not.toHaveBeenCalled();
  expect(server.sent(CREATE)[0]).not.toHaveProperty('proof');
  await app.user.click(read.getByRole('checkbox', { name: 'I have read it' }));
  await app.user.click(screen.getByRole('button', { name: 'Measure my place' }));
  expect(await screen.findByText(/^Measured, accurate to about 20 m\./)).toBeInTheDocument();
  await app.user.click(screen.getByRole('button', { name: 'Create the work order' }));
  await waitFor(() => expect(app.address()).toBe(`/work-orders/${PUMP_CHECK.id}`));
  expect(server.sent(CREATE)[1]).toMatchObject({
    proof: { declared: [CREATE_READ.id], position: { latitude: DEVICE_PLACE.latitude, longitude: DEVICE_PLACE.longitude, accuracyMeters: 20 } },
  });
  Reflect.deleteProperty(navigator, 'geolocation');
});

test('a second try with a new measurement finds the work of the first one', async () => {
  const getCurrentPosition = vi.fn((found: PositionCallback) => found({
    coords: { ...DEVICE_PLACE, accuracy: getCurrentPosition.mock.calls.length * 10 }, timestamp: Date.now(),
  } as unknown as GeolocationPosition));
  Object.defineProperty(navigator, 'geolocation', { configurable: true, value: { getCurrentPosition } });
  let tries = 0;
  const server = work({
    [`GET ${ORG}/field-rules/creation`]: () => [CREATE_NEAR],
    [CREATE]: () => {
      tries += 1;
      if (tries === 1) {
        throw new TypeError('The connection is lost');
      }

      return problem(409, 'idempotency.replayed');
    },
  });
  const app = await openApp('/work-orders/new', server);
  await chooseSite(app, 'Main site');
  await fillIn(app);
  await app.user.click(await screen.findByRole('button', { name: 'Measure my place' }));
  await screen.findByText(/accurate to about 10 m\./);
  await app.user.click(screen.getByRole('button', { name: 'Create the work order' }));
  await waitFor(() => expect(server.sent(CREATE)).toHaveLength(1));
  await app.user.click(await screen.findByRole('button', { name: 'Measure again' }));
  await screen.findByText(/accurate to about 20 m\./);
  await app.user.click(screen.getByRole('button', { name: 'Create the work order' }));
  expect(await screen.findByText(/^This work order was already created\./)).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Create the work order' })).toBeNull();
  expect(server.sent(CREATE)).toMatchObject([{ proof: { position: { accuracyMeters: 10 } } }, { proof: { position: { accuracyMeters: 20 } } }]);
  const keys = server.calls.filter(({ route }) => route === CREATE).map(({ headers }) => headers.get('Idempotency-Key'));
  expect(keys).toEqual([expect.any(String), keys[0]]);
  Reflect.deleteProperty(navigator, 'geolocation');
});

test('a work order shows the answers of the form that the request was sent with', async () => {
  await openApp(`/work-orders/${PUMP_CHECK.id}`, work({ [`GET ${ONE}`]: () => ({ ...PUMP_CHECK, form: SENT_FORM }) }));
  expect(await screen.findByText('POS-17')).toBeInTheDocument();
  expect(screen.getByText('Device number')).toBeInTheDocument();
  expect(screen.getByText('No power')).toBeInTheDocument();
});

test('work that began with a recording shows the confirmed words apart from those of the machine', async () => {
  const text = 'The pump in the boiler room leaks.';
  await openApp(`/work-orders/${PUMP_CHECK.id}`, work({ [`GET ${ONE}/transcript`]: () => ({ ...HEARD, text }) }));
  expect(await screen.findByRole('heading', { name: 'Recording' })).toBeInTheDocument();
  expect(screen.getByRole('button', { name: 'Listen to leak.ogg' })).toBeInTheDocument();
  expect(screen.getByText('Confirmed by a person')).toBeInTheDocument();
  expect(screen.getByText(text)).toBeInTheDocument();
  expect(screen.getByText('Written by a machine')).toBeInTheDocument();
  expect(screen.getByText('The lamp in the boiler room leaks.')).toBeInTheDocument();
});
