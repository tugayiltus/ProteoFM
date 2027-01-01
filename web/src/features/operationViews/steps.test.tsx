// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import type { UserEvent } from '@testing-library/user-event';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { problem, type FakeApi, type Handler, type Reply } from '../../../test/fakeApi';
import { interventionServer, LATE_ANSWER, PAUSED_ANSWER, PLANNER_STEPS } from '../../../test/interventions';
import { openApp } from '../../../test/openApp';
import { COUNTED_WORKS, OPERATION_ROUTE } from '../../../test/operationViews';
import { NORTH } from '../../../test/people';
import { chooseEntry, listOf } from '../../../test/queries';
import { NIGHT } from '../../../test/teams';
import { CAN, DRIP, ECE, PUMP_CHECK } from '../../../test/workOrders';
import type { OperationRow, OperationView } from './operationViews';

const ORG = `/orgs/${NORTH.id}`;
const ONE = `${ORG}/work-orders/${PUMP_CHECK.id}`;
const CALL = `${ORG}/service-calls/${PUMP_CHECK.id}`;
const [LATE, PAUSED] = [`GET ${OPERATION_ROUTE}/V04`, `GET ${OPERATION_ROUTE}/A13`];
const FILTERED = '/reports/operations/V04?priority=High&page=2';
const MENU = `Actions for ${PUMP_CHECK.number}`;
/** The work as the row shows it. */
const SHOWN = { ...PUMP_CHECK, version: PLANNER_STEPS.version };

/** The rows of a view on its second page. */
const onSecondPage = (answer: OperationView, items: OperationRow[]): OperationView => ({ ...answer, rows: { items, total: 25 + items.length } });
const rowsOf = (answer: OperationView, actions: object) => answer.rows.items.map((row) => (
  row.actions ? { ...row, actions: { ...row.actions, ...actions } } : row
));

const planner = (more: Record<string, Handler | Reply> = {}) => interventionServer('ViewLocations', 'ViewTeams', 'ViewWorkOrders', 'ManageWorkOrders').on({
  [`GET ${ONE}`]: () => SHOWN,
  [`GET ${ORG}/work-orders/assignees`]: () => ({ items: [CAN, ECE], total: 2 }),
  ...more,
});
/** A server on whose list the first work stands until the step has been taken. */
function lateServer(step: string, actions: object = {}) {
  let isTaken = false;
  const rows = rowsOf(LATE_ANSWER, actions);
  return planner({
    [LATE]: () => onSecondPage(LATE_ANSWER, isTaken ? rows.slice(1) : rows),
    [step]: () => {
      isTaken = true;
      return { ...SHOWN, version: 10 };
    },
  });
}

async function openMenu(user: UserEvent) {
  const trigger = await screen.findByRole('button', { name: MENU });
  await user.click(trigger);
  return listOf(trigger);
}
async function choose(user: UserEvent, action: string) {
  // jsdom knows no popover, so the open menu still counts as hidden.
  await user.click(await (await openMenu(user)).findByRole('menuitem', { name: action, hidden: true }));
}
/** The dialog that waits for the work gives way to the one with the form, which has a button to send it. */
async function dialogWith(name: string, button: string) {
  await waitFor(() => expect(within(screen.getByRole('dialog', { name })).getByRole('button', { name: button })).toBeInTheDocument());
  return within(screen.getByRole('dialog', { name }));
}
const lastQuery = (api: FakeApi, route: string) => Object.fromEntries(new URLSearchParams(api.asked(route).at(-1)));
const keysOf = (api: FakeApi, route: string) => api.calls.filter((call) => call.route === route).map(({ headers }) => headers.get('Idempotency-Key'));

/** The changed work has left, the list still has its filter and its page, and the keyboard goes on at the title. */
async function expectSameList(api: FakeApi) {
  expect(await screen.findByText(`${PUMP_CHECK.number} is saved, and the list has been read again.`)).toBeInTheDocument();
  expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
  expect(screen.queryByRole('link', { name: PUMP_CHECK.number })).not.toBeInTheDocument();
  expect(screen.getByRole('link', { name: DRIP.number })).toBeInTheDocument();
  expect(lastQuery(api, LATE)).toMatchObject({ priority: 'High', page: '2' });
  await waitFor(() => expect(screen.getByRole('heading', { level: 1 })).toHaveFocus());
}

test('a row offers only the steps that the server allows', async () => {
  const { user } = await openApp(FILTERED, lateServer(`PUT ${ONE}/assignment`));
  const menu = await openMenu(user);
  expect((await menu.findAllByRole('menuitem', { hidden: true })).map(({ textContent }) => textContent)).toEqual([
    'Assign the work', 'Postpone the work', 'Cancel the work order',
  ]);
  expect(screen.queryByRole('button', { name: `Actions for ${DRIP.number}` })).not.toBeInTheDocument();
});

test('work is assigned from its row, leaves the list, and filter and page stay', async () => {
  const route = `PUT ${ONE}/assignment`;
  const api = lateServer(route);
  const { user } = await openApp(FILTERED, api);
  await choose(user, 'Assign the work');
  const dialog = await dialogWith('Assign the work', 'Assign the work');
  await chooseEntry(user, dialog.getByRole('combobox', { name: /^Person/ }), ECE.name);
  await user.click(dialog.getByRole('button', { name: 'Assign the work' }));
  await expectSameList(api);
  expect(api.sent(route)).toEqual([{ version: PLANNER_STEPS.version, assigneeId: ECE.id, teamId: NIGHT.id, departmentId: null }]);
});

test('the work of a call goes to somebody else only with a reason', async () => {
  const route = `POST ${CALL}/reassign`;
  const api = lateServer(route, { isCall: true });
  const { user } = await openApp(FILTERED, api);
  await choose(user, 'Give to somebody else');
  const dialog = await dialogWith('Give to somebody else', 'Give to somebody else');
  await chooseEntry(user, dialog.getByRole('combobox', { name: /^Person/ }), ECE.name);
  await user.click(dialog.getByRole('button', { name: 'Give to somebody else' }));
  await waitFor(() => expect(dialog.getByRole('textbox', { name: /^Reason/ })).toBeInvalid());
  expect(api.sent(route)).toEqual([]);
  await user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'Can is ill.');
  await user.click(dialog.getByRole('button', { name: 'Give to somebody else' }));
  await expectSameList(api);
  expect(api.sent(route)).toMatchObject([{ version: PLANNER_STEPS.version, assigneeId: ECE.id, reason: 'Can is ill.' }]);
});

test.each([
  ['whoever does the work', { canResume: true, canContinue: false }, `POST ${ONE}/resume`],
  ['a planner of a call', { isCall: true, canResume: false, canContinue: true }, `POST ${CALL}/continue`],
])('%s lets paused work go on, and it leaves the list of paused work', async (_, actions, route) => {
  let isPaused = true;
  const api = planner({
    [PAUSED]: () => ({ ...PAUSED_ANSWER, rows: isPaused ? { items: rowsOf(PAUSED_ANSWER, actions), total: 1 } : { items: [], total: 0 } }),
    [route]: () => {
      isPaused = false;
      return SHOWN;
    },
  });
  const { user } = await openApp('/reports/operations/A13', api);
  await choose(user, 'Continue the work');
  const dialog = await dialogWith('Continue the work', 'Continue the work');
  expect(api.sent(route)).toEqual([]);
  await user.click(dialog.getByRole('button', { name: 'Continue the work' }));
  expect(await screen.findByText(`${PUMP_CHECK.number} is saved, and the list has been read again.`)).toBeInTheDocument();
  expect(screen.queryByRole('table', { name: 'Paused work' })).not.toBeInTheDocument();
  expect(api.sent(route)).toEqual([{ version: PLANNER_STEPS.version }]);
});

test('work is postponed until a time on the clock of its site, and a lost answer is sent again as the same request', async () => {
  const route = `POST ${ONE}/postpone`;
  let tries = 0;
  const api = lateServer(route);
  const { user } = await openApp(FILTERED, api.on({
    [route]: () => {
      tries += 1;
      if (tries === 1) {
        throw new TypeError('The connection is lost');
      }

      return { ...SHOWN, version: 10 };
    },
  }));
  await choose(user, 'Postpone the work');
  const dialog = await dialogWith('Postpone the work', 'Postpone the work');
  await user.type(dialog.getByRole('combobox', { name: /^Postponed until/ }), '2027-03-01{Enter}');
  const time = dialog.getByRole('textbox', { name: /^Postponed until/ });
  await user.clear(time);
  await user.type(time, '8:15 AM');
  await user.tab();
  await user.click(dialog.getByRole('button', { name: 'Postpone the work' }));
  expect(await dialog.findByText('It is not certain that this was saved. Send it again: nothing is recorded twice.')).toBeInTheDocument();
  await user.click(dialog.getByRole('button', { name: 'Postpone the work' }));
  await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
  const body = { version: PLANNER_STEPS.version, until: '2027-03-01T05:15:00.000Z' };
  expect(api.sent(route)).toEqual([body, body]);
  const [first, second] = keysOf(api, route);
  expect(first).toBeTruthy();
  expect(second).toBe(first);
});

test('a step that somebody else was faster with says so, and the row is read again', async () => {
  const route = `POST ${ONE}/cancel`;
  const api = lateServer(route).on({ [route]: () => problem(409, 'version.conflict') });
  const { user } = await openApp(FILTERED, api);
  await choose(user, 'Cancel the work order');
  const dialog = await dialogWith('Cancel the work order', 'Cancel the work order');
  await user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'It is not needed.');
  const before = api.asked(LATE).length;
  await user.click(dialog.getByRole('button', { name: 'Cancel the work order' }));
  await expectAlert('Someone else has changed this in the meantime.');
  await user.click(await dialog.findByRole('button', { name: 'Load the current version' }));
  await waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());
  await waitFor(() => expect(api.asked(LATE).length).toBeGreaterThan(before));
  expect(api.sent(route)).toEqual([{ version: PLANNER_STEPS.version, reason: 'It is not needed.' }]);
  expect(lastQuery(api, LATE)).toMatchObject({ priority: 'High', page: '2' });
});

test('the works behind a count have the same steps as the rows', async () => {
  const [work, ...others] = COUNTED_WORKS;
  const api = planner({ [`GET ${OPERATION_ROUTE}/V04/work-orders`]: () => ({ items: [{ ...work, actions: PLANNER_STEPS }, ...others], total: 2 }) });
  const { user } = await openApp('/reports/operations/V04/works?figure=Works', api);
  await choose(user, 'Cancel the work order');
  expect(await dialogWith('Cancel the work order', 'Cancel the work order')).toBeDefined();
});
