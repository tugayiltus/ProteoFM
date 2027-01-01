// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { afterEach, expect, test, vi } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { BOOSTER, HISTORY, MOTOR } from '../../../test/assets';
import { CATEGORIES } from '../../../test/categories';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { chooseAction, listOf } from '../../../test/queries';
import { BLOCKED, BY_MACHINE, reliabilityAnswers, SEAL_LEAK, SERVICE, STANDING } from '../../../test/reliability';
import { enterNoTime, expectUnreadRefused } from '../../../test/unreadTime';
import type { Permission } from '../../api/session';

const ORG = `/orgs/${NORTH.id}`;
const PUMP = `${ORG}/assets/${BOOSTER.id}`;
const RECORD = `POST ${PUMP}/downtimes`;
const END = `POST ${PUMP}/downtimes/${STANDING.id}/end`;
const CORRECT = `PUT ${PUMP}/downtimes/${SERVICE.id}`;
const MODES = `${ORG}/failure-modes`;
const PAGE = `/assets/${BOOSTER.id}/downtime`;
const TECHNICIAN: Permission[] = ['ViewAssets', 'ViewWorkOrders', 'ViewLocations'];
const PLANNER: Permission[] = [...TECHNICIAN, 'ManageAssets', 'ManageCategories', 'ViewReports'];

function reliability(more: Record<string, Handler | Reply> = {}, permissions = PLANNER) {
  const server = new FakeApi({
    'GET /me': account({ permissions: permissions.map((permission) => ({ permission, facilityIds: null })) }),
    [`GET ${ORG}/locations/tree`]: () => TREE,
    [`GET ${ORG}/work-orders`]: () => ({ items: [], total: 0 }),
    ...reliabilityAnswers(),
  });
  for (const category of CATEGORIES) {
    server.on({ [`GET ${ORG}/asset-categories/${category.id}`]: () => category });
  }
  for (const asset of [BOOSTER, MOTOR]) {
    server.on({
      [`GET ${ORG}/assets/${asset.id}`]: () => asset,
      [`GET ${ORG}/assets/${asset.id}/children`]: () => [],
      [`GET ${ORG}/assets/${asset.id}/history`]: () => ({ items: HISTORY, total: HISTORY.length }),
    });
  }
  return server.on(more);
}

type User = Awaited<ReturnType<typeof openApp>>['user'];

const dialogOf = async (name: string) => within(await screen.findByRole('dialog', { name }));
type Dialog = Awaited<ReturnType<typeof dialogOf>>;

/** Opens the menu of the downtime with this reason. */
async function menuOf(user: User, reason: string) {
  const table = within(await screen.findByRole('table', { name: 'Downtimes' }));
  const row = (await table.findByText(reason)).closest('tr');
  if (!row) {
    throw new Error(`No row for ${reason}`);
  }

  const trigger = within(row).getByRole('button', { name: /^Actions for/ });
  await user.click(trigger);
  return listOf(trigger);
}

/** jsdom knows no popover, so an open menu still counts as hidden. */
const entry = (name: string) => ({ name, hidden: true });

async function chooseIn(user: User, dialog: Dialog, name: RegExp, option: string) {
  const selector = dialog.getByRole('combobox', { name });
  await user.click(selector);
  await user.click(await listOf(selector).findByRole('option', entry(option)));
}

async function enterTime(user: User, dialog: Dialog, name: RegExp, time: string) {
  const input = dialog.getByRole('textbox', { name });
  await user.clear(input);
  await user.type(input, time);
  await user.tab();
}

const save = (user: User, dialog: Dialog, name = 'Save') => user.click(dialog.getByRole('button', { name }));

afterEach(() => {
  vi.useRealTimers();
});

/** The site stands in Istanbul, three hours before UTC, where it is now noon. */
const atNoon = () => vi.useFakeTimers({ toFake: ['Date'], now: Date.parse('2027-01-04T09:00:00Z') });

test('the figures say what they rest on', async () => {
  await openApp(PAGE, reliability());
  for (const [name, value] of [['Standing time', '7 hr'], ['Failures', '1'], ['Mean time between failures', '353 hr'], ['Age', '368 days']] as const) {
    const label = await screen.findByText(name);
    expect(label.parentElement).toHaveTextContent(value);
  }

  expect(screen.getByText('3 of 4 due')).toBeInTheDocument();
  expect(screen.getByText(/time zone Europe\/Istanbul/)).toBeInTheDocument();
});

test('an asset without records shows its figures and its age as unknown, and never as zero', async () => {
  await openApp(`/assets/${MOTOR.id}/downtime`, reliability());
  expect(await screen.findByText('Unknown: the day of commissioning is missing.')).toBeInTheDocument();
  expect(screen.getAllByText('Unknown: no downtime was ever recorded for this asset.').length).toBeGreaterThan(1);
  expect(screen.getByText('Unknown: no planned maintenance was due.')).toBeInTheDocument();
  expect(screen.getByText(/^There is nothing to draw/)).toBeInTheDocument();
  expect(screen.queryByText('0')).not.toBeInTheDocument();
  expect(screen.getByRole('heading', { name: 'No downtime is recorded for this asset.' })).toBeInTheDocument();
});

test('the chart of running and standing is also a table', async () => {
  await openApp(PAGE, reliability());
  const table = within(await screen.findByRole('table', { name: 'Times of running and standing' }));
  expect(table.getAllByText('Running')).toHaveLength(2);
  expect(table.getByText('Planned downtime')).toBeInTheDocument();
  expect(table.getByText('Unplanned downtime')).toBeInTheDocument();
});

test('a technician records a downtime on the clocks of the site, and cannot correct one', async () => {
  atNoon();
  const server = reliability({ [RECORD]: () => STANDING }, TECHNICIAN);
  const { user } = await openApp(PAGE, server);
  const menu = await menuOf(user, SERVICE.values.reason);
  expect(menu.queryByRole('menuitem', entry('Correct'))).toBeNull();
  await user.keyboard('{Escape}');

  await user.click(screen.getByRole('button', { name: 'Record a downtime' }));
  const dialog = await dialogOf('Record a downtime');
  await chooseIn(user, dialog, /^Kind/, 'Unplanned downtime');
  await enterTime(user, dialog, /^Start time/, '8:30 AM');
  await user.type(dialog.getByRole('textbox', { name: /^Reason/ }), ' Belt broke ');
  await save(user, dialog);
  await waitFor(() => expect(server.sent(RECORD)).toEqual([{
    isPlanned: false, startedAt: '2027-01-04T05:30:00.000Z', endedAt: null, failureModeId: null, reason: 'Belt broke', effect: null, rootCause: null,
    workOrderId: null,
  }]));
  await waitFor(() => expect(screen.queryByRole('dialog', { name: 'Record a downtime' })).not.toBeInTheDocument());
});

test('the downtimes stay in reach when the figures cannot be read', async () => {
  atNoon();
  const server = reliability({
    [`GET ${PUMP}/reliability`]: () => problem(400, 'validation.failed'), [RECORD]: () => STANDING, [END]: () => STANDING,
  }, TECHNICIAN);
  const { user } = await openApp(`${PAGE}?from=2027-01-04&to=2026-01-01`, server);
  const menu = await menuOf(user, STANDING.values.reason);
  expect(screen.queryByText('Standing time')).not.toBeInTheDocument();
  await user.click(menu.getByRole('menuitem', entry('End the downtime')));
  const end = await dialogOf('End the downtime');
  await enterTime(user, end, /^Ran again at time/, '11:15 AM');
  await save(user, end, 'End the downtime');
  await waitFor(() => expect(server.sent(END)).toEqual([expect.objectContaining({ endedAt: '2027-01-04T08:15:00.000Z' })]));

  await user.click(await screen.findByRole('button', { name: 'Record a downtime' }));
  const dialog = await dialogOf('Record a downtime');
  await chooseIn(user, dialog, /^Kind/, 'Unplanned downtime');
  await enterTime(user, dialog, /^Start time/, '8:30 AM');
  await user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'Belt broke');
  await save(user, dialog);
  await waitFor(() => expect(server.sent(RECORD)).toEqual([expect.objectContaining({ startedAt: '2027-01-04T05:30:00.000Z' })]));
});

test('a second open downtime is refused with its reason', async () => {
  const server = reliability({ [RECORD]: () => problem(409, 'downtime.already_open') });
  const { user } = await openApp(PAGE, server);
  await user.click(await screen.findByRole('button', { name: 'Record a downtime' }));
  const dialog = await dialogOf('Record a downtime');
  await chooseIn(user, dialog, /^Kind/, 'Planned downtime');
  expect(dialog.queryByRole('button', { name: /^Failure mode/ })).not.toBeInTheDocument();
  await user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'Service');
  await save(user, dialog);
  await expectAlert('A downtime of this asset is still going on.');
});

test('a downtime is not recorded while its start cannot be read', async () => {
  atNoon();
  const server = reliability();
  const { user } = await openApp(PAGE, server);
  await user.click(await screen.findByRole('button', { name: 'Record a downtime' }));
  const dialog = await dialogOf('Record a downtime');
  await chooseIn(user, dialog, /^Kind/, 'Planned downtime');
  await user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'Service');
  await enterNoTime(user, dialog.getByRole('textbox', { name: /^Start time/ }));
  await save(user, dialog);
  await expectUnreadRefused();
  expect(server.sent(RECORD)).toEqual([]);
});

test('a downtime that goes on is ended with the version that the person saw', async () => {
  atNoon();
  const server = reliability({ [END]: () => STANDING }, TECHNICIAN);
  const { user } = await openApp(PAGE, server);
  await user.click((await menuOf(user, STANDING.values.reason)).getByRole('menuitem', entry('End the downtime')));
  const dialog = await dialogOf('End the downtime');
  await enterTime(user, dialog, /^Ran again at time/, '11:15 AM');
  await user.type(dialog.getByRole('textbox', { name: /^Root cause/ }), 'Worn seal');
  await save(user, dialog, 'End the downtime');
  await waitFor(() => expect(server.sent(END)).toEqual([{
    version: 1, endedAt: '2027-01-04T08:15:00.000Z', failureModeId: SEAL_LEAK.id, effect: STANDING.values.effect, rootCause: 'Worn seal',
  }]));
});

test('a downtime is not ended while its end cannot be read', async () => {
  atNoon();
  const server = reliability({}, TECHNICIAN);
  const { user } = await openApp(PAGE, server);
  await user.click((await menuOf(user, STANDING.values.reason)).getByRole('menuitem', entry('End the downtime')));
  const dialog = await dialogOf('End the downtime');
  await enterNoTime(user, dialog.getByRole('textbox', { name: /^Ran again at time/ }));
  await save(user, dialog, 'End the downtime');
  await expectUnreadRefused();
  expect(server.sent(END)).toEqual([]);
});

test('a planner corrects with a reason, and a time that was not touched goes back as it was', async () => {
  const server = reliability({ [CORRECT]: () => SERVICE });
  const { user } = await openApp(PAGE, server);
  await user.click((await menuOf(user, SERVICE.values.reason)).getByRole('menuitem', entry('Correct')));
  const dialog = await dialogOf('Correct the downtime');
  await save(user, dialog);
  expect(server.sent(CORRECT)).toEqual([]);
  await user.type(dialog.getByRole('textbox', { name: /^Effect/ }), 'No cold water');
  await user.type(dialog.getByRole('textbox', { name: /^Reason for the correction/ }), 'The effect was missing');
  await save(user, dialog);
  await waitFor(() => expect(server.sent(CORRECT)).toEqual([{
    isPlanned: true, startedAt: SERVICE.values.startedAt, endedAt: SERVICE.values.endedAt, failureModeId: null, reason: 'Yearly service',
    effect: 'No cold water', rootCause: null, workOrderId: null, version: 3, correctionReason: 'The effect was missing',
  }]));
});

test('the details show the values before a correction with its reason', async () => {
  const { user } = await openApp(PAGE, reliability());
  await user.click((await menuOf(user, SERVICE.values.reason)).getByRole('menuitem', entry('Details and corrections')));
  const dialog = await dialogOf('Details and corrections');
  expect(await dialog.findByText('Corrected by Ada Yılmaz: The end was a typing mistake')).toBeInTheDocument();
  expect(dialog.getByText('Service')).toBeInTheDocument();
  expect(dialog.getByText(/^Recorded by a former member/)).toBeInTheDocument();
});

test('a downtime that a machine opened says so, and that the end signal does not approve the work', async () => {
  const { user } = await openApp(PAGE, reliability({
    [`GET ${PUMP}/downtimes`]: () => ({ items: [BY_MACHINE, SERVICE], total: 2 }),
    [`GET ${PUMP}/downtimes/${BY_MACHINE.id}`]: () => ({ downtime: BY_MACHINE, corrections: [] }),
  }));
  const table = within(await screen.findByRole('table', { name: 'Downtimes' }));
  expect(table.getAllByText('Opened by a machine')).toHaveLength(1);
  expect(table.getByText('Motor overload').closest('tr')).toHaveTextContent('Opened by a machine');
  await user.click((await menuOf(user, 'Motor overload')).getByRole('menuitem', entry('Details and corrections')));
  const dialog = await dialogOf('Details and corrections');
  expect(await dialog.findByText(/^The machine line-2 of plant-control opened this downtime with the code F-12/)).toBeInTheDocument();
  expect(dialog.getByText(/That does not approve the work\./)).toBeInTheDocument();
  expect(dialog.queryByText(/^Recorded by/)).not.toBeInTheDocument();
});

test('the operating state shows its start, source and reason, and a change sends only what was said', async () => {
  const change = `POST ${PUMP}/operating-status`;
  const stopped = { ...BOOSTER, operatingStatus: 'Down' as const, operatingStatusSource: 'Reported' as const, operatingStatusReason: 'Belt broke' };
  const server = reliability({ [`GET ${PUMP}`]: () => stopped, [change]: () => stopped });
  const { user } = await openApp(`/assets/${BOOSTER.id}`, server);
  expect(await screen.findByText(/^Since .* · Told by somebody$/)).toBeInTheDocument();
  expect(screen.getByText('Belt broke')).toBeInTheDocument();
  const more = screen.getByRole('button', { name: `Actions for ${BOOSTER.name}` });
  await user.click(more);
  expect(listOf(more).getByRole('menuitem', { name: 'Downtimes', hidden: true })).toHaveAttribute('href', PAGE);

  const page = within(document.body);
  await chooseIn(user, page, /^Operating status/, 'Running');
  await chooseIn(user, page, /^How it is known/, 'Seen on site');
  await user.type(page.getByRole('textbox', { name: /^Reason/ }), 'New belt');
  await user.click(page.getByRole('button', { name: 'Save the status' }));
  await waitFor(() => expect(server.sent(change)).toEqual([{ version: 3, status: 'Running', source: 'Observed', reason: 'New belt' }]));
});

test('a refused operating state keeps what was written, and a saved one empties the form and keeps the focus', async () => {
  const change = `POST ${PUMP}/operating-status`;
  let present = BOOSTER;
  const server = reliability({
    [`GET ${PUMP}`]: () => present,
    [change]: () => {
      if (present.version === BOOSTER.version) {
        present = { ...BOOSTER, version: BOOSTER.version + 1, operatingStatus: 'InMaintenance' };
        return problem(409, 'version.conflict');
      }

      present = { ...present, version: present.version + 1 };
      return present;
    },
  });
  const { user } = await openApp(`/assets/${BOOSTER.id}`, server);
  const reason = await screen.findByRole('textbox', { name: /^Reason/ });
  await user.type(reason, 'New belt');
  await user.click(screen.getByRole('button', { name: 'Save the status' }));
  await expectAlert('Someone else has changed this in the meantime.');
  const status = screen.getByRole('combobox', { name: /^Operating status/ });
  await waitFor(() => expect(status).toHaveTextContent('In maintenance'));
  expect(reason).toHaveValue('New belt');
  await expectAlert('Someone else has changed this in the meantime.');

  const button = screen.getByRole('button', { name: 'Save the status' });
  await user.click(button);
  await waitFor(() => expect(reason).toHaveValue(''));
  expect(server.sent(change)).toEqual([
    { version: 3, status: 'Running', reason: 'New belt' }, { version: 4, status: 'InMaintenance', reason: 'New belt' },
  ]);
  expect(button).toHaveFocus();
});

test('an operating state is not saved while its time cannot be read', async () => {
  const server = reliability({ [`GET ${PUMP}`]: () => BOOSTER });
  const { user } = await openApp(`/assets/${BOOSTER.id}`, server);
  await enterNoTime(user, await screen.findByRole('textbox', { name: /^Since/ }));
  await user.click(screen.getByRole('button', { name: 'Save the status' }));
  await expectUnreadRefused();
  expect(server.sent(`POST ${PUMP}/operating-status`)).toEqual([]);
});

test('the critical assets stand side by side, and what is unknown says so', async () => {
  await openApp('/reports/critical-assets', reliability());
  const table = within(await screen.findByRole('table', { name: 'Reliability of critical assets' }));
  expect(table.getByRole('link', { name: BOOSTER.name })).toHaveAttribute('href', PAGE);
  expect(table.getByText('75%')).toBeInTheDocument();
  expect(table.getAllByText('Unknown')).toHaveLength(5);
});

test('a failure mode is added, and a name in use is told', async () => {
  const server = reliability({ [`POST ${MODES}`]: () => problem(409, 'downtime.failure_mode_taken') });
  const { user } = await openApp('/admin/failure-modes', server);
  await user.click(await screen.findByRole('button', { name: 'Add a failure mode' }));
  const dialog = await dialogOf('Add a failure mode');
  await user.type(dialog.getByRole('textbox', { name: /Name/ }), ' Worn belt ');
  await save(user, dialog);
  await expectAlert('This name is already in use.');
  expect(server.sent(`POST ${MODES}`)).toEqual([{ name: 'Worn belt' }]);
});

test('an inactive failure mode is activated with the version that the person saw', async () => {
  const activate = `POST ${MODES}/${BLOCKED.id}/activate`;
  const server = reliability({ [activate]: () => BLOCKED });
  const { user } = await openApp('/admin/failure-modes', server);
  await chooseAction(user, BLOCKED.name, 'Activate');
  await waitFor(() => expect(server.sent(activate)).toEqual([{ version: 2 }]));
});
