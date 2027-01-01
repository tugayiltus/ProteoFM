// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { BOOSTER, itemOf } from '../../../test/assets';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { SITE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { MAIN_STORE, OLD_QUICK_SEAL, onParts, QUICK_PARTS, QUICK_SEAL, SMALL_SEAL, UNKNOWN_QUICK_GREASE, VAN } from '../../../test/parts';
import { account, NORTH } from '../../../test/people';
import { onPurchases } from '../../../test/purchasing';
import { chooseEntry, rowOf } from '../../../test/queries';
import type { Permission } from '../../api/session';

const PAGE = '/quick-parts';
const LIST = `GET ${QUICK_PARTS}`;
const TITLE = 'Quick parts';

const store = (permissions: readonly Permission[] = ['ViewStock'], more: Record<string, Handler | Reply> = {}) => (
  onPurchases(onParts(new FakeApi({}))).on({
    'GET /me': account({ permissions: permissions.map((permission) => ({ permission, facilityIds: null })) }),
    [`GET /orgs/${NORTH.id}/assets/${BOOSTER.id}`]: () => BOOSTER,
    ...more,
  })
);

const lastQuestion = (server: FakeApi) => new URLSearchParams(server.asked(LIST).at(-1));

test('the menu leads to the parts, and each one names its numbers, its assets and its source', async () => {
  const { user, address } = await openApp('/parts', store());
  const [menu] = await screen.findAllByRole('navigation');
  await user.click(within(menu as HTMLElement).getByRole('link', { name: TITLE }));
  await waitFor(() => expect(address()).toBe(PAGE));
  // The page before it names the same part and stays until this one is loaded.
  await screen.findByRole('table', { name: TITLE });
  const row = await rowOf(QUICK_SEAL.sku);
  expect(row.getByRole('link', { name: SMALL_SEAL.name })).toHaveAttribute('href', `/parts/${SMALL_SEAL.id}`);
  for (const text of [SMALL_SEAL.sku, QUICK_SEAL.outsideCode, 'NW-25', 'Rubber', `${BOOSTER.code} · ${BOOSTER.name}`, MAIN_STORE.name, QUICK_SEAL.sourceSystem]) {
    expect(row.getByText(text)).toBeInTheDocument();
  }

  // Its page asks for a right that this person does not have.
  expect(row.queryByRole('link', { name: `${BOOSTER.code} · ${BOOSTER.name}` })).toBeNull();
});

test('the stock always comes with its time, and an old or a missing figure says so', async () => {
  await openApp(PAGE, store());
  expect((await rowOf(QUICK_SEAL.sku)).getByText(/^12 pcs, counted .*2027/)).toBeInTheDocument();
  expect((await rowOf(OLD_QUICK_SEAL.sku)).getByText(/^Old figure: 5 pcs on .*2026.*Ask before you count on it\.$/)).toBeInTheDocument();
  expect((await rowOf(UNKNOWN_QUICK_GREASE.sku)).getByText('Not known: the outside system never said.')).toBeInTheDocument();
  expect(screen.getByText(/it holds nothing back and it is not certain/)).toBeInTheDocument();
  const table = within(screen.getByRole('table', { name: TITLE }));
  expect(table.queryByText(/reserved|available/i)).toBeNull();
});

test('search and store stand in the address and go to the server', async () => {
  const server = store();
  const { user, address } = await openApp(PAGE, server);
  await rowOf(QUICK_SEAL.sku);
  await user.type(screen.getByRole('searchbox', { name: 'Search by name or number' }), 'HS-25');
  await waitFor(() => expect(lastQuestion(server).get('search')).toBe('HS-25'));
  await user.click(screen.getByRole('button', { name: /^Store/ }));
  await user.click(await screen.findByRole('option', { name: `${VAN.code} · ${VAN.name}`, hidden: true }));
  await waitFor(() => expect(lastQuestion(server).get('warehouseId')).toBe(VAN.id));
  expect(lastQuestion(server).get('search')).toBe('HS-25');
  expect(address()).toContain(`warehouse=${VAN.id}`);
});

test('the parts of one asset are found by the asset in the address', async () => {
  const server = store(['ViewStock', 'ViewAssets', 'ViewAssetNames']);
  await openApp(`${PAGE}?asset=${BOOSTER.id}`, server);
  const row = await rowOf(QUICK_SEAL.sku);
  expect(lastQuestion(server).get('assetId')).toBe(BOOSTER.id);
  expect(row.getByRole('link', { name: `${BOOSTER.code} · ${BOOSTER.name}` })).toHaveAttribute('href', `/assets/${BOOSTER.id}`);
});

test('an asset chosen as a filter keeps the focus and goes to the server', async () => {
  const server = store(['ViewStock', 'ViewAssets', 'ViewAssetNames'], {
    [`GET /orgs/${NORTH.id}/assets`]: () => ({ items: [itemOf(BOOSTER)], total: 1 }),
  });
  const { user } = await openApp(PAGE, server);
  await chooseEntry(user, await screen.findByRole('combobox', { name: /^Asset/ }), `${BOOSTER.name} (${BOOSTER.code})`);
  await waitFor(() => expect(lastQuestion(server).get('assetId')).toBe(BOOSTER.id));
});

test('who may not see assets gets no choice of an asset and no hidden filter', async () => {
  const server = store();
  await openApp(`${PAGE}?asset=${BOOSTER.id}`, server);
  await rowOf(QUICK_SEAL.sku);
  expect(lastQuestion(server).has('assetId')).toBe(false);
  expect(screen.queryByRole('combobox', { name: /^Asset/ })).toBeNull();
});

test('whoever orders starts the order with the site and the part', async () => {
  await openApp(PAGE, store(['ViewStock', 'RequestPurchases', 'ManagePurchases']));
  expect((await rowOf(QUICK_SEAL.sku)).getByRole('link', { name: `Order ${SMALL_SEAL.sku}` }))
    .toHaveAttribute('href', `/purchasing/orders/new?site=${SITE.id}&part=${SMALL_SEAL.id}`);
});

test('whoever only asks for purchases starts a request', async () => {
  await openApp(PAGE, store(['ViewStock', 'RequestPurchases']));
  const row = await rowOf(QUICK_SEAL.sku);
  expect(row.getByRole('link', { name: `Ask for ${SMALL_SEAL.sku}` }))
    .toHaveAttribute('href', `/purchasing?ask=${SMALL_SEAL.id}&site=${SITE.id}&quantity=1`);
  expect(row.queryByRole('link', { name: `Order ${SMALL_SEAL.sku}` })).toBeNull();
});

test('whoever may do neither sees the part without a way to an order', async () => {
  await openApp(PAGE, store());
  const row = await rowOf(QUICK_SEAL.sku);
  expect(row.queryByRole('link', { name: /^(Order|Ask for) / })).toBeNull();
});

test('without a part the page says so', async () => {
  await openApp(PAGE, store(['ViewStock'], { [LIST]: () => ({ items: [], total: 0 }) }));
  expect(await screen.findByRole('heading', { name: 'No part matches this selection.' })).toBeInTheDocument();
});

test('a refusal of the server stands in words', async () => {
  await openApp(PAGE, store(['ViewStock'], { [LIST]: () => problem(403, 'auth.forbidden') }));
  await expectAlert('You are not allowed to do this.');
});

test('without the right to see the stock the page is closed', async () => {
  const server = store(['ViewReports']);
  await openApp(PAGE, server);
  expect(await screen.findByRole('heading', { name: 'This page is not open to you' })).toBeInTheDocument();
  expect(server.asked(LIST)).toEqual([]);
});
