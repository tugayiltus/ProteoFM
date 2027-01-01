// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { ASSETS, BOOSTER, itemOf } from '../../../test/assets';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { BUILDING, details, FLOOR, SITE, TREE } from '../../../test/locations';
import {
  ALARM, COLD_STORE, LIMIT, MEASUREMENTS, OLD_LIGHT, onMeasurements, PRESSURE, READINGS, REFUSED, SERIES, THERMOMETER, WAITING,
} from '../../../test/measurements';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { chooseEntry, listOf, rowOf } from '../../../test/queries';
import { NIGHT, TEAMS } from '../../../test/teams';
import { enterNoTime, expectUnreadRefused } from '../../../test/unreadTime';
import { INSPECTION, WORK_TYPES } from '../../../test/workCatalog';

const ORG = `/orgs/${NORTH.id}`;
const ONE = `${MEASUREMENTS}/${COLD_STORE.measurement.id}`;
const PLANNER = ['ViewLocations', 'ViewTeams', 'ViewAssets', 'ViewWorkOrders', 'ManageWorkOrders'] as const;
const TECHNICIAN = ['ViewLocations', 'ViewAssets'] as const;
const may = (permissions: readonly (typeof PLANNER)[number][]) => (
  account({ permissions: permissions.map((permission) => ({ permission, facilityIds: null })) })
);

const measurements = (more: Record<string, Handler | Reply> = {}) => onMeasurements(new FakeApi({
  'GET /me': may(PLANNER),
  [`GET ${ORG}/locations/tree`]: () => TREE,
  [`GET ${ORG}/work-types`]: () => ({ items: WORK_TYPES, total: WORK_TYPES.length }),
  [`GET ${ORG}/assets`]: () => ({ items: ASSETS.map(itemOf), total: ASSETS.length }),
  [`GET ${ORG}/assets/${BOOSTER.id}`]: () => BOOSTER,
  [`GET ${ORG}/teams`]: () => ({ items: TEAMS, total: TEAMS.length }),
})).on(more);

type App = Awaited<ReturnType<typeof openApp>>;
const press = async ({ user }: App, name: string | RegExp) => user.click(await screen.findByRole('button', { name }));
const pageOf = ({ measurement }: { measurement: { id: string } }) => `/measurements/${measurement.id}`;
const save = async ({ user }: App, name = 'Save') => user.click(within(screen.getByRole('dialog')).getByRole('button', { name }));
const closed = () => waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
const choose = async ({ user }: App, field: HTMLElement, option: string) => {
  await user.click(field);
  await user.click(await listOf(field).findByRole('option', { name: option, hidden: true }));
};
const chart = () => screen.findByRole('img', { name: /^Chart of Cold store temperature/ });

test('the list shows the present value with its unit, and says in words what is wrong', async () => {
  await openApp('/measurements', measurements());

  const cold = await rowOf(COLD_STORE.measurement.name);
  expect(cold.getByText('9.1 °C')).toBeVisible();
  expect(cold.getByText('Alarm')).toBeVisible();
  expect(cold.getByText('1 reading waits for a decision')).toBeVisible();
  expect(cold.getByRole('link', { name: FLOOR.name })).toHaveAttribute('href', `/locations/${FLOOR.id}`);
  const pressure = await rowOf(PRESSURE.measurement.name);
  expect(pressure.getByText('No reading yet')).toBeVisible();
  expect(pressure.getByText('Reading is late')).toBeVisible();
  expect(pressure.getByRole('link', { name: BOOSTER.name })).toHaveAttribute('href', `/assets/${BOOSTER.id}`);
  expect((await rowOf(OLD_LIGHT.measurement.name)).getByText('Inactive')).toBeVisible();
});

test('the list asks the server for alarms, for one kind and for the days of the readings, and the address keeps them', async () => {
  const server = measurements();
  const app = await openApp('/measurements?from=2026-12-01&to=2026-12-02', server);
  await rowOf(COLD_STORE.measurement.name);
  await app.user.click(screen.getByRole('checkbox', { name: 'Only open alarms' }));
  await choose(app, screen.getByRole('button', { name: 'What is measured Everything' }), 'Pressure');

  await waitFor(() => expect(Object.fromEntries(new URLSearchParams(server.asked(`GET ${MEASUREMENTS}`).at(-1)))).toEqual({
    // The days are those of the organization, and the last one belongs to them.
    kind: 'Pressure', alarm: 'true', readFrom: '2026-11-30T21:00:00.000Z', readTo: '2026-12-02T21:00:00.000Z', page: '1', pageSize: '25',
  }));
  expect(app.address()).toContain('alarm=yes');
});

test('a list that cannot be read says why', async () => {
  await openApp('/measurements', measurements({ [`GET ${MEASUREMENTS}`]: () => problem(403, 'auth.forbidden') }));

  await expectAlert('You are not allowed to do this.');
});

test('the page shows the open alarm with its work, the limits of now, the device and the place', async () => {
  await openApp(pageOf(COLD_STORE), measurements());

  expect(await screen.findByRole('heading', { level: 1, name: COLD_STORE.measurement.name })).toBeVisible();
  expect(screen.getByText(/^9\.1 °C, since /)).toBeVisible();
  expect(screen.getAllByRole('link', { name: '2026-00081' })[0]).toHaveAttribute('href', `/work-orders/${ALARM.work?.id}`);
  expect(screen.getAllByText('Below 2 °C or above 8 °C')[0]).toBeVisible();
  expect(screen.getAllByRole('link', { name: 'Thermometer' })[0]).toHaveAttribute('href', `/assets/${THERMOMETER.id}`);
  expect(screen.getByRole('link', { name: FLOOR.name })).toHaveAttribute('href', `/locations/${FLOOR.id}`);
  expect(screen.getByText('1 reading waits for a decision')).toBeVisible();
});

test('a measurement without a reading shows the work that asks for one, and that it has no limits', async () => {
  await openApp(pageOf(PRESSURE), measurements());

  expect((await screen.findAllByText('No reading yet'))[0]).toBeVisible();
  expect(screen.getByText('Overdue')).toBeVisible();
  expect(screen.getByRole('link', { name: '2026-00082' })).toBeVisible();
  expect(screen.getAllByText('No limits yet')[0]).toBeVisible();
  expect(await screen.findByText('A chart needs at least two readings in this time.')).toBeVisible();
});

test('the chart marks what is outside with a cross, draws each limit for its own time, and leaves a gap where nobody measured', async () => {
  await openApp(pageOf(COLD_STORE), measurements());

  const drawing = await chart();
  expect(drawing).toHaveAccessibleName(/with 3 readings .* Lowest 5 °C, highest 9\.1 °C, last 9\.1 °C\./);
  expect(drawing.querySelectorAll('circle')).toHaveLength(2);
  expect(drawing.querySelectorAll('path[stroke="var(--color-text-error)"]')).toHaveLength(1);
  // One line of the old version, and the lower and the upper one of the version of now.
  expect(drawing.querySelectorAll('path[stroke-dasharray]')).toHaveLength(3);
  expect(drawing.querySelectorAll('polyline')).toHaveLength(2);
  // The same in words, for everybody who does not see the drawing.
  expect(screen.getByText('1 reading in the chart is outside its limits.')).toBeVisible();
  expect(screen.getByText('The line has a gap where no reading came for more than 14 days.')).toBeVisible();
});

test('another period asks the server again, and a chart that is too full says so', async () => {
  const route = `GET ${ONE}/series`;
  const server = measurements({ [route]: () => ({ ...SERIES, isCut: true }) });
  const app = await openApp(pageOf(COLD_STORE), server);
  expect(await screen.findByText(/^There are too many readings\./)).toBeVisible();
  expect(server.asked(route)).toEqual(['']);

  await app.user.type(screen.getByLabelText(/^Read from/), '2026-12-01{Enter}');
  await waitFor(() => expect(new URLSearchParams(server.asked(route).at(-1)).get('from')).toBe('2026-11-30T21:00:00.000Z'));
});

test('the history keeps every reading, and a refused one stays with its reason', async () => {
  await openApp(pageOf(COLD_STORE), measurements());

  const table = await screen.findByRole('table', { name: 'Readings' });
  expect(within(table).getAllByRole('row')).toHaveLength(READINGS.length + 1);
  const row = within(within(table).getByText('40 °C').closest('tr') as HTMLElement);
  expect(row.getByText('Refused, does not count')).toBeVisible();
  expect(row.getByText('The calibration of the device had ended.')).toBeVisible();
  expect(row.getByText('The thermometer lay in the sun.')).toBeVisible();
  // Only the reading that waits can be decided.
  expect(within(table).getAllByRole('button', { name: /^(Accept|Refuse) / })).toHaveLength(2);
});

test('an alarm shows its first value, and the open one is a word', async () => {
  await openApp(pageOf(COLD_STORE), measurements());

  const table = await screen.findByRole('table', { name: 'Alarms' });
  const [, open, ended] = within(table).getAllByRole('row');
  expect(within(open as HTMLElement).getByText('9.1 °C')).toBeVisible();
  expect(within(open as HTMLElement).getByRole('link', { name: '2026-00081' })).toBeVisible();
  expect(within(ended as HTMLElement).getByText('11.5 °C')).toBeVisible();
  expect(within(ended as HTMLElement).queryByText('Open')).toBeNull();
});

test('a technician enters a reading for the work that asked for it, but finds nothing to manage', async () => {
  const route = `POST ${MEASUREMENTS}/${PRESSURE.measurement.id}/readings`;
  const server = measurements({ 'GET /me': may(TECHNICIAN), [route]: () => ({ readingId: WAITING.id, isRepeated: false, reviewReason: null, details: PRESSURE }) });
  const app = await openApp(pageOf(PRESSURE), server);
  await press(app, 'Enter a reading');
  expect(screen.queryByRole('button', { name: 'Set new limits' })).toBeNull();
  expect(screen.queryByRole('link', { name: 'Edit' })).toBeNull();
  expect(within(screen.getByRole('dialog')).getByText('At most 2 decimals. Nothing is rounded.')).toBeVisible();

  await app.user.type(screen.getByRole('spinbutton', { name: /^Reading/ }), '4.25');
  await choose(app, screen.getByRole('combobox', { name: /^Read during a work order/ }), '2026-00082 · Assigned');
  await save(app);
  await closed();
  expect(server.sent(route)).toEqual([
    { value: 4.25, unit: 'bar', observedAt: null, workOrderId: PRESSURE.readingWork?.id, origin: null, externalId: null },
  ]);
});

test('a technician sees a reading that waits, but not the decision about it', async () => {
  await openApp(pageOf(COLD_STORE), measurements({ 'GET /me': may(TECHNICIAN) }));

  const table = await screen.findByRole('table', { name: 'Readings' });
  expect(within(table).getByText('Waits for a decision')).toBeVisible();
  expect(within(table).queryByRole('button')).toBeNull();
});

test('a value with too many decimals is explained in the dialog and the entry stays', async () => {
  const app = await openApp(pageOf(COLD_STORE), measurements({
    [`POST ${ONE}/readings`]: () => problem(400, 'validation.failed', { errors: { value: ['measurement.value_precision'] } }),
  }));
  await press(app, 'Enter a reading');
  await app.user.type(screen.getByRole('spinbutton', { name: /^Reading/ }), '4.25');
  await save(app);

  expect((await screen.findAllByText('Enter fewer decimals. The measurement says how many.'))[0]).toBeVisible();
  expect(screen.getByRole('spinbutton', { name: /^Reading/ })).toHaveValue('4.25');
});

test.each([['Accept', true], ['Refuse', false]])('a planner decides about a reading that waits, with a reason (%s)', async (word, isAccepted) => {
  const route = `POST ${ONE}/readings/${WAITING.id}/review`;
  let items = READINGS;
  const server = measurements({
    [`GET ${ONE}/readings`]: () => ({ items, total: items.length }),
    [route]: () => {
      items = READINGS.map((reading) => (reading.id === WAITING.id && REFUSED.review
        ? { ...reading, review: { ...REFUSED.review, isAccepted, reason: 'Compared with a second device.' } } : reading));
      return COLD_STORE;
    },
  });
  const app = await openApp(pageOf(COLD_STORE), server);
  await press(app, new RegExp(`^${word} 3 °C, read `));
  await save(app, `${word} the reading`);
  expect(server.sent(route)).toHaveLength(0);

  await app.user.type(screen.getByRole('textbox', { name: /^Reason/ }), ' Compared with a second device. ');
  await save(app, `${word} the reading`);
  await closed();
  expect(server.sent(route)).toEqual([{ isAccepted, reason: 'Compared with a second device.' }]);
  // The buttons are gone, so a keyboard goes on at the title.
  expect(await screen.findByText('Compared with a second device.')).toBeVisible();
  expect(screen.queryByRole('button', { name: /^(Accept|Refuse) / })).toBeNull();
  await waitFor(() => expect(screen.getByRole('heading', { level: 1 })).toHaveFocus());
});

test('only the readings that wait can be shown', async () => {
  const route = `GET ${ONE}/readings`;
  const server = measurements();
  const app = await openApp(pageOf(COLD_STORE), server);
  await screen.findByRole('table', { name: 'Readings' });
  server.on({ [route]: () => ({ items: [], total: 0 }) });
  await app.user.click(screen.getByRole('checkbox', { name: 'Only readings that wait for a decision' }));

  expect(await screen.findByText('No reading waits for a decision.')).toBeVisible();
  expect(server.asked(route).at(-1)).toBe('waiting=true&page=1&pageSize=25');
});

test('new limits begin with those of now, and are sent as a new version', async () => {
  const route = `POST ${ONE}/limits`;
  const server = measurements({ [route]: () => COLD_STORE });
  const app = await openApp(pageOf(COLD_STORE), server);
  await press(app, 'Set new limits');
  const upper = screen.getByRole('spinbutton', { name: /^Upper limit/ });
  expect(upper).toHaveValue('8');
  await app.user.clear(upper);
  await app.user.type(upper, '7.5');
  await save(app);
  await closed();
  expect(server.sent(route)).toEqual([
    { validFrom: null, operator: 'Outside', lower: 2, upper: 7.5, makesWork: true, title: LIMIT.title, priority: 'High' },
  ]);
});

test('new limits are not sent while the time of their start cannot be read', async () => {
  const server = measurements();
  const app = await openApp(pageOf(COLD_STORE), server);
  await press(app, 'Set new limits');
  await enterNoTime(app.user, screen.getByRole('textbox', { name: /^Valid from/ }));
  await save(app);
  await expectUnreadRefused();
  expect(server.sent(`POST ${ONE}/limits`)).toEqual([]);
});

test('a limit on one side asks for one value, and an alarm without work needs no subject', async () => {
  const route = `POST ${MEASUREMENTS}/${PRESSURE.measurement.id}/limits`;
  const server = measurements({ [route]: () => PRESSURE });
  const app = await openApp(pageOf(PRESSURE), server);
  await press(app, 'Set new limits');
  await choose(app, screen.getByRole('combobox', { name: /^Outside when the value is/ }), 'Below a limit');
  expect(screen.queryByRole('spinbutton', { name: /^Upper limit/ })).toBeNull();
  await app.user.click(screen.getByRole('checkbox', { name: /^An alarm makes corrective work/ }));
  expect(screen.queryByRole('textbox', { name: /^Subject/ })).toBeNull();
  await save(app);
  expect(server.sent(route)).toHaveLength(0);

  await app.user.type(screen.getByRole('spinbutton', { name: /^Lower limit/ }), '1.5');
  await save(app);
  await waitFor(() => expect(server.sent(route)).toEqual([
    { validFrom: null, operator: 'Below', lower: 1.5, upper: null, makesWork: false, title: null, priority: null },
  ]));
});

test('a new measurement of a known floor is saved with its unit, its decimals and who reads it', async () => {
  const route = `POST ${MEASUREMENTS}`;
  const server = measurements({ [route]: () => COLD_STORE });
  const app = await openApp(`/measurements/new?location=${FLOOR.id}`, server);
  const { user } = app;
  await user.type(await screen.findByRole('textbox', { name: /^Name/ }), 'Cold store temperature');
  await user.type(screen.getByRole('textbox', { name: /^What is measured/ }), 'Temperature');
  await user.type(screen.getByRole('textbox', { name: /^Unit/ }), '°C');
  await user.type(screen.getByRole('textbox', { name: /^Subject of the reading work/ }), 'Read the cold store');
  await chooseEntry(user, screen.getByRole('combobox', { name: /^Work type/ }), 'Inspection');
  await chooseEntry(user, screen.getByRole('combobox', { name: /^Team/ }), NIGHT.name);
  await press(app, 'Save');

  await waitFor(() => expect(app.address()).toBe(pageOf(COLD_STORE)));
  expect(server.sent(route)).toEqual([{
    assetId: null, locationId: FLOOR.id, kind: 'Temperature', unit: '°C',
    terms: {
      reading: {
        name: 'Cold store temperature', intervalDays: 30, nextReadingAt: expect.stringMatching(/Z$/) as string, readingTitle: 'Read the cold store',
        readingWorkTypeId: INSPECTION.id, readingTeamId: NIGHT.id,
      },
      decimals: 1, deviceId: null, reviewsInvalidDevice: true,
    },
  }]);
});

test('an edited measurement keeps its device and the time that nobody changed, and a conflict can be read again', async () => {
  const route = `PUT ${ONE}`;
  const server = measurements({ [route]: () => problem(409, 'version.conflict') });
  const app = await openApp(`${pageOf(COLD_STORE)}/edit`, server);
  const interval = await screen.findByRole('spinbutton', { name: /^Time between readings/ });
  await app.user.clear(interval);
  await app.user.type(interval, '14');
  await press(app, 'Save');
  await waitFor(() => expect(server.sent(route)).toEqual([{
    version: COLD_STORE.version, isActive: true,
    terms: {
      reading: {
        name: COLD_STORE.measurement.name, intervalDays: 14, nextReadingAt: COLD_STORE.measurement.nextReadingAt, readingTitle: COLD_STORE.readingTitle,
        readingWorkTypeId: INSPECTION.id, readingTeamId: NIGHT.id,
      },
      decimals: 1, deviceId: THERMOMETER.id, reviewsInvalidDevice: true,
    },
  }]));

  await press(app, 'Load the current version');
  await app.user.click(within(await screen.findByRole('alertdialog')).getByRole('button', { name: 'Load the current version' }));
  await waitFor(() => expect(screen.getByRole('spinbutton', { name: /^Time between readings/ })).toHaveValue('7'));
});

test('a measurement is not saved while the time of the next reading cannot be read', async () => {
  const server = measurements();
  const app = await openApp(`${pageOf(COLD_STORE)}/edit`, server);
  await enterNoTime(app.user, await screen.findByRole('textbox', { name: /^Next reading/ }));
  await press(app, 'Save');
  await expectUnreadRefused();
  expect(server.sent(`PUT ${ONE}`)).toEqual([]);
});

test('a measurement out of use shows its history but takes no reading and no limits', async () => {
  await openApp(pageOf(OLD_LIGHT), measurements());

  expect(await screen.findByText('Inactive')).toBeVisible();
  expect(screen.queryByRole('button', { name: 'Enter a reading' })).toBeNull();
  expect(screen.queryByRole('button', { name: 'Set new limits' })).toBeNull();
});

test('an asset shows what is measured there and leads to a new measurement', async () => {
  const server = measurements({ [`GET ${MEASUREMENTS}`]: () => ({ items: [PRESSURE.measurement], total: 1 }) });
  await openApp(`/assets/${BOOSTER.id}?tab=measurements`, server);

  expect(await screen.findByRole('link', { name: PRESSURE.measurement.name })).toHaveAttribute('href', pageOf(PRESSURE));
  expect(server.asked(`GET ${MEASUREMENTS}`)).toEqual([`assetId=${BOOSTER.id}&page=1&pageSize=25`]);
  expect(screen.getByRole('link', { name: 'New measurement' })).toHaveAttribute('href', `/measurements/new?asset=${BOOSTER.id}`);
});

test('a building shows what is measured there, and a site, where nothing can be measured, has no such part', async () => {
  const locationRoute = ({ id }: { id: string }) => `GET ${ORG}/locations/${id}`;
  const server = measurements({ [locationRoute(BUILDING)]: () => details(BUILDING), [locationRoute(SITE)]: () => details(SITE) });
  const app = await openApp(`/locations/${BUILDING.id}?tab=measurements`, server);
  expect(await screen.findByRole('link', { name: 'New measurement' })).toHaveAttribute('href', `/measurements/new?location=${BUILDING.id}`);
  expect(server.asked(`GET ${MEASUREMENTS}`)).toEqual([`locationId=${BUILDING.id}&page=1&pageSize=25`]);

  await app.router.navigate(`/locations/${SITE.id}`);
  await screen.findByRole('heading', { level: 1, name: SITE.name });
  expect(screen.getByRole('tab', { name: 'Assets here' })).toBeInTheDocument();
  expect(screen.queryByRole('tab', { name: 'Measurements' })).toBeNull();
});
