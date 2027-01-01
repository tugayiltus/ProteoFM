// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import {
  DRAWER, MAIN_STORE, onParts, PARTS, SHELF, SMALL_SEAL, SOURCES, STOCK_RIGHTS, STORE_SOURCE, SUPPLY,
} from '../../../test/parts';
import { account, NORTH } from '../../../test/people';
import { chooseEntry } from '../../../test/queries';

const STORE = `/warehouses/${MAIN_STORE.id}?tab=source`;
const PART = `/parts/${SMALL_SEAL.id}?tab=supply`;
const LIST = `POST ${SOURCES}/${STORE_SOURCE.id}/reconciliations`;
const LOCATIONS = { permission: 'ViewLocations' as const, facilityIds: null };
const SEAL = 'SEAL-25 · Shaft seal';

const stock = (more: Record<string, Handler | Reply> = {}, permissions = [...STOCK_RIGHTS, LOCATIONS]) => onParts(new FakeApi({
  'GET /me': account({ permissions }),
  [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
})).on(more);
const kept = () => ({ items: [STORE_SOURCE], total: 1 });

type App = Awaited<ReturnType<typeof openApp>>;
const press = async ({ user }: App, name: string) => user.click(await screen.findByRole('button', { name }));
const inDialog = () => within(screen.getByRole('dialog'));
const send = async ({ user }: App, name: string) => user.click(inDialog().getByRole('button', { name }));
const closed = () => waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
const line = (number: number) => within(inDialog().getByRole('group', { name: `Bin ${number} of the list` }));
const from = () => inDialog().getByRole('textbox', { name: /^System that sent the list/ });

async function fill(app: App, number: number, bin: string, quantity: string) {
  await chooseEntry(app.user, line(number).getByRole('combobox', { name: /^Part/ }), SEAL);
  await chooseEntry(app.user, line(number).getByRole('button', { name: /^Bin/ }), bin);
  await app.user.type(line(number).getByRole('spinbutton', { name: /^Quantity/ }), quantity);
}

test('a store names the system that keeps its stock and the time of its last list', async () => {
  const server = stock({ [`GET ${SOURCES}`]: kept });
  await openApp(STORE, server);
  expect(await screen.findByText(/^Ledger one keeps these quantities/)).toBeVisible();
  expect(screen.getByText(/^Last list: .*2026/)).toBeVisible();
  expect(server.asked(`GET ${SOURCES}`)).toEqual([`warehouseId=${MAIN_STORE.id}`]);
});

test('a part names the system of each of its stores', async () => {
  const [first, ...others] = SUPPLY.stores;
  const stores = [{ ...first, source: 'Ledger one', lastReconciledAt: null }, ...others];
  const server = stock({ [`GET ${PARTS}/${SMALL_SEAL.id}/supply`]: () => ({ ...SUPPLY, stores }) });
  await openApp(PART, server);
  const table = within(await screen.findByRole('table', { name: 'Stores with this part' }));
  const row = within(table.getByRole('row', { name: new RegExp(MAIN_STORE.name) }));
  expect(row.getByText('Ledger one')).toBeVisible();
  expect(row.getByText('No list yet')).toBeVisible();
  expect(await screen.findByText(/^No other system is named for this part/)).toBeVisible();
  expect(server.asked(`GET ${SOURCES}`)).toEqual([`partId=${SMALL_SEAL.id}`]);
});

test('another system is named for a part', async () => {
  const add = `POST ${SOURCES}`;
  const server = stock({ [add]: () => STORE_SOURCE });
  const app = await openApp(PART, server);
  await press(app, 'Name another system');
  await app.user.type(inDialog().getByRole('textbox', { name: /^Name of the system/ }), ' Ledger one ');
  await send(app, 'Name another system');
  await closed();
  expect(server.sent(add)).toEqual([{ partId: SMALL_SEAL.id, warehouseId: null, name: 'Ledger one' }]);
});

test('a second system is refused and the name stays', async () => {
  const app = await openApp(STORE, stock({ [`POST ${SOURCES}`]: () => problem(409, 'stock.source_exists') }));
  await press(app, 'Name another system');
  const name = inDialog().getByRole('textbox', { name: /^Name of the system/ });
  await app.user.type(name, 'Ledger two');
  await send(app, 'Name another system');
  await expectAlert('This store or this part already has a source.');
  expect(name).toHaveValue('Ledger two');
});

test('the system is removed only after a question', async () => {
  const remove = `DELETE ${SOURCES}/${STORE_SOURCE.id}`;
  const server = stock({ [`GET ${SOURCES}`]: kept, [remove]: () => undefined });
  const app = await openApp(STORE, server);
  await press(app, 'Remove the other system');
  expect(server.sent(remove)).toHaveLength(0);
  await app.user.click(within(await screen.findByRole('alertdialog')).getByRole('button', { name: 'Remove the other system' }));
  await waitFor(() => expect(server.sent(remove)).toHaveLength(1));
});

test('a list of quantities is booked in one request, and zero is a quantity', async () => {
  const server = stock({ [`GET ${SOURCES}`]: kept, [LIST]: () => ({ source: STORE_SOURCE, changed: 2 }) });
  const app = await openApp(STORE, server);
  await press(app, 'Book a list');
  await app.user.type(from(), 'Ledger one');
  await fill(app, 1, SHELF.code, '7');
  await send(app, 'Add a line');
  await fill(app, 2, DRAWER.code, '0');
  await send(app, 'Book a list');
  await closed();
  expect(server.sent(LIST)).toEqual([{
    source: 'Ledger one', version: STORE_SOURCE.version,
    bins: [{ partId: SMALL_SEAL.id, binId: SHELF.id, quantity: 7 }, { partId: SMALL_SEAL.id, binId: DRAWER.id, quantity: 0 }],
  }]);
});

test('a list of the wrong system is refused, and so is a wrong quantity beside its line', async () => {
  const answers = [problem(409, 'stock.source_is_elsewhere'), problem(400, 'validation.failed', { errors: { 'bins[0].quantity': ['not_supported'] } })];
  const server = stock({ [`GET ${SOURCES}`]: kept, [LIST]: () => answers.shift() });
  const app = await openApp(STORE, server);
  await press(app, 'Book a list');
  await app.user.type(from(), 'Ledger two');
  await fill(app, 1, SHELF.code, '7');
  await send(app, 'Book a list');
  await expectAlert('Another system keeps these quantities. Change them there.');
  expect(from()).toHaveValue('Ledger two');
  await send(app, 'Book a list');
  await waitFor(() => expect(line(1).getByRole('spinbutton', { name: /^Quantity/ })).toBeInvalid());
});

test('after a conflict the entries stay, and the next try uses the newer version', async () => {
  let version = STORE_SOURCE.version;
  const server = stock({
    [`GET ${SOURCES}`]: () => ({ items: [{ ...STORE_SOURCE, version }], total: 1 }),
    [LIST]: () => {
      if (version > STORE_SOURCE.version) {
        return { source: STORE_SOURCE, changed: 1 };
      }
      version += 1;
      return problem(409, 'version.conflict');
    },
  });
  const app = await openApp(STORE, server);
  await press(app, 'Book a list');
  await app.user.type(from(), 'Ledger one');
  await fill(app, 1, SHELF.code, '7');
  await send(app, 'Book a list');
  await waitFor(() => expect(server.asked(`GET ${SOURCES}`)).toHaveLength(2));
  expect(line(1).getByRole('spinbutton', { name: /^Quantity/ })).toHaveValue('7');
  await waitFor(() => expect(inDialog().getByRole('button', { name: 'Book a list' })).not.toHaveAttribute('aria-disabled', 'true'));
  await send(app, 'Book a list');
  await closed();
  expect(server.sent(LIST)).toEqual([expect.objectContaining({ version: 5 }), expect.objectContaining({ version: 6 })]);
});

test('whoever only looks changes no source', async () => {
  await openApp(STORE, stock({ [`GET ${SOURCES}`]: kept }, [{ permission: 'ViewStock', facilityIds: null }]));
  expect(await screen.findByText(/^Ledger one keeps these quantities/)).toBeVisible();
  expect(screen.queryByRole('button', { name: 'Book a list' })).toBeNull();
  expect(screen.queryByRole('button', { name: 'Remove the other system' })).toBeNull();
});
