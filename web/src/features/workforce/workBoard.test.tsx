// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { alertText, expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { SITE, TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { drag } from '../../../test/queries';
import { DASHBOARD } from '../../../test/reports';
import { NIGHT, OPERATIONS, TEAMS } from '../../../test/teams';
import { DISTRIBUTION, onWorkBoard, WAITING_SUPPORT, WORK_LIST } from '../../../test/workBoard';
import { WORK_TYPES } from '../../../test/workCatalog';
import { CAN, DRIP, ECE, JOB, PUMP_CHECK } from '../../../test/workOrders';
import { onWorkforce } from '../../../test/workforce';
import type { Permission } from '../../api/session';
import type { WorkOrderDetails } from '../workOrders/workOrders';

const ORG = `/orgs/${NORTH.id}`;
const PLANNER: Permission[] = ['ViewLocations', 'ViewTeams', 'ViewWorkOrders', 'ManageWorkOrders', 'ViewReports'];
const department = { id: OPERATIONS.id, name: OPERATIONS.name };
const own = (last: string, more: Partial<WorkOrderDetails>): WorkOrderDetails => ({
  ...PUMP_CHECK, id: `0199b3a0-0000-7000-8000-00000000${last}`, number: `2026-0${last}`, title: `Work ${last}`, department, ...more,
});
/** Work that somebody has and has not opened yet. */
const GIVEN = { ...JOB, status: 'Assigned' as const, team: { id: NIGHT.id, name: NIGHT.name }, department };
const ALL = [
  GIVEN, { ...PUMP_CHECK, department }, own('9101', { status: 'OnHold', assignee: CAN }), own('9102', { status: 'Closed', assignee: CAN }),
  own('9103', { status: 'Postponed', assignee: ECE }), own('9104', { status: 'PendingApproval' }), own('9105', { status: 'Rejected' }),
  own('9106', { status: 'InProgress', assignee: ECE, team: null, department: null }), DRIP,
];
const MOVE = `Move ${GIVEN.title}`;
const START = `POST ${ORG}/work-orders/${GIVEN.id}/start`;

const board = (all: () => WorkOrderDetails[] = () => ALL, more: Record<string, Handler | Reply> = {}) => (
  onWorkBoard(onWorkforce(new FakeApi({
    'GET /me': account({ permissions: PLANNER.map((permission) => ({ permission, facilityIds: null })) }),
    [`GET ${ORG}/locations/tree`]: () => TREE,
    [`GET ${ORG}/work-types`]: () => ({ items: WORK_TYPES, total: WORK_TYPES.length }),
    [`GET ${ORG}/teams`]: () => ({ items: TEAMS, total: TEAMS.length }),
    [`GET ${ORG}/departments`]: () => ({ items: [OPERATIONS], total: 1 }),
    [`GET ${ORG}/work-orders/assignees`]: () => ({ items: [CAN, ECE], total: 2 }),
  })), all).on(more)
);

const column = async (name: string) => within(await screen.findByRole('region', { name }));
const cardOf = async (title: string) => {
  const card = (await screen.findByRole('link', { name: title })).closest<HTMLElement>('[role="listitem"]');
  if (!card) {
    throw new Error(`No card for ${title}`);
  }

  return card;
};
const mover = async () => within(await screen.findByRole('dialog', { name: 'Move the work' }));
const stepsOf = (dialog: Awaited<ReturnType<typeof mover>>) => (
  dialog.queryAllByRole('button').map(({ textContent }) => textContent).filter((text) => text.includes(': ')).sort()
);

test('the states stand beside each other, and what fits in none of them has a counter that shows it', async () => {
  const server = board();
  const { address, user } = await openApp('/workforce', server);
  const names = ['New', 'Read', 'Started', 'Paused', 'Finished', 'Cancelled'];
  const shown = () => screen.getAllByRole('region').map((region) => region.getAttribute('aria-label')).filter((name) => names.includes(name ?? ''));
  expect(await (await column('Paused')).findByRole('link', { name: 'Work 9101' })).toBeInTheDocument();
  expect(shown()).toEqual(names);
  expect(await screen.findByText('7 pieces of work in this period')).toBeInTheDocument();
  expect(screen.queryByRole('link', { name: 'Work 9103' })).not.toBeInTheDocument();
  const counters = within(screen.getByRole('group', { name: 'Other states' }));
  for (const name of ['Postponed: 1', 'Waiting for a review: 0', 'Waiting for approval: 1', 'Rejected: 1']) {
    expect(counters.getByRole('button', { name })).toHaveAttribute('aria-pressed', 'false');
  }

  await user.click(counters.getByRole('button', { name: 'Postponed: 1' }));
  expect(await (await column('Postponed')).findByRole('link', { name: 'Work 9103' })).toBeInTheDocument();
  expect(address()).toContain('also=Postponed');
  // The page counts today until somebody chooses other days.
  expect(Object.fromEntries(new URLSearchParams(server.asked(DISTRIBUTION)[0]))).toEqual({ facilityId: SITE.id, today: 'true' });
});

test('nobody can move what waits for approval or was rejected', async () => {
  await openApp('/workforce?also=WaitingForApproval,Rejected', board());
  for (const [name, title] of [['Waiting for approval', 'Work 9104'], ['Rejected', 'Work 9105']] as const) {
    expect(await (await column(name)).findByRole('link', { name: title })).toBeInTheDocument();
    expect((await column(name)).queryByRole('button')).not.toBeInTheDocument();
  }
});

test('the people stand beside each other, first the work of nobody', async () => {
  const server = board();
  const { user } = await openApp('/workforce', server);
  await user.click(await screen.findByRole('radio', { name: 'By person' }));
  expect(await (await column('Without a person')).findByRole('link', { name: PUMP_CHECK.title })).toBeInTheDocument();
  expect(await (await column(CAN.name)).findByRole('link', { name: 'Work 9101' })).toBeInTheDocument();
  expect((await column(CAN.name)).getByRole('link', { name: 'Work 9102' })).toBeInTheDocument();
  const regions = screen.getAllByRole('region').map((region) => region.getAttribute('aria-label'));
  expect(regions.indexOf('Without a person')).toBeLessThan(regions.indexOf(CAN.name));
});

test('the card of a department, the list and the people count the same work for the same days and team', async () => {
  const days = 'from=2027-01-04&to=2027-01-05';
  const server = board(undefined, {
    [`GET ${ORG}/dashboard`]: () => DASHBOARD,
    [`GET ${ORG}/request-categories`]: () => ({ items: [], total: 0 }),
  });
  const app = await openApp(`/dashboard?site=${SITE.id}&team=${NIGHT.id}&${days}`, server);
  // Seven pieces of work belong to the team and the department. One of them waits for approval and one was rejected.
  const card = await screen.findByRole('link', { name: `${OPERATIONS.name}: 5` });
  const list = new URLSearchParams(card.getAttribute('href')?.split('?')[1]);
  expect(Object.fromEntries(list)).toEqual({ site: SITE.id, team: NIGHT.id, department: OPERATIONS.id, from: '2027-01-04', to: '2027-01-05' });

  await app.router.navigate(card.getAttribute('href') ?? '');
  // The first row holds the names of the columns.
  await waitFor(() => expect(screen.getAllByRole('row')).toHaveLength(1 + 5));

  await app.router.navigate(`/workforce?by=person&site=${SITE.id}&team=${NIGHT.id}&department=${OPERATIONS.id}&${days}`);
  expect(await screen.findByText('5 pieces of work in this period')).toBeInTheDocument();
  await column(CAN.name);
  const asked = server.asked(WORK_LIST).map((query) => Object.fromEntries(new URLSearchParams(query)));
  expect(asked.length).toBeGreaterThan(0);
  for (const query of [...asked, ...server.asked(DISTRIBUTION).slice(-1).map((text) => Object.fromEntries(new URLSearchParams(text)))]) {
    expect(query).toMatchObject({ facilityId: SITE.id, teamId: NIGHT.id, departmentId: OPERATIONS.id, from: '2027-01-04', to: '2027-01-05' });
  }
});

test('a card and its dialog show the own name of the state', async () => {
  const { user } = await openApp('/workforce', board(undefined, {
    'GET /me': account({
      permissions: PLANNER.map((permission) => ({ permission, facilityIds: null })),
      statusNames: [{ status: GIVEN.status, names: { en: 'Handed out' } }],
    }),
  }));
  expect(await cardOf(GIVEN.title)).toHaveTextContent('Handed out');
  await user.click(await screen.findByRole('button', { name: MOVE }));
  expect(await (await mover()).findByText('Handed out')).toBeInTheDocument();
});

test('the keyboard and the mouse reach the same dialog, and it offers only the steps that the state allows', async () => {
  const { user } = await openApp('/workforce', board());
  (await screen.findByRole('button', { name: MOVE })).focus();
  await user.keyboard('{Enter}');
  let dialog = await mover();
  await dialog.findByRole('button', { name: 'Started: Start the work' });
  expect(stepsOf(dialog)).toEqual(['Read: Mark as seen', 'Started: Start the work']);
  await user.keyboard('{Escape}');
  await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());

  // The work was never started, so it cannot be finished.
  drag(await cardOf(GIVEN.title), await screen.findByRole('region', { name: 'Finished' }));
  dialog = await mover();
  expect(await dialog.findByText('This work cannot go to “Finished” now. These steps are possible:')).toBeInTheDocument();
  expect(stepsOf(dialog)).toEqual(['Read: Mark as seen', 'Started: Start the work']);
});

test('a dropped card is started with its version and stands in the next column', async () => {
  let given: WorkOrderDetails = GIVEN;
  const server = board(() => [given], {
    [START]: () => {
      given = { ...given, status: 'InProgress', version: 8 };
      return given;
    },
  });
  const { user } = await openApp('/workforce', server);
  drag(await cardOf(GIVEN.title), await screen.findByRole('region', { name: 'Started' }));
  const dialog = await mover();
  await user.click(await dialog.findByRole('button', { name: 'Started: Start the work' }));
  expect(await (await column('Started')).findByRole('link', { name: GIVEN.title })).toBeInTheDocument();
  expect(server.sent(START)).toEqual([{ version: GIVEN.version }]);
});

test('work that somebody changed in another tab stays where it is, and the dialog loads it again', async () => {
  let given: WorkOrderDetails = GIVEN;
  const server = board(() => [given], { [START]: problem(409, 'version.conflict') });
  const { user } = await openApp('/workforce', server);
  const card = await cardOf(GIVEN.title);
  given = { ...GIVEN, status: 'OnHold', version: 12 };
  drag(card, await screen.findByRole('region', { name: 'Started' }));
  const dialog = await mover();
  await user.click(await dialog.findByRole('button', { name: 'Started: Start the work' }));
  await expectAlert('Someone else has changed this in the meantime.');
  expect(server.sent(START)).toEqual([{ version: GIVEN.version }]);
  await user.click(screen.getByRole('button', { name: 'Load the current version' }));
  expect(await (await column('Paused')).findByRole('link', { name: GIVEN.title })).toBeInTheDocument();
  await waitFor(() => expect(alertText()).toBe(''));
});

test('a card that is dropped on a person asks before the work changes hands', async () => {
  const assign = `PUT ${ORG}/work-orders/${PUMP_CHECK.id}/assignment`;
  const server = board(undefined, { [assign]: () => ({ ...PUMP_CHECK, assignee: ECE, version: 5 }) });
  const { user } = await openApp('/workforce?by=person', server);
  drag(await cardOf(PUMP_CHECK.title), await screen.findByRole('region', { name: ECE.name }));
  // The dialog that waits for the work gives way to the one with the form.
  await waitFor(() => {
    const form = within(screen.getByRole('dialog', { name: 'Assign the work' }));
    expect(form.getByRole('button', { name: 'Assign the work' })).toBeInTheDocument();
  });
  const dialog = within(screen.getByRole('dialog', { name: 'Assign the work' }));
  expect(dialog.getByRole('button', { name: new RegExp(ECE.name) })).toBeInTheDocument();
  expect(server.sent(assign)).toEqual([]);
  await user.click(dialog.getByRole('button', { name: 'Assign the work' }));
  await waitFor(() => expect(server.sent(assign)).toEqual([
    { version: PUMP_CHECK.version, assigneeId: ECE.id, teamId: NIGHT.id, departmentId: OPERATIONS.id },
  ]));
});

test('requests for support lead to the page of the work', async () => {
  await openApp('/workforce', board(undefined, { [`GET ${ORG}/support-requests`]: () => ({ items: [WAITING_SUPPORT], total: 1 }) }));
  expect(await screen.findByRole('heading', { name: 'Requests for support: 1' })).toBeInTheDocument();
  const list = within(screen.getByRole('list', { name: 'Requests for support' }));
  expect(list.getByRole('link')).toHaveAttribute('href', `/work-orders/${JOB.id}`);
  expect(list.getByText('Handover to somebody else: Medium voltage')).toBeInTheDocument();
});
