// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { FakeApi, type Handler, type Reply } from '../../../test/fakeApi';
import { OTHER_SITE, SITE, TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { MAIN_STORE, NEED, onParts, PARTS, SMALL_SEAL, STOCK_RIGHTS, SUPPLY, VAN, WAREHOUSES } from '../../../test/parts';
import { account, NORTH } from '../../../test/people';
import { screenOf } from '../../../test/screens';
import { orderAddress } from '../purchasing/purchasing';
import { vendorAddress } from '../vendors/vendors';

const ROUTE = `GET ${PARTS}/${SMALL_SEAL.id}/supply`;
const PAGE = `/parts/${SMALL_SEAL.id}?tab=supply`;
const NEEDED = `${PAGE}&store=${MAIN_STORE.id}&quantity=10`;
const LOCATIONS = { permission: 'ViewLocations' as const, facilityIds: null };
const ASK = { permission: 'RequestPurchases' as const, facilityIds: null };

const parts = (more: Record<string, Handler | Reply> = {}, permissions = [...STOCK_RIGHTS, LOCATIONS, ASK]) => onParts(new FakeApi({
  'GET /me': account({ permissions }),
  [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
})).on(more);
const headings = () => screen.getAllByRole('heading', { level: 3 }).map(({ textContent }) => textContent);
const closed = { ...NEED, options: NEED.options.map((option) => ({ ...option, isAllowed: false })) };

test('the page names the stores, the vendors, the last purchase and the last movements of a part', async () => {
  screenOf(1600);
  const server = parts();
  await openApp(PAGE, server);

  const store = within(await screen.findByRole('table', { name: 'Stores with this part' })).getByRole('row', { name: new RegExp(MAIN_STORE.name) });
  expect(within(store).getByRole('link', { name: MAIN_STORE.name })).toHaveAttribute('href', `/warehouses/${MAIN_STORE.id}`);
  expect(within(store).getAllByRole('cell').slice(1, 4).map(({ textContent }) => textContent)).toEqual(['4 pcs', '3 pcs', '1 pcs']);
  // Once as a vendor of the part, once as the vendor of the last purchase.
  const vendors = screen.getAllByRole('link', { name: 'Seal trade' }).map((link) => link.getAttribute('href'));
  expect(vendors).toEqual([SUPPLY.vendors?.[0]?.id, SUPPLY.lastPurchase?.vendor.id].map((id) => vendorAddress(id ?? '')));
  expect(screen.getByRole('link', { name: 'PO-000031' })).toHaveAttribute('href', orderAddress(SUPPLY.lastPurchase?.orderId ?? ''));
  expect(screen.getByText(/€12\.50/)).toBeVisible();
  expect(within(screen.getByRole('table', { name: 'Last movements' })).getAllByRole('row')).toHaveLength(2);
  expect(screen.getByRole('link', { name: 'All movements' })).toHaveAttribute('href', `/parts/${SMALL_SEAL.id}?tab=movements`);
  expect(server.asked(ROUTE)).toEqual(['']);
});

test('a store that misses some is offered a transfer before a purchase', async () => {
  const server = parts();
  const app = await openApp(NEEDED, server);

  expect(await screen.findByText('9 pcs are missing. Available there: 1 pcs.')).toBeVisible();
  expect(headings()).toEqual(['1. Transfer 6 pcs from Service van', '2. Buy 3 pcs']);
  const ask = new URL(screen.getByRole('link', { name: 'Ask for a purchase' }).getAttribute('href') ?? '', 'http://localhost');
  expect(Object.fromEntries(ask.searchParams)).toEqual({ ask: SMALL_SEAL.id, site: SITE.id, quantity: '3' });

  await app.user.click(await screen.findByRole('button', { name: 'Transfer from Service van · BOX, 6 pcs available' }));
  const dialog = within(screen.getByRole('dialog'));
  expect(dialog.getByRole('spinbutton', { name: /^Quantity/ })).toHaveValue('6');
  expect(dialog.getByRole('button', { name: /^Store/ })).toHaveTextContent(MAIN_STORE.name);
});

test('the quantity that is needed stands in the address, and zero is no quantity', async () => {
  const server = parts();
  const app = await openApp(`${PAGE}&store=${MAIN_STORE.id}`, server);
  const quantity = await screen.findByRole('spinbutton', { name: /^Quantity needed/ });
  await app.user.type(quantity, '0');
  await app.user.tab();
  await waitFor(() => expect(quantity).toBeInvalid());
  expect(server.asked(ROUTE)).toEqual(['']);

  await app.user.clear(quantity);
  await app.user.type(quantity, '10');
  await app.user.tab();
  expect(await screen.findByRole('heading', { name: '2. Buy 3 pcs' })).toBeVisible();
  expect(app.address()).toContain('quantity=10');
  expect(Object.fromEntries(new URLSearchParams(server.asked(ROUTE).at(-1)))).toEqual({ warehouseId: MAIN_STORE.id, quantity: '10' });
});

test('a store with enough needs no way to get more', async () => {
  await openApp(NEEDED, parts({ [ROUTE]: () => ({ ...SUPPLY, need: { ...NEED, available: 12, missing: 0, options: [] } }) }));
  expect(await screen.findByText('Main store has enough: 12 pcs are available.')).toBeVisible();
  expect(screen.queryByRole('heading', { level: 3 })).toBeNull();
});

const refused = async (permissions: Parameters<typeof parts>[1], more = {}) => {
  await openApp(NEEDED, parts({ [ROUTE]: () => ({ ...SUPPLY, need: closed }), ...more }, permissions));
  await screen.findByRole('heading', { name: '2. Buy 3 pcs' });
  expect(screen.queryByRole('button', { name: /^Transfer from/ })).toBeNull();
  expect(screen.queryByRole('link', { name: 'Ask for a purchase' })).toBeNull();
};

test('a way that the person may not take says which right is missing', async () => {
  await refused([{ permission: 'ViewStock', facilityIds: null }, { permission: 'TransferStock', facilityIds: [OTHER_SITE.id] }, LOCATIONS]);
  expect(screen.getByText(/^Not possible for you: a transfer needs the right/)).toBeVisible();
  expect(screen.getByText(/^Not possible for you: asking for a purchase needs a right/)).toBeVisible();
});

test('a transfer that only another system can make says so', async () => {
  await refused([...STOCK_RIGHTS, LOCATIONS]);
  expect(screen.getByText(/^Not possible here: another system keeps the stock/)).toBeVisible();
});

test('a store that is not in use gets nothing', async () => {
  await refused([...STOCK_RIGHTS, LOCATIONS, ASK], {
    [`GET ${WAREHOUSES}`]: () => ({ items: [{ ...MAIN_STORE, isActive: false }, VAN], total: 2 }),
  });
  expect(screen.getAllByText('Not possible: the store that needs it is not in use.')).toHaveLength(2);
});

test('what the person may not see is said in words', async () => {
  await openApp(PAGE, parts({ [ROUTE]: () => ({ ...SUPPLY, vendors: null, lastPurchase: null, seesPurchases: false }) }));
  expect(await screen.findByText('Not shown: you may not see vendors.')).toBeVisible();
  expect(screen.getByText('Not shown: you may not see purchases.')).toBeVisible();
});

test('a part that nobody sells or bought is not the same as a hidden one', async () => {
  await openApp(PAGE, parts({ [ROUTE]: () => ({ ...SUPPLY, vendors: [], lastPurchase: null }) }));
  expect(await screen.findByText('No vendor is linked with this part.')).toBeVisible();
  expect(screen.getByText('No order that you may see has brought this part yet.')).toBeVisible();
});

test('a hidden price is not a price of nothing', async () => {
  await openApp(PAGE, parts({ [ROUTE]: () => ({ ...SUPPLY, lastPurchase: SUPPLY.lastPurchase && { ...SUPPLY.lastPurchase, unitPrice: null, currency: null } }) }));
  expect(await screen.findByText('Not shown: you may not see prices at this site.')).toBeVisible();
});
