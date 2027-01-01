// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { beforeEach, expect, test, vi } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { BOOSTER } from '../../../test/assets';
import {
  COST_LINES, COST_SUMMARY, COSTS, CRANE, LABOUR, MANAGING_COSTS, onCosts, READING_COSTS, SUMMARY, SUMMARY_WITHOUT_LABOUR,
} from '../../../test/costs';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { SITE, TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { account, NORTH } from '../../../test/people';
import { DRAFT, ORDERS } from '../../../test/purchasing';
import { chooseEntry, listOf } from '../../../test/queries';
import { DEPARTMENTS } from '../../../test/teams';
import { PUMP_CHECK } from '../../../test/workOrders';
import en from '../../i18n/locales/en.json';
import { saveFile } from '../../shell/saveFile';

vi.mock('../../shell/saveFile', () => ({ saveFile: vi.fn() }));
beforeEach(() => vi.mocked(saveFile).mockClear());

const costs = (more: Record<string, Handler | Reply> = {}, permissions = MANAGING_COSTS) => onCosts(new FakeApi({
  'GET /me': account({ permissions }),
  [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
  [`GET /orgs/${NORTH.id}/departments`]: () => ({ items: DEPARTMENTS, total: DEPARTMENTS.length }),
})).on(more);

type App = Awaited<ReturnType<typeof openApp>>;
const press = async ({ user }: App, name: string | RegExp) => user.click(await screen.findByRole('button', { name }));
const dialogOf = async (name: string) => within(await screen.findByRole('dialog', { name }));
const closed = () => waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
const lines = async () => within(await screen.findByRole('table', { name: 'Costs' }));
const sums = async () => within(await screen.findByRole('table', { name: 'Sums by currency' }));

/** Fills in a cost of 250 for a crane, which only the kind and the amount can still change. */
async function describeCrane({ user }: App, dialog: Awaited<ReturnType<typeof dialogOf>>, amount: string) {
  await chooseEntry(user, dialog.getByRole('button', { name: /^Site/ }), SITE.name);
  const kind = dialog.getByRole('combobox', { name: /^Kind of cost/ });
  await user.click(kind);
  await user.click(await listOf(kind).findByRole('option', { name: 'Other cost', hidden: true }));
  await user.type(dialog.getByLabelText(/^Day/), '2026-12-26{Enter}');
  await user.type(dialog.getByRole('spinbutton', { name: /^Amount/ }), amount);
  await chooseEntry(user, dialog.getByRole('button', { name: /^Currency/ }), 'TRY · Turkish Lira');
  await user.type(dialog.getByRole('textbox', { name: /^What was it for/ }), ' Crane for one day ');
}

test('each line says how its amount came about and leads to its work and its asset', async () => {
  await openApp('/costs', costs());
  const table = await lines();
  expect(table.getByText('120 min at TRY 300.00 an hour')).toBeVisible();
  expect(table.getByText('1 at TRY 500.00 per unit')).toBeVisible();
  expect(table.getByText('Vendor: Pump Care')).toBeVisible();
  expect(table.getAllByRole('link', { name: PUMP_CHECK.number })[0]).toHaveAttribute('href', `/work-orders/${PUMP_CHECK.id}`);
  expect(table.getAllByRole('link', { name: BOOSTER.name })[0]).toHaveAttribute('href', `/assets/${BOOSTER.id}`);
  expect(table.getByText('Taken back')).toBeVisible();
  expect(table.getByText('Takes back an earlier line')).toBeVisible();
});

test('the sums stand apart for each currency, as the server has counted them', async () => {
  await openApp('/costs', costs());
  const table = await sums();
  expect(table.getByText('TRY 1,350.00')).toBeVisible();
  expect(table.getAllByText('€0.00').length).toBeGreaterThan(0);
  expect(table.getByRole('columnheader', { name: 'Total' })).toBeVisible();
  expect(screen.queryByText('Labour is left out')).toBeNull();
});

test('a long time is written with its separator', async () => {
  await openApp('/costs', costs({ [`GET ${COSTS}`]: () => ({ items: [{ ...LABOUR, minutes: 1200, unitPrice: 300, amount: 6000 }], total: 1, isWithoutLabour: false }) }));
  expect((await lines()).getByText('1,200 min at TRY 300.00 an hour')).toBeVisible();
});

test('without the right to the rates the page says that labour is left out and shows neither a zero nor a full total', async () => {
  await openApp('/costs', costs({
    [`GET ${COSTS}`]: () => ({ items: [CRANE], total: 1, isWithoutLabour: true }),
    [`GET ${COST_SUMMARY}`]: () => SUMMARY_WITHOUT_LABOUR,
  }, READING_COSTS));
  expect(await screen.findByText('Labour is left out')).toBeVisible();
  const table = await sums();
  expect(table.getByText('Left out')).toBeVisible();
  expect(table.getByRole('columnheader', { name: 'Sum without all labour' })).toBeVisible();
  expect(table.queryByRole('columnheader', { name: 'Total' })).toBeNull();
  expect(table.getAllByText('TRY 0.00')).toHaveLength(1);
  // Reading alone neither adds nor takes back.
  expect(screen.queryByRole('button', { name: 'Add a cost' })).toBeNull();
  expect(screen.queryByRole('button', { name: /^Take back/ })).toBeNull();
});

test('time without a rate and parts without a price are named, because no sum holds them', async () => {
  await openApp('/costs', costs({ [`GET ${COST_SUMMARY}`]: () => ({ ...SUMMARY, uncountedMinutes: 45, unpricedMovements: 1 }) }));
  expect(await screen.findByText(/^45 minutes of work have no hourly rate yet/)).toBeVisible();
  expect(screen.getByText(/^1 movement of parts has no price/)).toBeVisible();
});

test('the filter counts for the lines, the sums and the file', async () => {
  const server = costs({
    [`GET ${COSTS}/export`]: () => new Response('kind', {
      headers: { 'Content-Type': 'text/csv', 'Content-Disposition': 'attachment; filename="costs-2026.csv"' },
    }),
  });
  const app = await openApp(`/costs?site=${SITE.id}&from=2026-12-01&to=2026-12-31`, server);
  await lines();
  const kind = screen.getByRole('combobox', { name: /^Kind of cost/ });
  await app.user.click(kind);
  await app.user.click(await listOf(kind).findByRole('option', { name: 'Outside service', hidden: true }));
  await waitFor(() => expect(app.address()).toContain('kind=OutsideService'));
  const filter = `facilityId=${SITE.id}&kind=OutsideService&from=2026-12-01&to=2026-12-31`;
  await waitFor(() => expect(server.asked(`GET ${COSTS}`).at(-1)).toContain(filter));
  await waitFor(() => expect(server.asked(`GET ${COST_SUMMARY}`).at(-1)).toBe(filter));
  await press(app, 'Save as CSV');
  await waitFor(() => expect(saveFile).toHaveBeenCalledWith(expect.anything(), 'costs-2026.csv'));
  expect(server.asked(`GET ${COSTS}/export`)).toEqual([`${filter}&format=Csv&language=en`]);
});

test('an own cost is entered once with its day, amount and currency', async () => {
  const add = `POST ${COSTS}`;
  const server = costs({ [add]: () => CRANE });
  const app = await openApp('/costs', server);
  await press(app, 'Add a cost');
  const dialog = await dialogOf('Add a cost');
  await describeCrane(app, dialog, '250');
  await app.user.click(dialog.getByRole('button', { name: 'Add a cost' }));
  await closed();
  expect(server.sent(add)).toEqual([{
    facilityId: SITE.id, kind: 'Other', costOn: '2026-12-26', amount: 250, currency: 'TRY', description: 'Crane for one day',
    assetId: null, departmentId: null, vendorId: null,
  }]);
});

test('an amount that is no number stops the form', async () => {
  const add = `POST ${COSTS}`;
  const server = costs({ [add]: () => CRANE });
  const app = await openApp('/costs', server);
  await press(app, 'Add a cost');
  const dialog = await dialogOf('Add a cost');
  await describeCrane(app, dialog, '250');
  await app.user.type(dialog.getByRole('spinbutton', { name: /^Amount/ }), 'ten', { initialSelectionStart: 0, initialSelectionEnd: 3 });
  await app.user.click(dialog.getByRole('button', { name: 'Add a cost' }));
  await waitFor(() => expect(dialog.getByRole('spinbutton', { name: /^Amount/ })).toBeInvalid());
  expect(server.sent(add)).toEqual([]);
});

test('a day that cannot be read stops the cost', async () => {
  const add = `POST ${COSTS}`;
  const server = costs({ [add]: () => CRANE });
  const app = await openApp('/costs', server);
  await press(app, 'Add a cost');
  const dialog = await dialogOf('Add a cost');
  await describeCrane(app, dialog, '250');
  const day = dialog.getByLabelText<HTMLInputElement>(/^Day/);
  await app.user.type(day, 'sometime', { initialSelectionStart: 0, initialSelectionEnd: day.value.length });
  await app.user.tab();
  await app.user.click(dialog.getByRole('button', { name: 'Add a cost' }));
  await waitFor(() => expect(day).toBeInvalid());
  expect(server.sent(add)).toEqual([]);
});

test('only an entered line that still counts can be taken back, and only for a reason', async () => {
  const reverse = `POST ${COSTS}/${CRANE.id}/reverse`;
  let shown = COST_LINES;
  const server = costs({
    [`GET ${COSTS}`]: () => ({ items: shown, total: shown.length, isWithoutLabour: false }),
    [reverse]: () => {
      shown = shown.map((line) => (line.id === CRANE.id ? { ...line, isReversed: true } : line));
      return CRANE;
    },
  });
  const app = await openApp('/costs', server);
  await lines();
  expect(screen.getAllByRole('button', { name: /^Take back/ })).toHaveLength(1);
  await press(app, /^Take back TRY\s250\.00$/);
  const dialog = await dialogOf('Take back a cost');
  await app.user.click(dialog.getByRole('button', { name: 'Take back a cost' }));
  await waitFor(() => expect(dialog.getByRole('textbox', { name: /^Reason/ })).toBeInvalid());
  expect(server.sent(reverse)).toEqual([]);

  await app.user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'Paid twice');
  await app.user.click(dialog.getByRole('button', { name: 'Take back a cost' }));
  await closed();
  expect(server.sent(reverse)).toEqual([{ reason: 'Paid twice' }]);
  await waitFor(() => expect(screen.queryByRole('button', { name: /^Take back/ })).toBeNull());
});

test('a refusal of the server stays in the dialog', async () => {
  const app = await openApp('/costs', costs({ [`POST ${COSTS}/${CRANE.id}/reverse`]: () => problem(403, 'auth.forbidden') }));
  await press(app, /^Take back TRY\s250\.00$/);
  const dialog = await dialogOf('Take back a cost');
  await app.user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'Paid twice');
  await app.user.click(dialog.getByRole('button', { name: 'Take back a cost' }));
  await expectAlert('You are not allowed to do this.');
  expect(dialog.getByRole('textbox', { name: /^Reason/ })).toHaveValue('Paid twice');
});

test('a refusal stays readable when the list cannot be read again after it', async () => {
  let isBroken = false;
  const server = costs({
    [`GET ${COSTS}`]: () => (isBroken ? problem(404, 'not_found') : { items: [CRANE], total: 1, isWithoutLabour: false }),
    [`POST ${COSTS}/${CRANE.id}/reverse`]: () => {
      isBroken = true;
      return problem(403, 'auth.forbidden');
    },
  });
  const app = await openApp('/costs', server);
  await press(app, /^Take back TRY\s250\.00$/);
  const dialog = await dialogOf('Take back a cost');
  await app.user.type(dialog.getByRole('textbox', { name: /^Reason/ }), 'Paid twice');
  await app.user.click(dialog.getByRole('button', { name: 'Take back a cost' }));
  expect(await dialog.findByText('You are not allowed to do this.')).toBeInTheDocument();
  await waitFor(() => expect(server.asked(`GET ${COSTS}`).length).toBeGreaterThan(1));
  expect(dialog.getByRole('textbox', { name: /^Reason/ })).toHaveValue('Paid twice');
});

test('the currency narrows the lines, the sums and the file', async () => {
  const server = costs({ [`GET ${COSTS}/export`]: () => new Response('kind', { headers: { 'Content-Type': 'text/csv' } }) });
  const app = await openApp('/costs', server);
  await lines();
  const currency = screen.getByRole('combobox', { name: /^Currency/ });
  await app.user.click(currency);
  await app.user.click(await listOf(currency).findByRole('option', { name: 'EUR', hidden: true }));
  await waitFor(() => expect(server.asked(`GET ${COSTS}`).at(-1)).toContain('currency=EUR'));
  await waitFor(() => expect(server.asked(`GET ${COST_SUMMARY}`)).toContain('currency=EUR'));
  expect(app.address()).toContain('currency=EUR');
  await press(app, 'Save as CSV');
  await waitFor(() => expect(server.asked(`GET ${COSTS}/export`)).toEqual(['currency=EUR&format=Csv&language=en']));
});

test('an address with no currency in it narrows nothing', async () => {
  const server = costs();
  await openApp('/costs?currency=lira', server);
  await lines();
  expect(server.asked(`GET ${COST_SUMMARY}`)).toEqual(['']);
});

test('a cost of an order that is already counted is refused, and the entries stay', async () => {
  const add = `POST ${COSTS}`;
  const server = costs({
    [add]: () => problem(409, 'cost.order_already_counted'), [`GET ${ORDERS}`]: () => ({ items: [DRAFT], total: 1 }),
  }, [...MANAGING_COSTS, { permission: 'ApprovePurchases', facilityIds: null }]);
  const app = await openApp('/costs', server);
  await press(app, 'Add a cost');
  const dialog = await dialogOf('Add a cost');
  await describeCrane(app, dialog, '250');
  await chooseEntry(app.user, dialog.getByRole('button', { name: /^Order that it belongs to/ }), `${DRAFT.number} · ${DRAFT.vendor.name}`);
  await app.user.click(dialog.getByRole('button', { name: 'Add a cost' }));
  await expectAlert(en.problem.cost_order_already_counted);
  expect(server.sent(add)).toEqual([expect.objectContaining({ purchaseOrderId: DRAFT.id, amount: 250 })]);
  expect(dialog.getByRole('spinbutton', { name: /^Amount/ })).toHaveValue('250');
  expect(new URLSearchParams(server.asked(`GET ${ORDERS}`)[0]).get('facilityId')).toBe(SITE.id);
});

test('the department of an address has its name after a reload', async () => {
  const [, electric] = DEPARTMENTS;
  await openApp(`/costs?department=${electric?.id}`, costs());
  expect(await screen.findByRole('button', { name: /Operations › Electric/ })).toBeInTheDocument();
});

test('a department that is not there any more says so', async () => {
  await openApp(`/costs?department=${SITE.id}`, costs());
  expect(await screen.findByRole('button', { name: /Chosen, but you cannot see its name/ })).toBeInTheDocument();
});
