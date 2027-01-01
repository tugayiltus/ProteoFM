// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { BY_HAND, CHANNELS, CHOSEN, COUNTING, onChannels, REMOVED, SAMPLES, TAKEN } from '../../../test/channels';
import { FakeApi, problem } from '../../../test/fakeApi';
import { OTHER_SITE, TREE } from '../../../test/locations';
import { COLD_STORE, onMeasurements } from '../../../test/measurements';
import { BORA } from '../../../test/members';
import { CYCLES, METERS, onMeters } from '../../../test/meters';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { chooseEntry, listOf, rowOf } from '../../../test/queries';
import en from '../../i18n/locales/en.json';
import { LARGEST_ANSWER } from '../assets/RecordPicker';
import type { SampleResult } from './channels';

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
  await openApp('/channels', serverFor(['ViewLocations']).on({ [`GET ${CHANNELS}`]: () => problem(403, 'auth.forbidden') }));
  await expectAlert('You are not allowed to do this.');
});

test('a page full of meters still leaves room for the measurements', async () => {
  const items = Array.from({ length: LARGEST_ANSWER }, (_, index) => ({ ...CYCLES.meter, id: `meter-${index}`, name: `Counter ${index + 1}` }));
  const server = serverFor(PLANNER).on({ [`GET ${METERS}`]: () => ({ items, total: items.length }) });
  const app = await openApp('/channels/new', server);
  await app.user.click(await screen.findByRole('combobox', { name: /^Meter/ }));
  expect(await screen.findByRole('option', { name: 'Counter 1, cycles', hidden: true })).toBeInTheDocument();
  expect(screen.getByRole('option', { name: 'Cold store temperature, °C', hidden: true })).toBeInTheDocument();
});

test('a planner connects a machine to a meter', async () => {
  const server = serverFor(PLANNER).on({ [`POST ${CHANNELS}`]: () => COUNTING });
  const app = await openApp('/channels/new', server);
  await chooseEntry(app.user, await screen.findByRole('combobox', { name: /^Meter/ }), 'Pump cycles, cycles');
  await app.user.type(screen.getByRole('textbox', { name: /^Name(?! in)/ }), 'Pump controller');
  await chooseEntry(app.user, screen.getByRole('button', { name: /^What is measured/ }), 'Pieces');
  await chooseEntry(app.user, screen.getByRole('button', { name: /^Unit/ }), 'pcs');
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
  expect(await screen.findByRole('option', { name: /Cold store temperature/, hidden: true })).toBeInTheDocument();
  expect(screen.queryByRole('option', { name: /Old hours/, hidden: true })).not.toBeInTheDocument();
});

test('a wrong unit is refused at its field', async () => {
  const server = serverFor(PLANNER).on({
    [`POST ${CHANNELS}`]: () => problem(422, 'channel.unit_mismatch', { errors: { unit: ['channel.unit_mismatch'] } }),
  });
  const app = await openApp('/channels/new', server);
  await chooseEntry(app.user, await screen.findByRole('combobox', { name: /^Meter/ }), 'Pump cycles, cycles');
  await app.user.type(screen.getByRole('textbox', { name: /^Name(?! in)/ }), 'Pump controller');
  await chooseEntry(app.user, screen.getByRole('button', { name: /^What is measured/ }), 'Energy');
  await chooseEntry(app.user, screen.getByRole('button', { name: /^Unit/ }), 'kWh');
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
  await chooseEntry(app.user, screen.getByRole('button', { name: /^What is measured/ }), 'Pieces');
  await chooseEntry(app.user, screen.getByRole('button', { name: /^Unit/ }), 'pcs');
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
  await app.user.click(within(await screen.findByRole('alertdialog')).getByRole('button', { name: 'Load the current version' }));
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

test('another channel counts only after a reason, and the dialog says that two channels never count twice', async () => {
  const path = `${CHANNELS}/${BY_HAND.channel.id}/count`;
  let isChosen = false;
  const server = serverFor(PLANNER).on({
    [`GET ${CHANNELS}/${BY_HAND.channel.id}`]: () => (isChosen ? CHOSEN : BY_HAND),
    [`POST ${path}`]: () => {
      isChosen = true;
      return undefined;
    },
  });
  const app = await openApp(addressOf(BY_HAND), server);
  await app.user.click(await screen.findByRole('button', { name: 'Let this channel count' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Let this channel count' }));
  expect(dialog.getByText(/Two channels of one meter never count twice/)).toBeInTheDocument();
  await app.user.click(dialog.getByRole('button', { name: 'Let this channel count' }));
  expect(server.sent(`POST ${path}`)).toEqual([]);
  await app.user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'The sensor is broken');
  await app.user.click(dialog.getByRole('button', { name: 'Let this channel count' }));
  await waitFor(() => expect(server.sent(`POST ${path}`)).toEqual([{ version: 2, reason: 'The sensor is broken' }]));
  const chosen = await rowOf('Cycles by hand');
  expect(chosen.getByText('The sensor is broken')).toBeInTheDocument();
  expect(chosen.getByText(BORA.displayName)).toBeInTheDocument();
  expect((await rowOf('Pump controller')).getByText('First channel of the meter')).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Let this channel count' })).not.toBeInTheDocument();
  await waitFor(() => expect(screen.getByRole('heading', { level: 1 })).toHaveFocus());
});

test('a refusal of the choice stands in the dialog', async () => {
  const server = serverFor(PLANNER).on({
    [`POST ${CHANNELS}/${BY_HAND.channel.id}/count`]: () => problem(409, 'channel.counts_already'),
  });
  const app = await openApp(addressOf(BY_HAND), server);
  await app.user.click(await screen.findByRole('button', { name: 'Let this channel count' }));
  const dialog = within(await screen.findByRole('dialog', { name: 'Let this channel count' }));
  await app.user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'The sensor is broken');
  await app.user.click(dialog.getByRole('button', { name: 'Let this channel count' }));
  await expectAlert(en.problem.channel_counts_already);
});

test('a channel that needs a reset leads a planner to the meter', async () => {
  const waiting = { ...COUNTING, needsReset: true };
  const server = serverFor(PLANNER).on({ [`GET ${CHANNELS}/${COUNTING.channel.id}`]: () => waiting });
  await openApp(addressOf(COUNTING), server);
  expect(await screen.findByText('The counter shows less than its last reading')).toBeInTheDocument();
  expect(screen.getByRole('link', { name: 'Enter the reset at the meter' })).toHaveAttribute('href', `/meters/${CYCLES.meter.id}`);
});

test('a person who may only look sees the choices, but cannot change them', async () => {
  await openApp(addressOf(BY_HAND), serverFor(TECHNICIAN));
  expect(await screen.findByRole('heading', { name: 'Which channel counts' })).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Let this channel count' })).not.toBeInTheDocument();
});

test('an example is checked in words, a wrong unit too, and nothing is stored', async () => {
  const path = `${CHANNELS}/${COUNTING.channel.id}/samples/check`;
  const results: SampleResult[] = [
    { ...TAKEN, index: 0 },
    { ...TAKEN, index: 1, outcome: 'Refused', reason: 'WrongUnit', meterValue: null, meterUnit: null },
  ];
  const server = serverFor(PLANNER).on({
    [`POST ${path}`]: (body: unknown) => {
      const items = results.slice(0, (body as { samples: unknown[] }).samples.length);
      return { stored: 1, repeated: 0, conflicts: 0, refused: items.length - 1, items };
    },
  });
  const app = await openApp(addressOf(COUNTING), server);
  expect(await screen.findByRole('textbox', { name: /^Name in the system/ })).toHaveValue('pump.cycles');
  await app.user.type(screen.getByRole('spinbutton', { name: /^Reading/ }), '41500');
  await app.user.click(screen.getByRole('button', { name: 'Check the value' }));
  const table = await screen.findByRole('table', { name: 'What would happen' });
  expect(within(table).getByText('The value would be taken')).toBeInTheDocument();
  expect(screen.getAllByText('This was only a check. Nothing was stored.')[0]).toBeInTheDocument();
  const unit = screen.getByRole('textbox', { name: /^Unit/ });
  await app.user.clear(unit);
  await app.user.type(unit, 'kWh');
  await app.user.click(screen.getByRole('button', { name: 'Check the value' }));
  expect(await screen.findByText('The value would be refused')).toBeInTheDocument();
  expect(screen.getByText('The unit is not the one of the channel.')).toBeInTheDocument();
  expect(server.sent(`POST ${path}`).at(-1)).toMatchObject({
    samples: [{ channel: 'pump.cycles', value: 41_500, unit: 'pcs', quality: 'Good' }, { value: 41_500, unit: 'kWh' }],
  });
  await app.user.click(screen.getByRole('button', { name: 'Start again' }));
  expect(screen.queryByText('The value would be refused')).not.toBeInTheDocument();
  await waitFor(() => expect(screen.getByRole('button', { name: 'Check the value' })).toHaveFocus());
});

test.each([
  ['ByHand', 'People read this meter by hand', 'Enter the readings at the meter. There is nothing to connect.'],
  ['OutOfUse', 'The channel is out of use', 'Put the channel in use again before it can take values.'],
  ['NoConnection', 'No open connection belongs to this system', 'Open a connection with the same system name, or correct the system of a new channel.'],
  ['MissingScope', 'The connection may not send values of sensors', 'Open a new connection that may send values of sensors.'],
  ['MissingSite', 'The connection does not include the site of the meter', 'Open a new connection that includes this site.'],
  ['NoSample', 'The connection is ready, but no value has come yet', 'Start the source, and compare the name in the system with this channel.'],
  ['Silent', 'The source has gone silent', 'Check the power and the network of the source on site.'],
  ['Working', 'The connection works', 'Nothing to do. The values arrive in time.'],
] as const)('the test of a connection says %s in words, with the next step', async (state, title, next) => {
  const route = `GET ${CHANNELS}/${COUNTING.channel.id}/connection`;
  const server = serverFor(PLANNER).on({ [route]: () => ({ state, lastSampleAt: null, lastReceivedAt: null }) });
  const app = await openApp(addressOf(COUNTING), server);
  const button = await screen.findByRole('button', { name: 'Test the connection' });
  expect(screen.getByText('The connection only reads values. It never sends a command to a machine.')).toBeInTheDocument();
  expect(server.asked(route)).toEqual([]);
  await app.user.click(button);
  expect((await screen.findAllByText(title))[0]).toBeInTheDocument();
  expect(screen.getAllByText(next)[0]).toBeInTheDocument();
});

test('readings by hand have no example to check, and a person who may only look has no test', async () => {
  await openApp(addressOf(BY_HAND), serverFor(PLANNER));
  expect(await screen.findByRole('button', { name: 'Test the connection' })).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Check the value' })).not.toBeInTheDocument();
});

test('a person who may only look can neither check nor test', async () => {
  await openApp(addressOf(COUNTING), serverFor(TECHNICIAN));
  expect(await screen.findByRole('heading', { name: 'Which channel counts' })).toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Test the connection' })).not.toBeInTheDocument();
  expect(screen.queryByRole('button', { name: 'Check the value' })).not.toBeInTheDocument();
});

test('the samples name their quality in words, and the filter stands in the address', async () => {
  const route = `GET ${CHANNELS}/${COUNTING.channel.id}/samples`;
  const app = await openApp(`${addressOf(COUNTING)}?page=2`, serverFor(TECHNICIAN).on({ [route]: () => ({ items: SAMPLES, total: 60 }) }));
  const table = within(await screen.findByRole('table', { name: 'Values of the source' }));
  expect(table.getByText('Good')).toBeInTheDocument();
  expect(table.getByText('Uncertain')).toBeInTheDocument();
  expect(table.getByText('Bad')).toBeInTheDocument();
  await choose(app, /^Quality/, 'Uncertain');
  await waitFor(() => expect(app.address()).toBe(`${addressOf(COUNTING)}?quality=Uncertain`));
});

test('the filter of the address reaches the server, and no value says so', async () => {
  const route = `GET ${CHANNELS}/${COUNTING.channel.id}/samples`;
  const server = serverFor(TECHNICIAN).on({ [route]: () => ({ items: [], total: 0 }) });
  await openApp(`${addressOf(COUNTING)}?quality=Bad`, server);
  expect(await screen.findByText('No values with this choice.')).toBeInTheDocument();
  expect(server.asked(route).at(-1)).toContain('quality=Bad');
});

test('samples that cannot be read say so, and the channel stays', async () => {
  const server = serverFor(TECHNICIAN).on({ [`GET ${CHANNELS}/${COUNTING.channel.id}/samples`]: () => problem(403, 'auth.forbidden') });
  await openApp(addressOf(COUNTING), server);
  await expectAlert('You are not allowed to do this.');
  expect(screen.getByRole('heading', { level: 1, name: 'Pump controller' })).toBeInTheDocument();
});
