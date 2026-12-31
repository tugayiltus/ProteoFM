// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { alertText, expectAlert } from '../../../test/alerts';
import { BOOSTER, MOTOR } from '../../../test/assets';
import { onChannels, TAKEN_OFF } from '../../../test/channels';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { NOTHING_FOUND, pilotAnswers, PILOTS, TOO_LITTLE, WARNED } from '../../../test/pilots';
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

const addressOf = ({ id }: typeof WARNED) => `${LIST}/${id}`;
const table = (name: string) => screen.findByRole('table', { name });
/** What one table says in the row of a name, without that name. */
async function valuesOf(name: string, first: string) {
  const row = within(await table(name)).getByText(first).closest('tr');
  return within(row as HTMLElement).getAllByRole('cell').slice(1).map((cell) => cell.textContent);
}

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

test('a run says first what was looked at, and then what came out', async () => {
  await openApp(addressOf(WARNED), pilots());

  expect(await screen.findByRole('heading', { level: 1, name: 'Pilot run: Bearing sensor' })).toBeVisible();
  expect(screen.getByText(LIMITS)).toBeVisible();
  const parts = ['What was looked at', 'How complete the values were', 'What came out'];
  const headings = (await screen.findAllByRole('heading', { level: 2 })).map((heading) => heading.textContent);
  expect(headings.filter((heading) => parts.includes(heading))).toEqual(parts);
  expect(screen.getByText('Jan 1, 2026 to Nov 30, 2026')).toBeVisible();
  expect(screen.getByText('Day before a failure against normal days, version 1')).toBeVisible();
  expect(screen.getByText(/never used for learning$/)).toBeVisible();
});

test('false alarms and missed failures stand beside the failures that were found', async () => {
  await openApp(addressOf(WARNED), pilots());
  const figures = 'Figures of the test part';

  expect(await valuesOf(figures, 'Failures in the test part')).toEqual(['5', '5']);
  expect(await valuesOf(figures, 'False alarms')).toEqual(['6', '9']);
  expect(await valuesOf(figures, 'False alarms per 30 days')).toEqual(['1.8', '2.7']);
  expect(await valuesOf(figures, 'Missed')).toEqual(['1', '3']);
  expect(await valuesOf(figures, 'Found before they happened')).toEqual(['2', '0']);
  expect(await valuesOf(figures, 'Not judged, no values before them')).toEqual(['2', '2']);
  expect(await valuesOf(figures, 'Alarms not decided yet')).toEqual(['1', '0']);
  expect(await valuesOf(figures, 'Shortest time from alarm to failure')).toEqual(['11 hr', 'None found']);
  expect(await valuesOf(figures, 'Median time from alarm to failure')).toEqual(['20.5 hr', 'None found']);
});

test('the limit alarm is named a comparison and never a result of the method', async () => {
  await openApp(addressOf(WARNED), pilots());

  const heads = within(await table('Figures of the test part')).getAllByRole('columnheader').map((head) => head.textContent);
  expect(heads).toEqual(['Figure', 'Method of the pilot', 'Limit alarm, to compare']);
  expect(screen.getByText(/^The method warns when .*The limit alarm of the channel stands beside it only to compare\./)).toBeVisible();
});

test('the run says how much of the signal was there and where the longest gaps are', async () => {
  await openApp(addressOf(WARNED), pilots());

  expect(await screen.findByText('92.4%')).toBeVisible();
  expect(screen.getByText('88.1%')).toBeVisible();
  const [, first, second] = within(screen.getByRole('table', { name: 'Longest gaps' })).getAllByRole('row');
  expect(first).toHaveTextContent('6 days');
  expect(second).toHaveTextContent('9 hours');
});

test('without a result the run says what was needed and shows no figure in its place', async () => {
  await openApp(addressOf(TOO_LITTLE), pilots());
  const missing = 'What was missing';

  expect(await valuesOf(missing, 'Failures in the learning part')).toEqual(['1', '3']);
  expect(await valuesOf(missing, 'Failures in the test part')).toEqual(['0', '2']);
  // Rounded to 50 % it would say that enough was there.
  expect(await valuesOf(missing, 'Hours with sensor values')).toEqual(['49.7%', '50%']);
  expect(screen.getByText(/^There is too little data for a result\./)).toBeVisible();
  expect(screen.queryByRole('table', { name: 'Figures of the test part' })).not.toBeInTheDocument();
  for (const text of ['False alarms', 'Missed', 'What the method learned']) {
    expect(screen.queryByText(text)).not.toBeInTheDocument();
  }
});

test('a run without repairs says that the rights of the person kept them out', async () => {
  await openApp(addressOf(TOO_LITTLE), pilots());

  expect(await screen.findByText('Repairs did not enter this run, because the person who started it may not see work orders.')).toBeVisible();
  expect(screen.getByText('Former member')).toBeVisible();
});

test('a method that finds nothing in the sensor says so, without figures', async () => {
  await openApp(addressOf(NOTHING_FOUND), pilots());

  expect(await screen.findByText(/^Before the failures the values were as on normal days\./)).toBeVisible();
  expect(screen.getByText(/^The channel had no fixed limit in the test part/)).toBeVisible();
  expect(screen.queryByRole('table', { name: 'Figures of the test part' })).not.toBeInTheDocument();
  expect(screen.queryByText(/^Repairs did not enter this run/)).not.toBeInTheDocument();
});

test('the interval proposals are the only way from a run to a plan', async () => {
  await openApp(addressOf(WARNED), pilots());

  expect(await screen.findByText(/^A pilot run leads to no plan by itself\./)).toBeVisible();
  expect(screen.getByRole('link', { name: 'Interval proposals of this asset' })).toHaveAttribute('href', `/reliability/intervals?asset=${MOTOR.id}`);
});

test('a run that is not there shows the error and no figure', async () => {
  await openApp(addressOf(WARNED), pilots({ [`GET ${PILOTS}/${WARNED.id}`]: () => problem(404, 'not_found') }));

  await waitFor(() => expect(alertText()).not.toBe(''));
  expect(screen.getByRole('heading', { level: 1, name: 'Pilot run' })).toBeVisible();
  expect(screen.queryByRole('table')).not.toBeInTheDocument();
});

test('without the right a run is not even asked for', async () => {
  const api = pilots({}, READER);
  await openApp(addressOf(WARNED), api);

  expect(await screen.findByText('Only a person who may manage work orders at this site can see and start pilot runs.')).toBeVisible();
  expect(api.asked(`GET ${PILOTS}/${WARNED.id}`)).toHaveLength(0);
});

test('a run that is there already leads to the list, which is read again', async () => {
  const api = pilots({ [`POST ${PILOTS}`]: () => problem(409, 'condition_pilot.exists') });
  const app = await openApp(NEW, api);
  await fillRun(app);
  await app.user.click(screen.getByRole('button', { name: 'Start the pilot run' }));

  await expectAlert('A pilot run with this sensor, these days and the same data is there already.');
  await app.user.click(screen.getByRole('link', { name: 'See the pilot runs' }));
  expect(await screen.findByRole('table', { name: 'Runs so far' })).toBeVisible();
  expect(app.address()).toBe(LIST);
  expect(api.asked(`GET ${PILOTS}`).length).toBeGreaterThan(0);
});

test('a channel without sensor values is refused at its field, and the days stay', async () => {
  const app = await openApp(NEW, pilots({ [`POST ${PILOTS}`]: () => problem(409, 'condition_pilot.no_signal') }));
  await fillRun(app);
  await app.user.click(screen.getByRole('button', { name: 'Start the pilot run' }));

  expect((await screen.findAllByText('This channel has no sensor values. Choose another one.'))[0]).toBeVisible();
  expect(screen.queryByRole('link', { name: 'See the pilot runs' })).not.toBeInTheDocument();
  expect(screen.getByLabelText(/^First day/)).not.toHaveValue('');
  expect(app.address()).toBe(NEW);
});
