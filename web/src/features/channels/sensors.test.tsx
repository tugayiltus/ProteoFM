// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { MOTOR } from '../../../test/assets';
import { BY_HAND, CHANNELS, COUNTING, LOST_BEFORE, LOST_NOW, onChannels, SILENT, TAKEN_OFF } from '../../../test/channels';
import { FakeApi, problem } from '../../../test/fakeApi';
import { TREE } from '../../../test/locations';
import { COLD_STORE, onMeasurements } from '../../../test/measurements';
import { BORA } from '../../../test/members';
import { HEAT, onMeters } from '../../../test/meters';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { chooseEntry, rowOf } from '../../../test/queries';
import { enterNoTime, expectUnreadRefused } from '../../../test/unreadTime';
import en from '../../i18n/locales/en.json';

const PLANNER = ['ViewLocations', 'ViewTeams', 'ViewAssets', 'ViewWorkOrders', 'ManageWorkOrders'] as const;
const TECHNICIAN = ['ViewLocations', 'ViewAssets'] as const;

const serverFor = (permissions: readonly (typeof PLANNER)[number][]) => onChannels(onMeasurements(onMeters(new FakeApi({
  'GET /me': account({ permissions: permissions.map((permission) => ({ permission, facilityIds: null })) }),
  [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
}))));

const addressOf = ({ channel: { id } }: typeof COUNTING) => `/channels/${id}`;
const REMOVE = `POST ${CHANNELS}/${COUNTING.channel.id}/remove`;
const LEFT = '2026-12-30T09:00:00Z';
/** The controller of the pump after somebody took it off. */
const GONE: typeof COUNTING = {
  ...COUNTING, version: 6, channel: { ...COUNTING.channel, isActive: false },
  placements: COUNTING.placements.map((one) => ({ ...one, removedAt: LEFT, removedBy: BORA.displayName, reason: 'The pump is sold' })),
};

type App = Awaited<ReturnType<typeof openApp>>;
const openRemoval = async ({ user }: App) => {
  await user.click(await screen.findByRole('button', { name: 'Remove the sensor' }));
  return within(await screen.findByRole('dialog', { name: 'Remove the sensor' }));
};

test('a removed sensor names both places with their times, the person and the reason', async () => {
  await openApp(addressOf(TAKEN_OFF), serverFor(TECHNICIAN));

  const pump = await rowOf(MOTOR.name);
  expect(pump.getByText(BORA.displayName)).toBeInTheDocument();
  expect(pump.getByText('The bearing is replaced')).toBeInTheDocument();
  const before = await rowOf(COLD_STORE.measurement.location?.name ?? '');
  expect(before.getByText('From the beginning')).toBeInTheDocument();
  expect(before.getByText('Former member')).toBeInTheDocument();
  expect(before.getByText('Needed at the pump')).toBeInTheDocument();
  expect(screen.getByText(/^The sensor left this place on /)).toBeInTheDocument();
});

test('a place that the person may not see is told without a number or a name', async () => {
  await openApp(addressOf(TAKEN_OFF), serverFor(TECHNICIAN));

  expect(await screen.findByText('This sensor was also at places that you may not see.')).toBeInTheDocument();
});

test('a sensor that never moved has one place, and nothing is said about hidden ones', async () => {
  await openApp(addressOf(COUNTING), serverFor(TECHNICIAN));

  const table = within(await screen.findByRole('table', { name: 'Where the sensor was' }));
  expect(table.getAllByRole('row')).toHaveLength(2);
  expect(table.getByText('Still there')).toBeInTheDocument();
  expect(screen.queryByText(/places that you may not see/)).not.toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Remove the sensor' })).not.toBeInTheDocument();
});

test('readings by hand have no sensor, so there is no place and no removal', async () => {
  await openApp(addressOf(BY_HAND), serverFor(PLANNER));

  expect(await screen.findByRole('heading', { level: 1, name: BY_HAND.channel.name })).toBeInTheDocument();
  expect(screen.queryByRole('heading', { name: 'Where the sensor was' })).not.toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Remove the sensor' })).not.toBeInTheDocument();
});

test('a planner removes a sensor with a reason, after reading what happens to the values', async () => {
  let details = COUNTING;
  const server = serverFor(PLANNER).on({
    [`GET ${CHANNELS}/${COUNTING.channel.id}`]: () => details,
    [REMOVE]: () => {
      details = GONE;
      return undefined;
    },
  });
  const app = await openApp(addressOf(COUNTING), server);
  const dialog = await openRemoval(app);
  expect(dialog.getByText(/^The values until this moment stay with Booster pump\. Later values are refused/)).toBeInTheDocument();
  await app.user.click(dialog.getByRole('button', { name: 'Remove the sensor' }));
  expect(server.sent(REMOVE)).toEqual([]);
  await app.user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'The pump is sold');
  await app.user.click(dialog.getByRole('button', { name: 'Remove the sensor' }));

  await waitFor(() => expect(server.sent(REMOVE)).toEqual([
    { version: 5, removedAt: expect.stringMatching(/Z$/) as string, reason: 'The pump is sold' },
  ]));
  expect(await screen.findByText(/^The sensor left this place on /)).toBeInTheDocument();
  await waitFor(() => expect(screen.getByRole('heading', { level: 1 })).toHaveFocus());
});

test('a sensor is not removed while the time cannot be read', async () => {
  const server = serverFor(PLANNER);
  const app = await openApp(addressOf(COUNTING), server);
  const dialog = await openRemoval(app);
  await app.user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'The pump is sold');
  await enterNoTime(app.user, dialog.getByRole('textbox', { name: /^Removed at/ }));
  await app.user.click(dialog.getByRole('button', { name: 'Remove the sensor' }));

  await expectUnreadRefused();
  expect(server.sent(REMOVE)).toEqual([]);
});

test('a sensor that somebody else removed first is explained in the dialog', async () => {
  const app = await openApp(addressOf(COUNTING), serverFor(PLANNER).on({ [REMOVE]: () => problem(409, 'channel.removed') }));
  const dialog = await openRemoval(app);
  await app.user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'The pump is sold');
  await app.user.click(dialog.getByRole('button', { name: 'Remove the sensor' }));

  await expectAlert(en.problem.channel_removed);
});

test('a removed channel offers nothing that the server refuses', async () => {
  await openApp(addressOf(TAKEN_OFF), serverFor(PLANNER));

  expect(await screen.findByText(/^The sensor left this place on /)).toBeInTheDocument();
  for (const name of ['Remove the sensor', 'Test the connection', 'Check the value', 'Let this channel count']) {
    expect(screen.queryByRole('button', { name })).not.toBeInTheDocument();
  }
});

test('the form of a removed channel says that it stays out of use, in place of the choice', async () => {
  await openApp(`${addressOf(TAKEN_OFF)}/edit`, serverFor(PLANNER));

  expect(await screen.findByText('The sensor was removed, so this channel cannot be used again.')).toBeInTheDocument();
  expect(screen.queryByRole('checkbox', { name: /in use/i })).not.toBeInTheDocument();
});

const CREATE = `POST ${CHANNELS}`;
const MOVE = `/channels/new?from=${COUNTING.channel.id}`;
const gone = () => serverFor(PLANNER).on({ [`GET ${CHANNELS}/${COUNTING.channel.id}`]: () => GONE, [CREATE]: () => TAKEN_OFF });
const chooseMotor = async ({ user }: App) => {
  await chooseEntry(user, await screen.findByRole('combobox', { name: /^Meter/ }), 'Motor temperature, °C');
  await user.type(screen.getByRole('textbox', { name: /^Name(?! in)/ }), 'Motor sensor');
};

test('a removed sensor leads to a new channel that already knows its name in the system', async () => {
  const server = gone();
  const app = await openApp(addressOf(COUNTING), server);
  await app.user.click(await screen.findByRole('link', { name: 'Put the sensor at another machine' }));

  expect(await screen.findByRole('heading', { level: 1, name: 'Put the sensor at another machine' })).toBeInTheDocument();
  expect(await screen.findByText(/^A new channel takes over the name in the system\. The values from Booster pump stay there/)).toBeInTheDocument();
  await chooseMotor(app);
  expect(screen.getByRole('textbox', { name: /^System/ })).toHaveValue('plant-control');
  expect(screen.getByRole('textbox', { name: /^Name in the system/ })).toHaveValue('pump.cycles');
  await app.user.click(screen.getByRole('button', { name: 'Save' }));

  await waitFor(() => expect(app.address()).toBe(addressOf(TAKEN_OFF)));
  expect(server.sent(CREATE)).toEqual([{
    meterId: HEAT.meter.id, name: 'Motor sensor', quantity: 'Pieces', unit: 'pcs', source: 'Machine', sourceSystem: 'plant-control',
    key: 'pump.cycles', expectedSeconds: 900, isSubmeter: false, installedAt: expect.stringMatching(/Z$/) as string,
  }]);
});

test('a sensor cannot be at the new machine before it left the last one', async () => {
  const server = gone();
  const app = await openApp(MOVE, server);
  await chooseMotor(app);
  const day = screen.getByRole('combobox', { name: /^At this machine since/ });
  await app.user.clear(day);
  await app.user.type(day, '2026-12-01{Enter}');
  await app.user.click(screen.getByRole('button', { name: 'Save' }));

  await expectUnreadRefused();
  expect(server.sent(CREATE)).toEqual([]);
});

test('a sensor that is still at its machine is not put at another one', async () => {
  await openApp(MOVE, serverFor(PLANNER));

  expect(await screen.findByText('This sensor is still at its machine. Remove it there first.')).toBeInTheDocument();
  expect(screen.getByRole('link', { name: 'Pump controller' })).toHaveAttribute('href', addressOf(COUNTING));
  expect(screen.queryByRole('button', { name: 'Save' })).not.toBeInTheDocument();
});

test('a last channel that cannot be read says so, and there is no form', async () => {
  await openApp(MOVE, serverFor(PLANNER).on({ [`GET ${CHANNELS}/${COUNTING.channel.id}`]: () => problem(404, 'not_found') }));

  await expectAlert(en.problem.not_found);
  expect(screen.queryByRole('button', { name: 'Save' })).not.toBeInTheDocument();
});

test('a person who may only look is not led to a new place for the sensor', async () => {
  await openApp(addressOf(TAKEN_OFF), serverFor(TECHNICIAN));

  expect(await screen.findByText(/^The sensor left this place on /)).toBeInTheDocument();
  expect(screen.queryByRole('link', { name: 'Put the sensor at another machine' })).not.toBeInTheDocument();
});

const breaksOf = async () => within(await screen.findByRole('table', { name: 'Lost connections' })).getAllByRole('row').slice(1);
const eventsOf = ({ channel: { id } }: typeof COUNTING) => `GET ${CHANNELS}/${id}/connection-events`;

test('a connection that is still lost stands first, and the page says what missing values mean', async () => {
  await openApp(addressOf(SILENT), serverFor(TECHNICIAN));

  const [now, before] = await breaksOf();
  expect(now).toHaveTextContent('Still lost');
  expect(before).not.toHaveTextContent('Still lost');
  expect(screen.getByText(
    'Missing values do not mean that the machine stood still. A counter goes on where it was when the values come back.',
  )).toBeInTheDocument();
});

test('a connection that nobody waited for any more says when the channel went out of use', async () => {
  await openApp(addressOf(TAKEN_OFF), serverFor(TECHNICIAN));

  const [only] = await breaksOf();
  expect(only).toHaveTextContent(/The channel went out of use on /);
});

test('the lost connections turn their own pages, and the values of the source stay on theirs', async () => {
  const server = serverFor(TECHNICIAN).on({
    [eventsOf(SILENT)]: (_body, _path, query) => ({ items: [query?.get('page') === '2' ? LOST_BEFORE : LOST_NOW], total: 30 }),
  });
  const app = await openApp(addressOf(SILENT), server);
  await breaksOf();
  // The values of the source stand below and have pages too.
  const [next] = screen.getAllByRole('button', { name: /next/i });
  await app.user.click(next as HTMLElement);

  await waitFor(async () => expect((await breaksOf())[0]).not.toHaveTextContent('Still lost'));
  expect(server.asked(eventsOf(SILENT)).at(-1)).toContain('page=2');
  expect(app.address()).toBe(addressOf(SILENT));
});

test('a channel that was never lost says so', async () => {
  await openApp(addressOf(COUNTING), serverFor(TECHNICIAN));

  expect(await screen.findByText('No lost connection is recorded.')).toBeInTheDocument();
});

test('lost connections that cannot be read say so, and the channel stays', async () => {
  await openApp(addressOf(SILENT), serverFor(TECHNICIAN).on({ [eventsOf(SILENT)]: () => problem(403, 'auth.forbidden') }));

  await expectAlert('You are not allowed to do this.');
  expect(screen.getByRole('heading', { level: 1, name: SILENT.channel.name })).toBeInTheDocument();
});
