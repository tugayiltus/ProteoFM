// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { MOTOR } from '../../../test/assets';
import { BY_HAND, CHANNELS, COUNTING, onChannels, TAKEN_OFF } from '../../../test/channels';
import { FakeApi, problem } from '../../../test/fakeApi';
import { TREE } from '../../../test/locations';
import { COLD_STORE, onMeasurements } from '../../../test/measurements';
import { BORA } from '../../../test/members';
import { onMeters } from '../../../test/meters';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { rowOf } from '../../../test/queries';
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
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  expect(server.sent(REMOVE)).toEqual([]);
  await app.user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'The pump is sold');
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));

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
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));

  await expectUnreadRefused();
  expect(server.sent(REMOVE)).toEqual([]);
});

test('a sensor that somebody else removed first is explained in the dialog', async () => {
  const app = await openApp(addressOf(COUNTING), serverFor(PLANNER).on({ [REMOVE]: () => problem(409, 'channel.removed') }));
  const dialog = await openRemoval(app);
  await app.user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'The pump is sold');
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));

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
