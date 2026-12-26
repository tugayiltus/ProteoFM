// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import type { UserEvent } from '@testing-library/user-event';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { listOf } from '../../../test/queries';
import { FORTNIGHTLY, JOB, ONCE, sideRoutes } from '../../../test/workOrders';
import { minuteOf, timeOf } from './repetition';
import type { WorkOrderDetails } from './workOrders';

const ONE = `/orgs/${NORTH.id}/work-orders/${JOB.id}`;
const PAGE = `/work-orders/${JOB.id}`;
const STATE = `GET ${ONE}/recurrence`;
const SET = `PUT ${ONE}/recurrence`;
const STOP = `POST ${ONE}/recurrence/stop`;
const UNCONFIRMED = /^It is not certain that this was saved/;
const items = (all: object[]) => ({ items: all, total: all.length });
const lost = () => {
  throw new TypeError('The connection is lost');
};

const may = (...permissions: ('ViewWorkOrders' | 'ManageWorkOrders')[]) => (
  account({ permissions: permissions.map((permission) => ({ permission, facilityIds: null })) })
);

const server = (more: Record<string, Handler | Reply> = {}, job: WorkOrderDetails = JOB) => new FakeApi({
  'GET /me': may('ViewWorkOrders', 'ManageWorkOrders'),
  [`GET ${ONE}`]: () => job,
  [`GET ${ONE}/history`]: () => items([]),
  [`GET ${ONE}/time-entries`]: () => items([]),
  [`GET ${ONE}/files`]: () => items([]),
  ...sideRoutes(ONE),
  ...more,
});

async function openDialog(user: UserEvent, opener: string) {
  await user.click(await screen.findByRole('button', { name: opener }));
  return within(await screen.findByRole('dialog', { name: 'Repetition' }));
}

async function choose(user: UserEvent, dialog: Awaited<ReturnType<typeof openDialog>>, label: RegExp, option: string) {
  const selector = dialog.getByRole('combobox', { name: label });
  await user.click(selector);
  await user.click(await listOf(selector).findByRole('option', { name: option, hidden: true }));
}

const expectClosed = () => waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument());

test('a time of the day and its minute mean the same', () => {
  expect(minuteOf('08:30')).toBe(510);
  expect(minuteOf('00:00')).toBe(0);
  expect(minuteOf('')).toBeNull();
  expect(timeOf(510)).toBe('08:30');
  expect(timeOf(5)).toBe('00:05');
});

test('everybody who sees the work reads its rule, and only planners change it', async () => {
  await openApp(PAGE, server({ 'GET /me': may('ViewWorkOrders'), [STATE]: () => FORTNIGHTLY }));
  expect(await screen.findByText('On fixed days')).toBeInTheDocument();
  expect(screen.getByText('2 weeks')).toBeInTheDocument();
  expect(screen.getByText('08:30')).toBeInTheDocument();
  expect(screen.getByRole('link', { name: 'Open the latest work' })).toHaveAttribute('href', `/work-orders/${FORTNIGHTLY.latestId}`);
  expect(screen.queryByRole('link', { name: 'Open the first work' })).not.toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Change the repetition' })).not.toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Stop the repetition' })).not.toBeInTheDocument();
});

test('a repetition by calendar sends its time at the site', async () => {
  const api = server({ [SET]: () => FORTNIGHTLY });
  const { user } = await openApp(PAGE, api);
  expect(await screen.findByText('This work is not repeated.')).toBeInTheDocument();
  const dialog = await openDialog(user, 'Set a repetition');
  const every = dialog.getByRole('spinbutton', { name: /^Length of the interval/ });
  await user.clear(every);
  await user.type(every, '2');
  await choose(user, dialog, /^Unit/, 'Weeks');
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await expectClosed();
  expect(api.sent(SET)).toEqual([{ version: 0, mode: 'Calendar', unit: 'Week', every: 2, localMinute: 480, endsOn: null }]);
});

test('a repetition after closing has no time of the day', async () => {
  const api = server({ [SET]: () => FORTNIGHTLY });
  const { user } = await openApp(PAGE, api);
  const dialog = await openDialog(user, 'Set a repetition');
  expect(dialog.getByRole('textbox', { name: /^Time at the site/ })).toBeInTheDocument();
  await choose(user, dialog, /^When new work is made/, 'After the work is closed');
  expect(dialog.queryByRole('textbox', { name: /^Time at the site/ })).not.toBeInTheDocument();
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await expectClosed();
  expect(api.sent(SET)).toEqual([{ version: 0, mode: 'Closing', unit: 'Month', every: 1, localMinute: null, endsOn: null }]);
});

test('an interval that the server refuses is marked at its field', async () => {
  const api = server({ [SET]: () => problem(400, 'validation.failed', { errors: { every: ['recurrence.every_range'] } }) });
  const { user } = await openApp(PAGE, api);
  const dialog = await openDialog(user, 'Set a repetition');
  const every = dialog.getByRole('spinbutton', { name: /^Length of the interval/ });
  await user.clear(every);
  await user.type(every, '400');
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  expect(await dialog.findByText('Enter 1 to 365.')).toBeInTheDocument();
});

test('a change whose answer was lost is recognized when it had arrived', async () => {
  let state = FORTNIGHTLY;
  const api = server({ [STATE]: () => state, [SET]: () => {
    state = { ...FORTNIGHTLY, version: 4, rule: FORTNIGHTLY.rule && { ...FORTNIGHTLY.rule, unit: 'Month' } };
    return lost();
  } });
  const { user } = await openApp(PAGE, api);
  const dialog = await openDialog(user, 'Change the repetition');
  await choose(user, dialog, /^Unit/, 'Months');
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  expect(await dialog.findByText(UNCONFIRMED)).toBeInTheDocument();

  api.on({ [SET]: () => problem(409, 'version.conflict') });
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await expectClosed();
  const [first, second] = api.sent(SET);
  expect(first).toMatchObject({ version: 3, unit: 'Month' });
  expect(second).toEqual(first);
});

test('a change of somebody else is a conflict, also after a lost connection', async () => {
  const api = server({ [STATE]: () => FORTNIGHTLY, [SET]: lost });
  const { user } = await openApp(PAGE, api);
  const dialog = await openDialog(user, 'Change the repetition');
  await choose(user, dialog, /^Unit/, 'Months');
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  await dialog.findByText(UNCONFIRMED);
  api.on({
    [STATE]: () => ({ ...FORTNIGHTLY, version: 4, rule: FORTNIGHTLY.rule && { ...FORTNIGHTLY.rule, every: 5 } }),
    [SET]: () => problem(409, 'version.conflict'),
  });
  await user.click(dialog.getByRole('button', { name: 'Save' }));
  expect(await dialog.findByRole('button', { name: 'Load the current version' })).toBeInTheDocument();
  expect(dialog.queryByText(UNCONFIRMED)).not.toBeInTheDocument();
});

test('a repetition is stopped once, also after a lost connection', async () => {
  let state = FORTNIGHTLY;
  const api = server({ [STATE]: () => state, [STOP]: lost });
  const { user } = await openApp(PAGE, api);
  const stop = async () => {
    await user.click(await screen.findByRole('button', { name: 'Stop the repetition' }));
    await user.click(within(await screen.findByRole('alertdialog')).getByRole('button', { name: 'Stop the repetition' }));
  };
  await stop();
  expect(await screen.findByText(UNCONFIRMED)).toBeInTheDocument();
  api.on({ [STOP]: () => {
    state = { ...FORTNIGHTLY, version: 4, nextAt: null, outcome: 'Stopped' };
    return state;
  } });
  await stop();
  expect(await screen.findByText('Stopped')).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Stop the repetition' })).not.toBeInTheDocument();
  await waitFor(() => expect(screen.getByRole('button', { name: 'Set a repetition' })).toHaveFocus());
  expect(api.sent(STOP)).toEqual([{ version: 3 }, { version: 3 }]);
  const keys = api.calls.filter(({ route }) => route === STOP).map(({ headers }) => headers.get('Idempotency-Key'));
  expect(new Set(keys).size).toBe(1);
});

test('cancelled work gets no new rule', async () => {
  const api = server({ [STATE]: () => ONCE }, { ...JOB, status: 'Cancelled' });
  await openApp(PAGE, api);
  await screen.findByText('This work is not repeated.');
  expect(screen.queryByRole('button', { name: 'Set a repetition' })).not.toBeInTheDocument();
});

test('a rule that cannot be read is an error', async () => {
  await openApp(PAGE, server({ [STATE]: () => problem(403, 'auth.forbidden') }));
  await expectAlert('You are not allowed to do this.');
  expect(screen.queryByText('This work is not repeated.')).not.toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Set a repetition' })).not.toBeInTheDocument();
});
