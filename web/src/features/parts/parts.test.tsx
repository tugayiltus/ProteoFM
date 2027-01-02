// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { ASSETS, BOOSTER, itemOf } from '../../../test/assets';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { SITE, TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { CATALOG, GREASE, LARGE_SEAL, MAIN_STORE, onParts, PARTS, SHELF, SMALL_SEAL, STOCK_RIGHTS, WAREHOUSES } from '../../../test/parts';
import { account, NORTH } from '../../../test/people';
import { chooseEntry, listOf, rowOf } from '../../../test/queries';

const LOOK_ONLY = [{ permission: 'ViewStock' as const, facilityIds: null }];
const LOCATIONS = { permission: 'ViewLocations' as const, facilityIds: null };
const ONE = `${PARTS}/${SMALL_SEAL.id}`;
const PAGE = `/parts/${SMALL_SEAL.id}`;

const catalog = (more: Record<string, Handler | Reply> = {}, permissions = [...STOCK_RIGHTS, LOCATIONS]) => onParts(new FakeApi({
  'GET /me': account({ permissions }),
  [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
  [`GET /orgs/${NORTH.id}/assets`]: () => ({ items: ASSETS.map(itemOf), total: ASSETS.length }),
})).on(more);

type App = Awaited<ReturnType<typeof openApp>>;
const press = async ({ user }: App, name: string | RegExp) => user.click(await screen.findByRole('button', { name }));
const inDialog = () => within(screen.getByRole('dialog'));
/** What the server got without reading. */
const changes = (server: FakeApi) => server.calls.filter(({ route }) => !route.startsWith('GET '));

test('two parts with the same name stand in the list with their SKU, and the quantities have their unit', async () => {
  await openApp('/parts', catalog());

  const small = await rowOf(SMALL_SEAL.sku);
  expect(small.getByRole('link', { name: 'Shaft seal' })).toHaveAttribute('href', PAGE);
  expect(small.getByText('4 pcs')).toBeVisible();
  expect(small.getByText('3 pcs')).toBeVisible();
  expect(small.getByText('1 pcs')).toBeVisible();
  expect(small.getByText('€12.50')).toBeVisible();
  // One is free, and the order is due at three.
  expect(small.getByText('Low stock')).toBeVisible();
  expect((await rowOf(LARGE_SEAL.sku)).getByRole('link', { name: 'Shaft seal' })).toHaveAttribute('href', `/parts/${LARGE_SEAL.id}`);
  const grease = await rowOf(GREASE.sku);
  expect(grease.getAllByText('1.5 kg')).toHaveLength(2);
  expect(grease.getByText('Out of use')).toBeVisible();
});

test('whoever may not see costs gets no column for them', async () => {
  const items = CATALOG.map((part) => ({ ...part, unitCost: null, currency: null }));
  await openApp('/parts', catalog({ [`GET ${PARTS}`]: () => ({ items, total: items.length }) }, LOOK_ONLY));

  await rowOf(SMALL_SEAL.sku);
  expect(screen.queryByRole('columnheader', { name: 'Unit cost' })).toBeNull();
});

test('the cards show the same parts, each with its SKU in the name of its link', async () => {
  const app = await openApp('/parts', catalog());
  await rowOf(SMALL_SEAL.sku);
  await app.user.click(screen.getByRole('radio', { name: 'Cards' }));

  expect(await screen.findByRole('link', { name: 'SEAL-25 · Shaft seal' })).toHaveAttribute('href', PAGE);
  expect(screen.getByRole('link', { name: 'SEAL-40 · Shaft seal' })).toHaveAttribute('href', `/parts/${LARGE_SEAL.id}`);
  expect(screen.queryByRole('table')).toBeNull();
  expect(app.address()).toContain('view=cards');
});

test('a group leads to the list of its parts, and parts without a value have no link', async () => {
  const server = catalog();
  const app = await openApp('/parts?view=groups', server);

  expect(await screen.findByText('Not filled in')).toBeVisible();
  await app.user.click(screen.getByRole('link', { name: 'Seals' }));
  await waitFor(() => expect(server.asked(`GET ${PARTS}`).at(-1)).toBe('category=Seals&page=1&pageSize=25'));
  expect(await screen.findByText('Category: Seals')).toBeVisible();
  await press(app, 'Show all parts again');
  await waitFor(() => expect(server.asked(`GET ${PARTS}`).at(-1)).toBe('page=1&pageSize=25'));
});

test('stores are a group too', async () => {
  const server = catalog();
  await openApp('/parts?view=groups&by=Warehouse', server);

  expect(await screen.findByRole('link', { name: MAIN_STORE.name })).toHaveAttribute('href', expect.stringContaining(`warehouse=${MAIN_STORE.id}`));
  expect(server.asked(`GET ${PARTS}/groups`)).toEqual(['by=Warehouse&page=1&pageSize=25']);
});

test('the search and the asset in the address go to the server', async () => {
  const server = catalog();
  await openApp(`/parts?search=nordic&asset=${BOOSTER.id}&state=active`, server);

  await waitFor(() => expect(server.asked(`GET ${PARTS}`)).toEqual([`search=nordic&assetId=${BOOSTER.id}&isActive=true&page=1&pageSize=25`]));
  expect(await screen.findByText('Only parts of one asset')).toBeVisible();
});

test('a code opens its part and moves no stock', async () => {
  const server = catalog({ [`GET ${PARTS}/lookup`]: () => SMALL_SEAL });
  const app = await openApp('/parts', server);
  await press(app, 'Find by code');
  await app.user.type(inDialog().getByRole('textbox', { name: /^Code/ }), ' 8690000000251 ');
  await app.user.click(inDialog().getByRole('button', { name: 'Open the part' }));

  expect(await screen.findByRole('heading', { level: 1, name: SMALL_SEAL.name })).toBeVisible();
  expect(app.address()).toBe(PAGE);
  expect(server.asked(`GET ${PARTS}/lookup`)).toEqual(['code=8690000000251']);
  expect(changes(server)).toEqual([]);
});

test('a code that no part has is said in the dialog', async () => {
  const app = await openApp('/parts', catalog({ [`GET ${PARTS}/lookup`]: () => problem(404, 'not_found') }));
  await press(app, 'Find by code');
  await app.user.type(inDialog().getByRole('textbox', { name: /^Code/ }), 'nothing');
  await app.user.click(inDialog().getByRole('button', { name: 'Open the part' }));

  await expectAlert('This item does not exist any more.');
  expect(app.address()).toBe('/parts');
});

test('the page of a part shows its details, its levels, its equivalents with the reason and its assets', async () => {
  await openApp(PAGE, catalog());

  expect(await screen.findByRole('heading', { level: 1, name: 'Shaft seal' })).toBeVisible();
  expect(screen.getAllByText(SMALL_SEAL.sku)[0]).toBeVisible();
  expect(screen.getByText('25 mm')).toBeVisible();
  expect(screen.getByText('7 days')).toBeVisible();
  expect(screen.getByText('10 pcs')).toBeVisible();
  const figure = (name: string) => screen.getByText(name).parentElement;
  expect(figure('On hand')).toHaveTextContent('4 pcs');
  expect(figure('Available')).toHaveTextContent(/1 pcs.*Low stock/);
  const equivalents = within(screen.getByRole('list', { name: 'Equivalent parts' }));
  expect(equivalents.getByRole('link', { name: 'Shaft seal' })).toHaveAttribute('href', `/parts/${LARGE_SEAL.id}`);
  expect(equivalents.getByText(LARGE_SEAL.sku)).toBeVisible();
  expect(equivalents.getByText('Reason: With the adapter ring only.')).toBeVisible();
  // Without a right to open assets the name stays a text.
  expect(within(screen.getByRole('list', { name: 'Assets with this part' })).queryByRole('link')).toBeNull();
});

test('a person who may only look finds nothing to change', async () => {
  const app = await openApp(PAGE, catalog({}, LOOK_ONLY));
  await screen.findByRole('heading', { level: 1, name: 'Shaft seal' });
  for (const tab of ['Stock', 'Ledger', 'Details']) {
    await app.user.click(screen.getByRole('tab', { name: tab }));
    await waitFor(() => expect(screen.queryByRole('status', { name: 'Loading' })).toBeNull());
    for (const name of [/^Receive/, /^Count/, /^Transfer/, /^Take back/, /^Add /, /^Link /, /^Remove /, /^Edit/, /^Actions for/]) {
      expect(screen.queryByRole('button', { name })).toBeNull();
    }
  }
  expect(screen.queryByRole('link', { name: 'Edit' })).toBeNull();
});

test('an equivalent part needs a reason, and the part itself is no choice', async () => {
  const route = `POST ${ONE}/equivalents`;
  const server = catalog({ [route]: () => undefined });
  const app = await openApp(PAGE, server);
  await press(app, 'Add an equivalent part');
  const part = inDialog().getByRole('combobox', { name: /^Part/ });
  await app.user.click(part);
  expect(await screen.findByRole('option', { name: 'GREASE · Bearing grease', hidden: true })).toBeInTheDocument();
  expect(screen.queryByRole('option', { name: 'SEAL-25 · Shaft seal', hidden: true })).toBeNull();
  await chooseEntry(app.user, part, 'SEAL-40 · Shaft seal');
  await app.user.click(inDialog().getByRole('button', { name: 'Add' }));
  expect(server.sent(route)).toHaveLength(0);

  await app.user.type(inDialog().getByRole('textbox', { name: /^Reason/ }), ' Same shaft. ');
  await app.user.click(inDialog().getByRole('button', { name: 'Add' }));
  await waitFor(() => expect(server.sent(route)).toEqual([{ equivalentId: LARGE_SEAL.id, reason: 'Same shaft.' }]));
});

test('an equivalent part and an asset are taken away only after a question', async () => {
  const equivalent = `DELETE ${ONE}/equivalents/${LARGE_SEAL.id}`;
  const asset = `DELETE ${ONE}/assets/${BOOSTER.id}`;
  const server = catalog({ [equivalent]: () => undefined, [asset]: () => undefined });
  const app = await openApp(PAGE, server);
  for (const [route, name] of [[equivalent, `Remove ${LARGE_SEAL.sku}`], [asset, `Remove ${BOOSTER.code}`]] as const) {
    await press(app, name);
    const question = await screen.findByRole('alertdialog', { name });
    expect(server.sent(route)).toHaveLength(0);
    await app.user.click(within(question).getByRole('button', { name }));
    await waitFor(() => expect(server.sent(route)).toHaveLength(1));
    await waitFor(() => expect(screen.queryByRole('alertdialog')).toBeNull());
  }
});

test('an asset is linked to the part', async () => {
  const route = `POST ${ONE}/assets`;
  const server = catalog({ [route]: () => undefined });
  const app = await openApp(PAGE, server);
  await press(app, 'Link an asset');
  const site = inDialog().getByRole('button', { name: /^Site/ });
  await app.user.click(site);
  await app.user.click(await listOf(site).findByRole('option', { name: SITE.name, hidden: true }));
  await chooseEntry(app.user, await inDialog().findByRole('combobox', { name: /^Asset/ }), `${BOOSTER.name} (${BOOSTER.code})`);
  await app.user.click(inDialog().getByRole('button', { name: 'Add' }));
  await waitFor(() => expect(server.sent(route)).toEqual([{ assetId: BOOSTER.id }]));
});

test('a new part sends what was typed, with its properties, and opens its page', async () => {
  const route = `POST ${PARTS}`;
  const server = catalog({ [route]: () => ({ part: SMALL_SEAL, equivalents: [], assets: [] }) });
  const app = await openApp('/parts/new', server);
  await app.user.type(await screen.findByRole('textbox', { name: /^SKU/ }), 'SEAL-25');
  await app.user.type(screen.getByRole('textbox', { name: /^Name/ }), 'Shaft seal');
  await press(app, 'Add a property');
  await app.user.type(screen.getByRole('textbox', { name: /^Property 1/ }), 'Diameter');
  await app.user.type(screen.getByRole('textbox', { name: /^Value of property 1/ }), '25 mm');
  await app.user.type(screen.getByRole('spinbutton', { name: /^Reorder point/ }), '3');
  await press(app, 'Save');
  // Without a target nobody could say how much to order.
  expect(server.sent(route)).toHaveLength(0);

  await app.user.type(screen.getByRole('spinbutton', { name: /^Maximum/ }), '10');
  await press(app, 'Save');
  await waitFor(() => expect(app.address()).toBe(PAGE));
  expect(server.sent(route)).toEqual([{
    sku: 'SEAL-25', name: 'Shaft seal', unit: 'Piece', category: null, barcode: null, properties: [{ name: 'Diameter', value: '25 mm' }],
    supplierName: null, supplierCode: null, leadTimeDays: null, minimumStock: null, maximumStock: 10, reorderPoint: 3, unitCost: null, currency: null,
  }]);
});

test('the same property twice is refused before anything is sent', async () => {
  const server = catalog();
  const app = await openApp(`${PAGE}/edit`, server);
  await press(app, 'Add a property');
  await app.user.type(screen.getByRole('textbox', { name: /^Property 2/ }), 'diameter');
  await app.user.type(screen.getByRole('textbox', { name: /^Value of property 2/ }), '30 mm');
  await press(app, 'Save');

  expect((await screen.findAllByText('This property is already in the list.'))[0]).toBeVisible();
  expect(changes(server)).toEqual([]);
});

test('taking a property away leaves the focus at the button that adds one', async () => {
  const app = await openApp(`${PAGE}/edit`, catalog());
  await press(app, 'Remove property 1');
  expect(screen.queryByRole('textbox', { name: /^Property 1/ })).toBeNull();
  expect(screen.getByRole('button', { name: 'Add a property' })).toHaveFocus();
});

test('the change of a part sends the version that the person has seen, and says that somebody else was faster', async () => {
  const route = `PUT ${ONE}`;
  const server = catalog({ [route]: () => problem(409, 'version.conflict') });
  const app = await openApp(`${PAGE}/edit`, server);
  const name = await screen.findByRole('textbox', { name: /^Name/ });
  await app.user.clear(name);
  await app.user.type(name, 'Seal of the shaft');
  await press(app, 'Save');

  await waitFor(() => expect(server.sent(route)).toEqual([expect.objectContaining({ name: 'Seal of the shaft', isActive: true, version: 2 })]));
  expect(await screen.findByRole('button', { name: 'Load the current version' })).toBeVisible();
  expect(name).toHaveValue('Seal of the shaft');
});

test('something is received for the part of the page', async () => {
  const route = `POST ${PARTS.replace('/parts', '/stock')}/receive`;
  const server = catalog({ [route]: () => undefined });
  const app = await openApp(PAGE, server);
  await press(app, 'Receive');
  expect(inDialog().getByText('SEAL-25 · Shaft seal')).toBeVisible();
  const store = await inDialog().findByRole('button', { name: /^Store/ });
  await app.user.click(store);
  await app.user.click(await listOf(store).findByRole('option', { name: new RegExp(MAIN_STORE.name), hidden: true }));
  const bin = inDialog().getByRole('button', { name: /^Bin/ });
  await waitFor(() => expect(bin).toBeEnabled());
  await app.user.click(bin);
  // A bin out of use takes nothing any more.
  await listOf(bin).findByRole('option', { name: SHELF.code, hidden: true });
  expect(listOf(bin).queryByRole('option', { name: 'A-03', hidden: true })).toBeNull();
  await app.user.click(listOf(bin).getByRole('option', { name: SHELF.code, hidden: true }));
  await app.user.type(inDialog().getByRole('spinbutton', { name: /^Quantity/ }), '6');
  await app.user.click(inDialog().getByRole('button', { name: 'Receive' }));
  await waitFor(() => expect(server.sent(route)).toEqual([{ partId: SMALL_SEAL.id, binId: SHELF.id, quantity: 6, reason: null }]));
});

test('warehouses that cannot be read for the filter are an error, and the parts stay', async () => {
  await openApp('/parts', catalog({ [`GET ${WAREHOUSES}`]: () => problem(403, 'auth.forbidden') }));
  await expectAlert('You are not allowed to do this.');
  expect(await rowOf(SMALL_SEAL.sku)).toBeDefined();
});

test('a price of less than a cent keeps its digits', async () => {
  const items = [{ ...SMALL_SEAL, unitCost: 0.0125, currency: 'TRY' }];
  await openApp('/parts', catalog({ [`GET ${PARTS}`]: () => ({ items, total: 1 }) }));
  expect((await rowOf(SMALL_SEAL.sku)).getByText('TRY 0.0125')).toBeVisible();
});
