// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { BOOSTER } from '../../../test/assets';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { TREE } from '../../../test/locations';
import { onMachines, PUMP_SIGNALS, SIGNALS, STOPPING, WARNING } from '../../../test/machines';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { rowOf, loadCurrentVersion } from '../../../test/queries';
import { screenOf } from '../../../test/screens';
import { PUMP_CHECK } from '../../../test/workOrders';
import type { Permission } from '../../api/session';

const PAGE = `/assets/${BOOSTER.id}/signals`;
const ASSET = `GET /orgs/${NORTH.id}/assets/${BOOSTER.id}`;
const END = `POST /orgs/${NORTH.id}/machine-alarms/${STOPPING.id}/end`;
const PLANNER: Permission[] = ['ViewAssets', 'ManageWorkOrders'];

function serverFor(permissions: Permission[] = PLANNER, more: Record<string, Handler | Reply> = {}) {
  return onMachines(new FakeApi({
    'GET /me': account({ permissions: permissions.map((permission) => ({ permission, facilityIds: null })) }),
    [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
    [ASSET]: () => ({ ...BOOSTER, timeZone: 'America/New_York' }),
  })).on(more);
}

type App = Awaited<ReturnType<typeof openApp>>;

async function openEnd(app: App) {
  await app.user.click((await rowOf('F-12')).getByRole('button', { name: /^End the alarm: F-12/ }));
  return within(await screen.findByRole('dialog', { name: 'End the alarm' }));
}

test('an open alarm leads to its downtime and its work, and tells since when on the clocks of the site', async () => {
  await openApp(PAGE, serverFor());
  const stopped = await rowOf('F-12');
  expect(stopped.getByText('Motor overload')).toBeInTheDocument();
  expect(stopped.getByText(/1:00/)).toBeInTheDocument();
  expect(stopped.getByRole('link', { name: 'To the downtime' })).toHaveAttribute('href', `/assets/${BOOSTER.id}/downtime`);
  expect(stopped.getByRole('link', { name: `${PUMP_CHECK.number} ${PUMP_CHECK.title}` })).toHaveAttribute('href', `/work-orders/${PUMP_CHECK.id}`);
  const warning = await rowOf('W-3');
  expect(warning.getByText('No downtime')).toBeInTheDocument();
  expect(warning.queryByRole('link')).not.toBeInTheDocument();
  expect(screen.getByText(/It never sends a command to a machine\./)).toBeInTheDocument();
});

test('each channel tells its last value and the quality in words, and never zero without a value', async () => {
  await openApp(PAGE, serverFor());
  const counting = await rowOf('Pump controller');
  expect(counting.getByText('1,250.5 pcs')).toBeInTheDocument();
  expect(counting.getByText('Good')).toBeInTheDocument();
  expect((await rowOf('Cold store sensor')).getByText('Uncertain')).toBeInTheDocument();
  const byHand = await rowOf('Cycles by hand');
  expect(byHand.getByText('No value yet')).toBeInTheDocument();
  expect(byHand.queryByText(/^0/)).not.toBeInTheDocument();
});

test('each submeter tells its use of the last 7 days, and names a gap instead of a zero', async () => {
  await openApp(PAGE, serverFor());
  expect(await screen.findByRole('heading', { name: 'Submeters: use of the last 7 days' })).toBeInTheDocument();
  const whole = await rowOf('Pump power');
  expect(whole.getByText('168.5 kWh')).toBeInTheDocument();
  expect(whole.getByText('Complete')).toBeInTheDocument();
  const broken = await rowOf('Seal water');
  expect(broken.getByText('20 m³')).toBeInTheDocument();
  expect(broken.getByText('40 m³')).toBeInTheDocument();
  expect(broken.getByText('Incomplete')).toBeInTheDocument();
  expect(broken.getByText('Gap of 2 hours')).toBeInTheDocument();
  const unknown = await rowOf('Heating');
  expect(unknown.getByText('No value')).toBeInTheDocument();
  expect(unknown.getByText('Gap of 7 days')).toBeInTheDocument();
  expect(unknown.queryByText(/^0/)).not.toBeInTheDocument();
});

test('an asset without alarms and channels says so', async () => {
  await openApp(PAGE, serverFor(PLANNER, { [`GET ${SIGNALS}`]: () => ({ channels: [], submeters: [], openAlarms: [], openAlarmCount: 0 }) }));
  expect(await screen.findByRole('heading', { name: 'No open alarms' })).toBeInTheDocument();
  expect(screen.getByRole('heading', { name: 'No channels are connected' })).toBeInTheDocument();
  expect(screen.queryByRole('heading', { name: /^Submeters/ })).not.toBeInTheDocument();
});

test('when there are more alarms than the page shows, it says so', async () => {
  await openApp(PAGE, serverFor(PLANNER, { [`GET ${SIGNALS}`]: () => ({ ...PUMP_SIGNALS, openAlarmCount: 70 }) }));
  expect(await screen.findByText('The newest 2 of 70 open alarms are shown.')).toBeInTheDocument();
});

test('an alarm is ended with a reason, and the question says what stays open', async () => {
  let openAlarms = [STOPPING, WARNING];
  const server = serverFor(PLANNER, {
    [`GET ${SIGNALS}`]: () => ({ ...PUMP_SIGNALS, openAlarms, openAlarmCount: openAlarms.length }),
    [END]: () => {
      openAlarms = [WARNING];
      return undefined;
    },
  });
  const app = await openApp(PAGE, server);
  const dialog = await openEnd(app);
  expect(dialog.getByText(/It ends neither the downtime nor the work\./)).toBeInTheDocument();
  await app.user.click(dialog.getByRole('button', { name: 'End the alarm' }));
  await waitFor(() => expect(dialog.getByRole('textbox', { name: /^Reason/ })).toBeInvalid());
  expect(server.sent(END)).toEqual([]);
  await app.user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'The sensor was replaced');
  await app.user.click(dialog.getByRole('button', { name: 'End the alarm' }));
  await waitFor(() => expect(server.sent(END)).toEqual([{ version: 6, reason: 'The sensor was replaced' }]));
  await waitFor(() => expect(screen.queryByText('F-12')).not.toBeInTheDocument());
  // The next alarm takes the place of the one that is over.
  await waitFor(() => expect(screen.getByRole('button', { name: /^End the alarm: W-3/ })).toHaveFocus());
});

test('an alarm that is over already says so and offers the current state', async () => {
  const server = serverFor(PLANNER, { [END]: () => problem(409, 'machine_alarm.ended') });
  const app = await openApp(PAGE, server);
  const dialog = await openEnd(app);
  await app.user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'The sensor was replaced');
  await app.user.click(dialog.getByRole('button', { name: 'End the alarm' }));
  await expectAlert('This alarm is over already.');
  const asked = server.asked(`GET ${SIGNALS}`).length;
  await loadCurrentVersion(app.user);
  await waitFor(() => expect(server.asked(`GET ${SIGNALS}`).length).toBeGreaterThan(asked));
});

test('a person who only sees assets reads the signals and cannot end an alarm', async () => {
  screenOf(1600);
  await openApp(PAGE, serverFor(['ViewAssets']));
  expect((await rowOf('F-12')).queryByRole('button')).not.toBeInTheDocument();
  expect(screen.queryByRole('columnheader', { name: 'Actions' })).not.toBeInTheDocument();
});

test('a person who may not see the asset gets no signals', async () => {
  const server = serverFor(['ViewWorkOrders'], { [ASSET]: () => problem(403, 'auth.forbidden') });
  await openApp(PAGE, server);
  await expectAlert('You are not allowed to do this.');
  expect(server.asked(`GET ${SIGNALS}`)).toEqual([]);
});
