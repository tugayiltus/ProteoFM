// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { BOOSTER, MOTOR } from '../../../test/assets';
import { onChannels, TAKEN_OFF } from '../../../test/channels';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { pilotAnswers, PILOTS, TOO_LITTLE, WARNED } from '../../../test/pilots';
import { chooseEntry } from '../../../test/queries';
import { riskAnswers } from '../../../test/risks';
import type { Permission } from '../../api/session';

const READER: Permission[] = ['ViewAssets', 'ViewLocations'];
const PLANNER: Permission[] = [...READER, 'ViewWorkOrders', 'ManageWorkOrders'];
const LIST = `/assets/${MOTOR.id}/condition-pilots`;
const NEW = `${LIST}/new`;
const LIMITS = 'This is a pilot. It is no forecast of the remaining life, and it changes no plan and no work.';
const MADE_UP = 'This asset is a sample. Its values and failures are made up, so no pilot run can learn from them.';
const SAMPLE = { [`GET /orgs/${NORTH.id}/assets/${MOTOR.id}`]: () => ({ ...MOTOR, isSample: true }) };

const pilots = (more: Record<string, Handler | Reply> = {}, permissions = PLANNER) => onChannels(new FakeApi({
  'GET /me': account({ permissions: permissions.map((permission) => ({ permission, facilityIds: null })) }),
  [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
  [`GET /orgs/${NORTH.id}/assets/${BOOSTER.id}`]: () => BOOSTER,
  [`GET /orgs/${NORTH.id}/assets/${MOTOR.id}`]: () => MOTOR,
  ...riskAnswers(),
  ...pilotAnswers(),
  ...more,
}));

/** Fills the form for the sensor at the bearing and eleven months. */
async function fillRun({ user }: Awaited<ReturnType<typeof openApp>>) {
  await chooseEntry(user, await screen.findByRole('button', { name: /^Sensor/ }), 'Bearing sensor, Motor temperature, Out of use');
  await user.type(screen.getByLabelText(/^First day/), '2026-01-01{Enter}');
  await user.type(screen.getByLabelText(/^Last day/), '2026-11-30{Enter}');
}

test('the health of an asset leads to its pilot runs, for a person who may start them', async () => {
  await openApp(`/assets/${MOTOR.id}/health`, pilots());

  expect(await screen.findByRole('link', { name: 'Pilot runs of the asset' })).toHaveAttribute('href', LIST);
});

test('without the right the health shows no way to the pilot runs', async () => {
  await openApp(`/assets/${MOTOR.id}/health`, pilots({}, READER));

  expect(await screen.findByRole('heading', { level: 1, name: 'Health: Pump motor' })).toBeVisible();
  expect(screen.queryByRole('link', { name: 'Pilot runs of the asset' })).not.toBeInTheDocument();
});

test('the list says of each run which sensor and days it had, and whether the data was enough', async () => {
  await openApp(LIST, pilots());

  expect(await screen.findByRole('heading', { level: 1, name: 'Pilot runs: Pump motor' })).toBeVisible();
  expect(screen.getByText(LIMITS)).toBeVisible();
  const links = await screen.findAllByRole('link', { name: 'Bearing sensor' });
  expect(links.map((link) => link.getAttribute('href')).slice(0, 2)).toEqual([`${LIST}/${WARNED.id}`, `${LIST}/${TOO_LITTLE.id}`]);
  const [, first, second] = within(screen.getByRole('table', { name: 'Runs so far' })).getAllByRole('row');
  expect(first).toHaveTextContent('Jan 1, 2026 to Nov 30, 2026');
  expect(first).toHaveTextContent('Has a result');
  expect(second).toHaveTextContent('Too little data');
  expect(second).toHaveTextContent('Former member');
  expect(screen.getByRole('link', { name: 'New pilot run' })).toHaveAttribute('href', NEW);
});

test('the page of the list stands in the address and goes to the server', async () => {
  const api = pilots();
  await openApp(`${LIST}?page=2`, api);

  await waitFor(() => expect(api.asked(`GET ${PILOTS}`).at(-1)).toContain('page=2'));
});

test('an asset without a run says so', async () => {
  await openApp(`/assets/${BOOSTER.id}/condition-pilots`, pilots());

  expect(await screen.findByText('No pilot run has been made for this asset yet.')).toBeVisible();
  expect(screen.queryByRole('table')).not.toBeInTheDocument();
});

test('a list that cannot be read shows the error and no empty text', async () => {
  await openApp(LIST, pilots({ [`GET ${PILOTS}`]: () => problem(403, 'auth.forbidden') }));

  await expectAlert('You are not allowed to do this.');
  expect(screen.queryByText('No pilot run has been made for this asset yet.')).not.toBeInTheDocument();
});

test('without the right the page says why it is empty and asks the server for nothing', async () => {
  const api = pilots({}, READER);
  await openApp(LIST, api);

  expect(await screen.findByText('Only a person who may manage work orders at this site can see and start pilot runs.')).toBeVisible();
  expect(screen.queryByRole('link', { name: 'New pilot run' })).not.toBeInTheDocument();
  expect(api.asked(`GET ${PILOTS}`)).toHaveLength(0);
});

test('a sample asset says why no run is possible and offers none', async () => {
  await openApp(LIST, pilots(SAMPLE));

  expect(await screen.findByText(MADE_UP)).toBeVisible();
  expect(screen.queryByRole('link', { name: 'New pilot run' })).not.toBeInTheDocument();
});

test('the address of a new run gives no form for a sample asset', async () => {
  await openApp(NEW, pilots(SAMPLE));

  expect(await screen.findByText(MADE_UP)).toBeVisible();
  expect(screen.queryByRole('button', { name: 'Start the pilot run' })).not.toBeInTheDocument();
});

test('a new run is sent with its sensor and its days', async () => {
  const api = pilots({ [`POST ${PILOTS}`]: () => Response.json(WARNED, { status: 201 }) });
  const app = await openApp(NEW, api);
  expect(await screen.findByRole('heading', { level: 1, name: 'New pilot run' })).toBeVisible();
  expect(screen.getByText(LIMITS)).toBeVisible();
  await fillRun(app);
  await app.user.click(screen.getByRole('button', { name: 'Start the pilot run' }));

  await waitFor(() => expect(api.sent(`POST ${PILOTS}`)).toEqual([{ channelId: TAKEN_OFF.channel.id, from: '2026-01-01', to: '2026-11-30' }]));
  await waitFor(() => expect(app.address()).toBe(`${LIST}/${WARNED.id}`));
});

test('an empty form names each missing field and sends nothing', async () => {
  const api = pilots();
  const { user } = await openApp(NEW, api);
  await user.click(await screen.findByRole('button', { name: 'Start the pilot run' }));

  await waitFor(() => expect(screen.getByLabelText(/^First day/)).toBeInvalid());
  expect(screen.getByLabelText(/^Last day/)).toBeInvalid();
  expect(api.sent(`POST ${PILOTS}`)).toHaveLength(0);
});

test('days that the server refuses are marked, and the choice of the sensor stays', async () => {
  const app = await openApp(NEW, pilots({ [`POST ${PILOTS}`]: () => problem(400, 'validation.failed', { errors: { to: ['invalid'] } }) }));
  await fillRun(app);
  await app.user.click(screen.getByRole('button', { name: 'Start the pilot run' }));

  await waitFor(() => expect(screen.getByLabelText(/^Last day/)).toBeInvalid());
  expect(screen.getByLabelText(/^First day/)).toBeValid();
  expect(screen.getByRole('button', { name: /^Sensor/ })).toHaveTextContent('Bearing sensor');
});

test('an asset without a sensor says that there is nothing to look back at', async () => {
  await openApp(`/assets/${BOOSTER.id}/condition-pilots/new`, pilots());

  expect(await screen.findByText('No channel of this asset has sensor values, so there is nothing to look back at.')).toBeVisible();
  expect(screen.queryByRole('button', { name: 'Start the pilot run' })).not.toBeInTheDocument();
});
