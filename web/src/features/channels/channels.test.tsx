// @vitest-environment jsdom
import { screen, waitFor } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { BY_HAND, CHANNELS, COUNTING, onChannels, REMOVED } from '../../../test/channels';
import { FakeApi, problem } from '../../../test/fakeApi';
import { OTHER_SITE, TREE } from '../../../test/locations';
import { COLD_STORE, onMeasurements } from '../../../test/measurements';
import { CYCLES, onMeters } from '../../../test/meters';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { chooseEntry, listOf, rowOf } from '../../../test/queries';

const PLANNER = ['ViewLocations', 'ViewTeams', 'ViewAssets', 'ViewWorkOrders', 'ManageWorkOrders'] as const;
const TECHNICIAN = ['ViewLocations', 'ViewAssets'] as const;
const may = (permissions: readonly (typeof PLANNER)[number][]) => (
  account({ permissions: permissions.map((permission) => ({ permission, facilityIds: null })) })
);

const serverFor = (permissions: readonly (typeof PLANNER)[number][]) => onChannels(onMeasurements(onMeters(new FakeApi({
  'GET /me': may(permissions),
  [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
}))));

type App = Awaited<ReturnType<typeof openApp>>;
const choose = async ({ user }: App, name: RegExp, option: string) => {
  const field = await screen.findByRole('combobox', { name });
  await user.click(field);
  await user.click(await listOf(field).findByRole('option', { name: option, hidden: true }));
};

const addressOf = ({ channel: { id } }: typeof COUNTING) => `/channels/${id}`;

test('the list names meter, place, source and unit, and says in words whether a channel is silent', async () => {
  const server = serverFor(PLANNER);
  await openApp('/channels', server);
  const counting = await rowOf('Pump controller');
  expect(counting.getByRole('link', { name: 'Pump controller' })).toHaveAttribute('href', addressOf(COUNTING));
  expect(counting.getByRole('link', { name: 'Pump cycles' })).toHaveAttribute('href', `/meters/${CYCLES.meter.id}`);
  expect(counting.getByText('Counts for the meter')).toBeInTheDocument();
  expect(counting.getByText('Machine')).toBeInTheDocument();
  expect(counting.getByText('pcs')).toBeInTheDocument();
  expect(counting.getByText('Sends its values')).toBeInTheDocument();
  const silent = await rowOf('Cold store sensor');
  expect(silent.getByText('Silent')).toBeInTheDocument();
  expect(silent.getByRole('link', { name: COLD_STORE.measurement.name })).toHaveAttribute('href', `/measurements/${COLD_STORE.measurement.id}`);
  const byHand = await rowOf('Cycles by hand');
  expect(byHand.getByText('Read by hand')).toBeInTheDocument();
  expect(byHand.getByText('Only to compare')).toBeInTheDocument();
  expect((await rowOf('Old sensor')).getByText('Out of use')).toBeInTheDocument();
  expect(screen.getByRole('link', { name: 'New channel' })).toHaveAttribute('href', '/channels/new');
});

test('the site in the address limits the list, and an empty list says so', async () => {
  const server = serverFor(TECHNICIAN).on({ [`GET ${CHANNELS}`]: () => ({ items: [], total: 0 }) });
  await openApp(`/channels?site=${OTHER_SITE.id}`, server);
  expect(await screen.findByRole('heading', { name: 'No channels found' })).toBeInTheDocument();
  expect(server.asked(`GET ${CHANNELS}`).at(-1)).toContain(`facilityId=${OTHER_SITE.id}`);
  expect(screen.queryByRole('link', { name: 'New channel' })).not.toBeInTheDocument();
});

test('a person without the right to see assets does not get the pages', async () => {
  await openApp('/channels', serverFor(['ViewLocations']).on({ [`GET ${CHANNELS}`]: () => problem(403, 'forbidden') }));
  await expectAlert('You are not allowed to do this.');
});

test('a planner connects a machine to a meter', async () => {
  const server = serverFor(PLANNER).on({ [`POST ${CHANNELS}`]: () => COUNTING });
  const app = await openApp('/channels/new', server);
  await chooseEntry(app.user, await screen.findByRole('combobox', { name: /^Meter/ }), 'Pump cycles, cycles');
  await app.user.type(screen.getByRole('textbox', { name: /^Name(?! in)/ }), 'Pump controller');
  await choose(app, /^What is measured/, 'Pieces');
  await choose(app, /^Unit/, 'pcs');
  await app.user.type(screen.getByRole('textbox', { name: /^System/ }), 'plant-control');
  await app.user.type(screen.getByRole('textbox', { name: /^Name in the system/ }), 'pump.cycles');
  await app.user.click(screen.getByRole('checkbox', { name: /^Submeter/ }));
  await app.user.click(screen.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(app.address()).toBe(addressOf(COUNTING)));
  expect(server.sent(`POST ${CHANNELS}`)).toEqual([{
    meterId: CYCLES.meter.id, name: 'Pump controller', quantity: 'Pieces', unit: 'pcs', source: 'Machine', sourceSystem: 'plant-control',
    key: 'pump.cycles', expectedSeconds: 900, isSubmeter: true,
  }]);
});

test('a meter that is out of use cannot get a channel, and a measurement can', async () => {
  const app = await openApp('/channels/new', serverFor(PLANNER));
  await app.user.click(await screen.findByRole('combobox', { name: /^Meter/ }));
  expect(await screen.findByRole('option', { name: /Cold store temperature/ })).toBeInTheDocument();
  expect(screen.queryByRole('option', { name: /Old hours/ })).not.toBeInTheDocument();
});

test('a wrong unit is refused at its field', async () => {
  const server = serverFor(PLANNER).on({
    [`POST ${CHANNELS}`]: () => problem(422, 'channel.unit_mismatch', { errors: { unit: ['channel.unit_mismatch'] } }),
  });
  const app = await openApp('/channels/new', server);
  await chooseEntry(app.user, await screen.findByRole('combobox', { name: /^Meter/ }), 'Pump cycles, cycles');
  await app.user.type(screen.getByRole('textbox', { name: /^Name(?! in)/ }), 'Pump controller');
  await choose(app, /^What is measured/, 'Energy');
  await choose(app, /^Unit/, 'kWh');
  await app.user.type(screen.getByRole('textbox', { name: /^System/ }), 'plant-control');
  await app.user.type(screen.getByRole('textbox', { name: /^Name in the system/ }), 'pump.cycles');
  await app.user.click(screen.getByRole('button', { name: 'Save' }));
  expect((await screen.findAllByText('This unit does not fit the quantity and the unit of the meter.'))[0]).toBeInTheDocument();
  expect(app.address()).toBe('/channels/new');
});

test('readings by hand need no system, no name in it and no time', async () => {
  const server = serverFor(PLANNER).on({ [`POST ${CHANNELS}`]: () => BY_HAND });
  const app = await openApp('/channels/new', server);
  await chooseEntry(app.user, await screen.findByRole('combobox', { name: /^Meter/ }), 'Pump cycles, cycles');
  await app.user.type(screen.getByRole('textbox', { name: /^Name(?! in)/ }), 'Cycles by hand');
  await choose(app, /^What is measured/, 'Pieces');
  await choose(app, /^Unit/, 'pcs');
  await choose(app, /^Source/, 'Readings by hand');
  expect(screen.queryByRole('textbox', { name: /^System/ })).not.toBeInTheDocument();
  await app.user.click(screen.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(server.sent(`POST ${CHANNELS}`)).toEqual([{
    meterId: CYCLES.meter.id, name: 'Cycles by hand', quantity: 'Pieces', unit: 'pcs', source: 'Manual', sourceSystem: null, key: null,
    expectedSeconds: null, isSubmeter: false,
  }]));
});

test('a planner changes the time between two values, but not the meter, the source or the unit', async () => {
  const path = `${CHANNELS}/${COUNTING.channel.id}`;
  const server = serverFor(PLANNER).on({ [`PUT ${path}`]: undefined });
  const app = await openApp(`${addressOf(COUNTING)}/edit`, server);
  const every = await screen.findByRole('spinbutton', { name: /^Time between two values/ });
  expect(every).toHaveValue('15');
  expect(screen.queryByRole('combobox', { name: /^Meter/ })).not.toBeInTheDocument();
  await app.user.clear(every);
  await app.user.type(every, '5');
  await app.user.tab();
  await app.user.click(screen.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(server.sent(`PUT ${path}`)).toEqual([{
    version: 5, name: 'Pump controller', expectedSeconds: 300, isSubmeter: false, isActive: true,
  }]));
});

test('a time out of the limits is refused at its field and is not sent', async () => {
  const path = `${CHANNELS}/${COUNTING.channel.id}`;
  const server = serverFor(PLANNER).on({ [`PUT ${path}`]: undefined });
  const app = await openApp(`${addressOf(COUNTING)}/edit`, server);
  const every = await screen.findByRole('spinbutton', { name: /^Time between two values/ });
  await app.user.clear(every);
  await app.user.type(every, '44641');
  await app.user.tab();
  await app.user.click(screen.getByRole('button', { name: 'Save' }));
  expect((await screen.findAllByText('Check this value.'))[0]).toBeInTheDocument();
  expect(server.sent(`PUT ${path}`)).toEqual([]);
});

test('a change of somebody else is not overwritten', async () => {
  const path = `${CHANNELS}/${COUNTING.channel.id}`;
  const server = serverFor(PLANNER).on({ [`PUT ${path}`]: () => problem(409, 'version.conflict') });
  const app = await openApp(`${addressOf(COUNTING)}/edit`, server);
  await app.user.type(await screen.findByRole('textbox', { name: /^Name(?! in)/ }), ' 2');
  await app.user.click(screen.getByRole('button', { name: 'Save' }));
  await expectAlert('Someone else has changed this in the meantime.');
  await app.user.click(screen.getByRole('button', { name: 'Load the current version' }));
  await waitFor(() => expect(screen.getByRole('textbox', { name: /^Name(?! in)/ })).toHaveValue('Pump controller'));
});

test('the page of a channel names its source and its time in words', async () => {
  await openApp(addressOf(COUNTING), serverFor(TECHNICIAN));
  expect(await screen.findByRole('heading', { level: 1, name: 'Pump controller' })).toBeInTheDocument();
  expect(screen.getByText('15 minutes')).toBeInTheDocument();
  expect(screen.getByText('pump.cycles')).toBeInTheDocument();
  expect(screen.queryByRole('link', { name: 'Edit' })).not.toBeInTheDocument();
});

test('the page of a submeter out of use says both', async () => {
  await openApp(addressOf(REMOVED), serverFor(PLANNER));
  expect(await screen.findByText('Out of use')).toBeInTheDocument();
  expect(screen.getByText('Only to compare, submeter')).toBeInTheDocument();
});
