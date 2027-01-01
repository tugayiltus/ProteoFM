// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { ASSETS, BOOSTER, itemOf } from '../../../test/assets';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { TREE } from '../../../test/locations';
import { BY_USE, CYCLES, HEAT, LINES, METERS, OLD_HOURS, onMeters, REACHED, RESET_LINE } from '../../../test/meters';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { chooseEntry, listOf, rowOf } from '../../../test/queries';
import { NIGHT, TEAMS } from '../../../test/teams';
import { enterNoTime, expectUnreadRefused } from '../../../test/unreadTime';
import { INSPECTION, WATER, WORK_TYPES } from '../../../test/workCatalog';

const ORG = `/orgs/${NORTH.id}`;
const ONE = `${METERS}/${CYCLES.meter.id}`;
const PLANNER = ['ViewLocations', 'ViewTeams', 'ViewAssets', 'ViewWorkOrders', 'ManageWorkOrders'] as const;
const TECHNICIAN = ['ViewLocations', 'ViewAssets'] as const;
const may = (permissions: readonly (typeof PLANNER)[number][]) => (
  account({ permissions: permissions.map((permission) => ({ permission, facilityIds: null })) })
);

const meters = (more: Record<string, Handler | Reply> = {}) => onMeters(new FakeApi({
  'GET /me': may(PLANNER),
  [`GET ${ORG}/locations/tree`]: () => TREE,
  [`GET ${ORG}/work-types`]: () => ({ items: WORK_TYPES, total: WORK_TYPES.length }),
  [`GET ${ORG}/request-categories`]: () => ({ items: [WATER], total: 1 }),
  [`GET ${ORG}/assets`]: () => ({ items: ASSETS.map(itemOf), total: ASSETS.length }),
  [`GET ${ORG}/assets/${BOOSTER.id}`]: () => BOOSTER,
  [`GET ${ORG}/teams`]: () => ({ items: TEAMS, total: TEAMS.length }),
})).on(more);

type App = Awaited<ReturnType<typeof openApp>>;
const press = async ({ user }: App, name: string | RegExp) => user.click(await screen.findByRole('button', { name }));
const pageOf = ({ meter }: { meter: { id: string } }) => `/meters/${meter.id}`;
const save = async ({ user }: App) => user.click(within(screen.getByRole('dialog')).getByRole('button', { name: 'Save' }));
const replace = async ({ user }: App, field: HTMLElement, text: string) => {
  await user.clear(field);
  await user.type(field, text);
};
/** The fields that a work of a meter needs. */
async function chooseWork({ user }: App) {
  await chooseEntry(user, screen.getByRole('combobox', { name: /^Work type/ }), 'Inspection');
  await chooseEntry(user, screen.getByRole('combobox', { name: /^Team/ }), NIGHT.name);
}

test('the list shows the present value with its unit, and says in words what is late, unread or out of use', async () => {
  await openApp('/meters', meters());

  const cycles = await rowOf(CYCLES.meter.name);
  expect(cycles.getByText('41,000 cycles')).toBeVisible();
  expect(cycles.queryByText('Overdue')).toBeNull();
  const heat = await rowOf(HEAT.meter.name);
  expect(heat.getByText('No reading yet')).toBeVisible();
  expect(heat.getByText('Overdue')).toBeVisible();
  expect((await rowOf(OLD_HOURS.meter.name)).getByText('Inactive')).toBeVisible();
});

test('the list asks the server for late readings, a text and one asset, and the address keeps them', async () => {
  const server = meters();
  const app = await openApp(`/meters?asset=${BOOSTER.id}`, server);
  await rowOf(CYCLES.meter.name);
  await app.user.click(screen.getByRole('checkbox', { name: 'Only late readings' }));
  await waitFor(() => expect(server.asked(`GET ${METERS}`).at(-1)).toBe(`assetId=${BOOSTER.id}&overdue=true&page=1&pageSize=25`));
  expect(app.address()).toContain('overdue=yes');

  await press(app, 'Show all assets');
  await waitFor(() => expect(server.asked(`GET ${METERS}`).at(-1)).toBe('overdue=true&page=1&pageSize=25'));
});

test('a rule by use shows the last maintenance reading, the next target and what is left, or how far it is passed', async () => {
  await openApp(pageOf(CYCLES), meters());

  expect(await screen.findByRole('heading', { name: BY_USE.title })).toBeVisible();
  expect(screen.getByText(/^12,500 cycles, /)).toBeVisible();
  expect(screen.getByText('42,500 cycles')).toBeVisible();
  expect(screen.getByText('1,500 cycles')).toBeVisible();
  expect(screen.getByText('Reached, 500 cycles above')).toBeVisible();
  expect(screen.getByRole('link', { name: '2026-00071' })).toHaveAttribute('href', `/work-orders/${REACHED.openWork?.id}`);
});

test('a meter without a present value says so and shows the work that asks for a reading', async () => {
  await openApp(pageOf(HEAT), meters());

  expect((await screen.findAllByText('No reading yet'))[0]).toBeVisible();
  expect(screen.getByText('Overdue')).toBeVisible();
  expect(screen.getByRole('link', { name: '2026-00072' })).toBeVisible();
  // A measured value has no count that could begin again.
  expect(screen.queryByRole('button', { name: 'Reset the counter' })).toBeNull();
});

test('the history is a chart and a table of the same lines, and a corrected value is out of the chart', async () => {
  await openApp(pageOf(CYCLES), meters());

  const chart = await screen.findByRole('img', { name: /^Chart of Pump cycles with 3 readings/ });
  expect(chart).toHaveAccessibleName(/Lowest 12,500 cycles, highest 41,000 cycles, last 41,000 cycles\./);
  expect(chart.querySelectorAll('circle')).toHaveLength(3);
  const table = screen.getByRole('table', { name: 'Readings' });
  expect(within(table).getAllByRole('row')).toHaveLength(LINES.length + 1);
  expect(within(table).getByText('Two digits were swapped.')).toBeVisible();
  expect(within(table).getByText('Wrong, corrected')).toBeVisible();
  expect(within(table).getByRole('link', { name: '2026-00060' })).toBeVisible();
  // The wrong value can be corrected once only.
  expect(within(table).queryByRole('button', { name: /^Correct 39,000 cycles/ })).toBeNull();
});

test('a replaced counter begins its own line in the chart', async () => {
  const lines = [RESET_LINE, ...LINES];
  await openApp(pageOf(CYCLES), meters({ [`GET ${ONE}/history`]: () => ({ items: lines, total: lines.length }) }));

  const chart = await screen.findByRole('img', { name: /^Chart of Pump cycles with 4 readings/ });
  expect(chart.querySelectorAll('polyline')).toHaveLength(2);
  expect(screen.getByText('The counter was replaced.')).toBeVisible();
});

test('a technician enters a reading during a work, but finds nothing to manage', async () => {
  const route = `POST ${ONE}/readings`;
  const server = meters({ 'GET /me': may(TECHNICIAN), [route]: () => CYCLES });
  const app = await openApp(pageOf(CYCLES), server);
  await press(app, 'Enter a reading');
  expect(screen.queryByRole('button', { name: 'Add a rule' })).toBeNull();
  expect(screen.queryByRole('button', { name: /^Correct / })).toBeNull();
  expect(screen.queryByRole('link', { name: 'Edit' })).toBeNull();

  await app.user.type(screen.getByRole('spinbutton', { name: /^Reading/ }), '41250.5');
  const work = screen.getByRole('combobox', { name: /^Read during a work order/ });
  await app.user.click(work);
  await app.user.click(await listOf(work).findByRole('option', { name: '2026-00071 · Open', hidden: true }));
  await save(app);
  await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
  expect(server.sent(route)).toEqual([{ value: 41250.5, unit: 'cycles', observedAt: null, workOrderId: REACHED.openWork?.id }]);
});

test('a reading is not sent while its time cannot be read', async () => {
  const server = meters();
  const app = await openApp(pageOf(CYCLES), server);
  await press(app, 'Enter a reading');
  await app.user.type(screen.getByRole('spinbutton', { name: /^Reading/ }), '41250.5');
  await enterNoTime(app.user, screen.getByRole('textbox', { name: /^Time of the reading/ }));
  await save(app);
  await expectUnreadRefused();
  expect(server.sent(`POST ${ONE}/readings`)).toEqual([]);
});

test('a reading that is sent again after a lost connection keeps its key, so it counts once', async () => {
  const route = `POST ${ONE}/readings`;
  let isOnline = false;
  const server = meters({
    [route]: () => {
      if (!isOnline) {
        throw new TypeError('Failed to fetch');
      }
      return problem(409, 'idempotency.replayed');
    },
  });
  const app = await openApp(pageOf(CYCLES), server);
  await press(app, 'Enter a reading');
  await app.user.type(screen.getByRole('spinbutton', { name: /^Reading/ }), '41100');
  await save(app);
  await waitFor(() => expect(server.sent(route)).toHaveLength(1));
  isOnline = true;
  await waitFor(() => expect(within(screen.getByRole('dialog')).getByRole('button', { name: 'Save' })).not.toHaveAttribute('aria-disabled', 'true'));
  await save(app);
  await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());

  const keys = server.calls.filter((call) => call.route === route).map(({ headers }) => headers.get('Idempotency-Key'));
  expect(keys).toHaveLength(2);
  expect(keys[0]).toBeTruthy();
  expect(keys[1]).toBe(keys[0]);
});

test.each([
  ['value', 'meter.counter_order', /A counter only rises/],
  ['unit', 'meter.unit_mismatch', /counts in another unit/],
])('a refused %s is explained in the dialog and the entry stays', async (field, code, text) => {
  const route = `POST ${ONE}/readings`;
  const app = await openApp(pageOf(CYCLES), meters({
    [route]: () => (field === 'value' ? problem(400, 'validation.failed', { errors: { value: [code] } }) : problem(422, code)),
  }));
  await press(app, 'Enter a reading');
  await app.user.type(screen.getByRole('spinbutton', { name: /^Reading/ }), '40000');
  await save(app);

  expect((await screen.findAllByText(text))[0]).toBeVisible();
  expect(screen.getByRole('spinbutton', { name: /^Reading/ })).toHaveValue('40000');
});

test('a correction needs the right value and a reason', async () => {
  const route = `POST ${ONE}/readings/${LINES[0]?.id}/correct`;
  const server = meters({ [route]: () => CYCLES });
  const app = await openApp(pageOf(CYCLES), server);
  await press(app, /^Correct 41,000 cycles/);
  await app.user.type(screen.getByRole('spinbutton', { name: /^Right value/ }), '40100');
  await save(app);
  expect(server.sent(route)).toHaveLength(0);

  await app.user.type(screen.getByRole('textbox', { name: /^Reason/ }), ' Read the wrong line. ');
  await save(app);
  await waitFor(() => expect(server.sent(route)).toEqual([{ value: 40100, reason: 'Read the wrong line.' }]));
});

test('the title takes the focus when the corrected line has lost its button', async () => {
  const [wrong, ...others] = LINES;
  if (!wrong) {
    throw new Error('The history needs a line.');
  }
  let lines = LINES;
  const right = { ...wrong, id: RESET_LINE.id, value: 40_100, correctsId: wrong.id, reason: 'Read the wrong line.' };
  const app = await openApp(pageOf(CYCLES), meters({
    [`GET ${ONE}/history`]: () => ({ items: lines, total: lines.length }),
    [`POST ${ONE}/readings/${wrong.id}/correct`]: () => {
      lines = [right, { ...wrong, correctedById: right.id }, ...others];
      return CYCLES;
    },
  }));
  await press(app, /^Correct 41,000 cycles/);
  await app.user.type(screen.getByRole('spinbutton', { name: /^Right value/ }), '40100');
  await app.user.type(screen.getByRole('textbox', { name: /^Reason/ }), 'Read the wrong line.');
  await save(app);

  await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
  expect(screen.queryByRole('button', { name: /^Correct 41,000 cycles/ })).toBeNull();
  expect(screen.getByRole('button', { name: /^Correct 40,100 cycles/ })).toBeVisible();
  await waitFor(() => expect(screen.getByRole('heading', { level: 1 })).toHaveFocus());
});

test('a reset can be corrected, and two lines with the same value have different buttons', async () => {
  const route = `POST ${ONE}/readings/${RESET_LINE.id}/correct`;
  const again = { ...RESET_LINE, id: LINES[1]?.id ?? '', observedAt: '2026-12-22T09:30:00Z' };
  const lines = [again, RESET_LINE];
  const server = meters({ [`GET ${ONE}/history`]: () => ({ items: lines, total: lines.length }), [route]: () => CYCLES });
  const app = await openApp(pageOf(CYCLES), server);

  const names = (await screen.findAllByRole('button', { name: /^Correct 0 cycles, read / })).map((button) => button.getAttribute('aria-label'));
  expect(new Set(names).size).toBe(2);
  await press(app, /^Correct 0 cycles, read .*21/);
  await app.user.type(screen.getByRole('spinbutton', { name: /^Right value/ }), '5');
  await app.user.type(screen.getByRole('textbox', { name: /^Reason/ }), 'It began with five.');
  await save(app);
  await waitFor(() => expect(server.sent(route)).toEqual([{ value: 5, reason: 'It began with five.' }]));
});

test('a reset names the version, the new start and the reason', async () => {
  const route = `POST ${ONE}/reset`;
  const server = meters({ [route]: () => CYCLES });
  const app = await openApp(pageOf(CYCLES), server);
  await press(app, 'Reset the counter');
  const dialog = within(screen.getByRole('dialog'));
  await app.user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'The counter was replaced.');
  await app.user.click(dialog.getByRole('button', { name: 'Reset the counter' }));
  await waitFor(() => expect(server.sent(route)).toEqual([
    { version: CYCLES.version, value: 0, observedAt: null, reason: 'The counter was replaced.' },
  ]));
});

test('a counter is not reset while the time of the reset cannot be read', async () => {
  const server = meters();
  const app = await openApp(pageOf(CYCLES), server);
  await press(app, 'Reset the counter');
  const dialog = within(screen.getByRole('dialog'));
  await app.user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'The counter was replaced.');
  await enterNoTime(app.user, dialog.getByRole('textbox', { name: /^Time of the reset/ }));
  await app.user.click(dialog.getByRole('button', { name: 'Reset the counter' }));
  await expectUnreadRefused();
  expect(server.sent(`POST ${ONE}/reset`)).toEqual([]);
});

test('a rule by use is added with its target team and title, and begins with the present value', async () => {
  const route = `POST ${ONE}/rules`;
  const server = meters({ [route]: () => CYCLES });
  const app = await openApp(pageOf(CYCLES), server);
  await press(app, 'Add a rule');
  await app.user.type(screen.getByRole('spinbutton', { name: /^Use between two maintenances/ }), '30000');
  expect(screen.getByRole('spinbutton', { name: /^Counted from/ })).toHaveValue('41000');
  await app.user.type(screen.getByRole('textbox', { name: /^Subject/ }), 'Change the filter');
  await chooseWork(app);
  await save(app);

  await waitFor(() => expect(server.sent(route)).toEqual([{
    condition: 'EveryUse',
    terms: {
      threshold: 30000, startValue: 41000, title: 'Change the filter', description: '', workTypeId: INSPECTION.id, categoryId: null,
      priority: 'Medium', teamId: NIGHT.id,
    },
  }]));
});

test('a measured value offers no rule by use', async () => {
  const app = await openApp(pageOf(HEAT), meters());
  await press(app, 'Add a rule');
  expect(screen.queryByRole('spinbutton', { name: /^Counted from/ })).toBeNull();

  const when = screen.getByRole('combobox', { name: /^Makes work when/ });
  await app.user.click(when);
  await listOf(when).findByRole('option', { name: 'Below', hidden: true });
  expect(listOf(when).queryByRole('option', { name: 'Every amount of use', hidden: true })).toBeNull();
});

test('a changed rule keeps its period of use when no new start is entered', async () => {
  const route = `PUT ${ONE}/rules/${BY_USE.id}`;
  const server = meters({ [route]: () => CYCLES });
  const app = await openApp(pageOf(CYCLES), server);
  await press(app, 'Edit Change the seal');
  await replace(app, screen.getByRole('spinbutton', { name: /^Use between two maintenances/ }), '25000');
  await app.user.click(screen.getByRole('checkbox', { name: 'The rule is in use' }));
  await save(app);

  await waitFor(() => expect(server.sent(route)).toEqual([{
    version: 1, isActive: false,
    terms: {
      threshold: 25000, startValue: null, title: BY_USE.title, description: BY_USE.description, workTypeId: INSPECTION.id, categoryId: WATER.id,
      priority: 'High', teamId: NIGHT.id,
    },
  }]));
});

test('a new meter for a known asset is saved with unit, kind, interval and who reads it', async () => {
  const route = `POST ${METERS}`;
  const server = meters({ [route]: () => CYCLES });
  const app = await openApp(`/meters/new?asset=${BOOSTER.id}`, server);
  const { user } = app;
  await user.type(await screen.findByRole('textbox', { name: /^Name/ }), 'Pump cycles');
  await user.type(screen.getByRole('textbox', { name: /^Unit/ }), 'cycles');
  await user.type(screen.getByRole('textbox', { name: /^Subject of the reading work/ }), 'Read the cycles');
  await chooseWork(app);
  await press(app, 'Save');

  await waitFor(() => expect(app.address()).toBe(pageOf(CYCLES)));
  expect(server.sent(route)).toEqual([{
    assetId: BOOSTER.id, unit: 'cycles', kind: 'Counter',
    terms: {
      name: 'Pump cycles', intervalDays: 30, nextReadingAt: expect.stringMatching(/Z$/) as string, readingTitle: 'Read the cycles',
      readingWorkTypeId: INSPECTION.id, readingTeamId: NIGHT.id,
    },
  }]);
});

test('an edited meter keeps the time that nobody changed, and a conflict can be read again', async () => {
  const route = `PUT ${ONE}`;
  const server = meters({ [route]: () => problem(409, 'version.conflict') });
  const app = await openApp(`${pageOf(CYCLES)}/edit`, server);
  await replace(app, await screen.findByRole('spinbutton', { name: /^Time between readings/ }), '14');
  await press(app, 'Save');
  await waitFor(() => expect(server.sent(route)).toEqual([{
    version: CYCLES.version, isActive: true,
    terms: {
      name: CYCLES.meter.name, intervalDays: 14, nextReadingAt: CYCLES.meter.nextReadingAt, readingTitle: CYCLES.readingTitle,
      readingWorkTypeId: INSPECTION.id, readingTeamId: NIGHT.id,
    },
  }]));

  await press(app, 'Load the current version');
  await app.user.click(within(await screen.findByRole('alertdialog')).getByRole('button', { name: 'Load the current version' }));
  await waitFor(() => expect(screen.getByRole('spinbutton', { name: /^Time between readings/ })).toHaveValue('30'));
});

test('a meter is not saved while the time of the next reading cannot be read', async () => {
  const server = meters();
  const app = await openApp(`${pageOf(CYCLES)}/edit`, server);
  await enterNoTime(app.user, await screen.findByRole('textbox', { name: /^Next reading/ }));
  await press(app, 'Save');
  await expectUnreadRefused();
  expect(server.sent(`PUT ${ONE}`)).toEqual([]);
});

test('a meter out of use shows its history but takes no reading', async () => {
  await openApp(pageOf(OLD_HOURS), meters());

  expect(await screen.findByText('Inactive')).toBeVisible();
  expect(screen.queryByRole('button', { name: 'Enter a reading' })).toBeNull();
  expect(screen.queryByRole('button', { name: 'Add a rule' })).toBeNull();
});

test('a list that cannot be read says why', async () => {
  await openApp('/meters', meters({ [`GET ${METERS}`]: () => problem(403, 'auth.forbidden') }));

  await expectAlert('You are not allowed to do this.');
});

test('the list stays and says why when its filter cannot be read', async () => {
  await openApp('/meters', meters({ [`GET ${ORG}/locations/tree`]: () => problem(403, 'auth.forbidden') }));
  await rowOf(CYCLES.meter.name);

  await expectAlert('You are not allowed to do this.');
});

test('the asset leads to its meters', async () => {
  await openApp(`/assets/${BOOSTER.id}?tab=maintenance`, meters({
    [`GET ${ORG}/assets/${BOOSTER.id}/maintenance`]: () => ({ lastDoneAt: null, nextDueAt: null, plans: [] }),
  }));

  expect(await screen.findByRole('link', { name: 'Meters of this asset' })).toHaveAttribute('href', `/meters?asset=${BOOSTER.id}`);
});
