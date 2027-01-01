// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { beforeEach, expect, test, vi } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { SITE, TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import {
  DISMISSED, DRAWER, HELD, HIDDEN_ISSUE, ISSUED, LARGE_ON_SHELF, LARGE_SEAL, MAIN_STORE, ON_SHELF, onParts, PROPOSAL, SHELF, SMALL_SEAL, STOCK, STOCK_RIGHTS, VAN, VAN_BOX,
  WAREHOUSES,
} from '../../../test/parts';
import { account, NORTH } from '../../../test/people';
import { listOf, rowOf } from '../../../test/queries';
import { saveFile } from '../../shell/saveFile';

vi.mock('../../shell/saveFile', () => ({ saveFile: vi.fn() }));
beforeEach(() => vi.mocked(saveFile).mockClear());

const STORE = `/warehouses/${MAIN_STORE.id}`;
const PROPOSAL_PAGE = `/stock/proposals/${PROPOSAL.id}`;
const LOOK_ONLY = [{ permission: 'ViewStock' as const, facilityIds: null }];
const LOCATIONS = { permission: 'ViewLocations' as const, facilityIds: null };
const WORK = { permission: 'ViewWorkOrders' as const, facilityIds: null };

const stores = (more: Record<string, Handler | Reply> = {}, permissions = [...STOCK_RIGHTS, LOCATIONS]) => onParts(new FakeApi({
  'GET /me': account({ permissions }),
  [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
})).on(more);

type App = Awaited<ReturnType<typeof openApp>>;
const press = async ({ user }: App, name: string | RegExp) => user.click(await screen.findByRole('button', { name }));
const inDialog = () => within(screen.getByRole('dialog'));
const send = async ({ user }: App, name: string) => user.click(inDialog().getByRole('button', { name }));
const quantity = (name = /^Quantity/) => inDialog().getByRole('spinbutton', { name });
const act = async ({ user }: App, line: string, action: string) => {
  const trigger = await screen.findByRole('button', { name: `Actions for ${line}` });
  await user.click(trigger);
  await user.click(await listOf(trigger).findByRole('menuitem', { name: action, hidden: true }));
};
const choose = async ({ user }: App, field: RegExp, option: string | RegExp) => {
  const selector = inDialog().getByRole('button', { name: field });
  await waitFor(() => expect(selector).toBeEnabled());
  await user.click(selector);
  await user.click(await listOf(selector).findByRole('option', { name: option, hidden: true }));
};
const closed = () => waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());

test('the stores have their site, and lead to the proposals and the slow parts', async () => {
  const server = stores();
  const app = await openApp('/warehouses', server);

  expect((await rowOf(MAIN_STORE.name)).getByText(SITE.name)).toBeVisible();
  expect(screen.getByRole('link', { name: 'Order proposals' })).toHaveAttribute('href', '/stock/proposals');
  expect(screen.getByRole('link', { name: 'Slow parts' })).toHaveAttribute('href', '/stock/slow');
  await press(app, 'Add a store');
  expect(inDialog().getByRole('button', { name: /^Site/ })).toBeVisible();
});

test('a store is added in its site', async () => {
  const route = `POST ${WAREHOUSES}`;
  const server = stores({ [route]: () => MAIN_STORE });
  const app = await openApp('/warehouses', server);
  await press(app, 'Add a store');
  await choose(app, /^Site/, SITE.name);
  await app.user.type(inDialog().getByRole('textbox', { name: /^Code/ }), 'NEW');
  await app.user.type(inDialog().getByRole('textbox', { name: /^Name/ }), 'New store');
  await send(app, 'Save');
  await closed();
  expect(server.sent(route)).toEqual([{ facilityId: SITE.id, code: 'NEW', name: 'New store' }]);
});

test('a store that still holds something says why it cannot be taken out of use', async () => {
  const route = `PUT ${WAREHOUSES}/${MAIN_STORE.id}`;
  const server = stores({ [route]: () => problem(409, 'warehouse.not_empty') });
  const app = await openApp(STORE, server);
  await press(app, 'Edit');
  expect(inDialog().getByText('It can be taken out of use only when it is empty.')).toBeVisible();
  await app.user.click(inDialog().getByRole('checkbox', { name: /^In use/ }));
  await send(app, 'Save');
  await waitFor(() => expect(server.sent(route)).toEqual([{ code: 'MAIN', name: 'Main store', isActive: false, version: 3 }]));
  await expectAlert('There is still stock here. Move it away first.');
  expect(screen.getByRole('dialog')).toBeVisible();
});

test('an address of no store says so', async () => {
  await openApp(`/warehouses/${HELD.id}`, stores());
  await expectAlert('This item does not exist any more.');
});

test('the stock tells what lies there, what work holds and what is free', async () => {
  await openApp(STORE, stores());

  const line = await rowOf(SMALL_SEAL.sku);
  expect(line.getByText('4 pcs')).toBeVisible();
  expect(line.getByText('3 pcs')).toBeVisible();
  expect(line.getByText('1 pcs')).toBeVisible();
  expect((await rowOf(LARGE_SEAL.sku)).getAllByText('9 pcs')).toHaveLength(2);
});

test('a count that differs from the ledger needs a reason, an equal one does not', async () => {
  const route = `POST ${STOCK}/count`;
  const server = stores({ [route]: () => undefined });
  const app = await openApp(STORE, server);
  await act(app, 'SEAL-25, A-01', 'Count');
  expect(inDialog().getByText('The ledger says 4 pcs.')).toBeVisible();
  await app.user.type(quantity(/^Counted quantity/), '3');
  await send(app, 'Count');
  expect((await screen.findAllByText('Fill in this field.'))[0]).toBeVisible();
  expect(server.sent(route)).toHaveLength(0);

  await app.user.type(inDialog().getByRole('textbox', { name: /^Reason/ }), 'One is broken.');
  await send(app, 'Count');
  await closed();
  await act(app, 'SEAL-40, A-01', 'Count');
  await app.user.type(quantity(/^Counted quantity/), '9');
  await send(app, 'Count');
  await closed();
  expect(server.sent(route)).toEqual([
    { partId: SMALL_SEAL.id, binId: SHELF.id, counted: 3, reason: 'One is broken.' },
    { partId: LARGE_SEAL.id, binId: SHELF.id, counted: 9, reason: null },
  ]);
});

test('a quantity changes on the screen only when the server says so', async () => {
  let lines = [ON_SHELF];
  let answer: (reply: Reply) => void = () => undefined;
  const server = stores({
    [`GET ${STOCK}`]: () => ({ items: lines, total: lines.length }),
    [`POST ${STOCK}/transfer`]: () => new Promise<Reply>((resolve) => { answer = resolve; }),
  });
  const app = await openApp(STORE, server);
  await act(app, 'SEAL-25, A-01', 'Transfer');
  expect(inDialog().getByText('From Main store · A-01, available: 1 pcs')).toBeVisible();
  await choose(app, /^Bin/, DRAWER.code);
  await app.user.type(quantity(), '1');
  await send(app, 'Transfer');
  await waitFor(() => expect(server.sent(`POST ${STOCK}/transfer`)).toHaveLength(1));
  expect(screen.getByText('4 pcs')).toBeInTheDocument();

  lines = [{ ...ON_SHELF, onHand: 3 }, { ...ON_SHELF, binId: DRAWER.id, binCode: DRAWER.code, onHand: 1, reserved: 0 }];
  answer(undefined);
  await closed();
  expect(await screen.findByText(DRAWER.code)).toBeVisible();
  expect(screen.queryByText('4 pcs')).toBeNull();
});

test('parts go to a bin of another store, and the bin where they lie is no choice', async () => {
  const route = `POST ${STOCK}/transfer`;
  const server = stores({ [route]: () => undefined });
  const app = await openApp(STORE, server);
  await act(app, 'SEAL-25, A-01', 'Transfer');
  const bin = inDialog().getByRole('button', { name: /^Bin/ });
  await app.user.click(bin);
  await listOf(bin).findByRole('option', { name: DRAWER.code, hidden: true });
  expect(listOf(bin).queryByRole('option', { name: SHELF.code, hidden: true })).toBeNull();
  await app.user.keyboard('{Escape}');
  await choose(app, /^Store/, new RegExp(VAN.name));
  await choose(app, /^Bin/, VAN_BOX.code);
  await app.user.type(quantity(), '1');
  await send(app, 'Transfer');
  await closed();
  expect(server.sent(route)).toEqual([{ partId: SMALL_SEAL.id, fromBinId: SHELF.id, toBinId: VAN_BOX.id, quantity: 1, reason: null }]);
});

test('a refused transfer keeps the entry, says why and reads the stock again', async () => {
  const server = stores({ [`POST ${STOCK}/transfer`]: () => problem(409, 'stock.not_enough') });
  const app = await openApp(STORE, server);
  await act(app, 'SEAL-25, A-01', 'Transfer');
  await choose(app, /^Bin/, DRAWER.code);
  await app.user.type(quantity(), '2');
  const asked = server.asked(`GET ${STOCK}`).length;
  await send(app, 'Transfer');

  await expectAlert('There is not enough available in this bin.');
  expect(quantity()).toHaveValue('2');
  await waitFor(() => expect(server.asked(`GET ${STOCK}`).length).toBeGreaterThan(asked));
});

test('half a piece is explained beside the quantity', async () => {
  const app = await openApp(STORE, stores({
    [`POST ${STOCK}/transfer`]: () => problem(400, 'validation.failed', { errors: { quantity: ['not_supported'] } }),
  }));
  await act(app, 'SEAL-25, A-01', 'Transfer');
  await choose(app, /^Bin/, DRAWER.code);
  await app.user.type(quantity(), '0.5');
  await send(app, 'Transfer');
  expect((await screen.findAllByText(/Some units are counted whole only/))[0]).toBeVisible();
});

test('a transfer that is sent again after a lost connection keeps its key, so it counts once', async () => {
  const route = `POST ${STOCK}/transfer`;
  let isOnline = false;
  const server = stores({ [route]: () => {
    if (!isOnline) {
      throw new TypeError('Failed to fetch');
    }
    return problem(409, 'idempotency.replayed');
  } });
  const app = await openApp(STORE, server);
  await act(app, 'SEAL-25, A-01', 'Transfer');
  await choose(app, /^Bin/, DRAWER.code);
  await app.user.type(quantity(), '1');
  await send(app, 'Transfer');
  expect(await screen.findByText(/It is not certain that this was saved/)).toBeVisible();
  isOnline = true;
  await waitFor(() => expect(inDialog().getByRole('button', { name: 'Transfer' })).not.toHaveAttribute('aria-disabled', 'true'));
  await send(app, 'Transfer');
  await closed();

  const keys = server.calls.filter((call) => call.route === route).map(({ headers }) => headers.get('Idempotency-Key'));
  expect(keys).toHaveLength(2);
  expect(keys[0]).toBeTruthy();
  expect(keys[1]).toBe(keys[0]);
});

test('a person who may only look finds the stock and its files, but nothing to change', async () => {
  const app = await openApp(STORE, stores({}, LOOK_ONLY));
  await rowOf(SMALL_SEAL.sku);
  for (const name of [/^Receive/, /^Count/, /^Edit/, /^Actions for/]) {
    expect(screen.queryByRole('button', { name })).toBeNull();
  }
  await app.user.click(screen.getByRole('tab', { name: 'Reserved for work' }));
  await rowOf(SMALL_SEAL.sku);
  expect(screen.queryByRole('button', { name: /^(Hand out|Release)/ })).toBeNull();
  await app.user.click(screen.getByRole('tab', { name: 'Bins' }));
  expect(await screen.findByText(SHELF.code)).toBeVisible();
  expect(screen.queryByRole('button', { name: /^(Edit|Add)/ })).toBeNull();
});

test('each right has its own button', async () => {
  const [view] = LOOK_ONLY;
  const app = await openApp(STORE, stores({}, [...(view ? [view] : []), { permission: 'TransferStock', facilityIds: [SITE.id] }]));
  const trigger = await screen.findByRole('button', { name: 'Actions for SEAL-25, A-01' });
  await app.user.click(trigger);
  expect(await listOf(trigger).findByRole('menuitem', { name: 'Transfer', hidden: true })).toBeInTheDocument();
  expect(listOf(trigger).queryByRole('menuitem', { name: 'Count', hidden: true })).toBeNull();
  expect(screen.queryByRole('button', { name: 'Receive' })).toBeNull();
});

test('the ledger shows what came and went, and never the work that the server does not name', async () => {
  const server = stores({}, [...STOCK_RIGHTS, WORK]);
  await openApp(`${STORE}?tab=movements`, server);

  const table = within(await screen.findByRole('table', { name: 'Ledger' }));
  expect(table.getByText('-2 pcs')).toBeVisible();
  expect(table.getByText('+1 pcs')).toBeVisible();
  expect(table.getByText('One had fallen behind the shelf.')).toBeVisible();
  expect(table.getAllByRole('link', { name: ISSUED.workOrderNumber ?? '' })).toHaveLength(1);
  const hidden = within(table.getByText('-1 pcs').closest('tr') as HTMLElement);
  expect(HIDDEN_ISSUE.workOrderNumber).toBeNull();
  expect(hidden.getAllByRole('link').map(({ textContent }) => textContent)).toEqual([SMALL_SEAL.name]);
});

test('a store keeper without a right to open work sees its number, but no link', async () => {
  await openApp(`${STORE}?tab=reservations`, stores());

  const held = await rowOf(SMALL_SEAL.sku);
  expect(held.getByText(HELD.workOrderNumber ?? '')).toBeVisible();
  expect(held.queryByRole('link', { name: HELD.workOrderNumber ?? '' })).toBeNull();
  // Only whoever plans the work gives up what it holds.
  expect(held.queryByRole('button', { name: /^Release/ })).toBeNull();
});

test('the ledger can show one kind of movement', async () => {
  const server = stores();
  await openApp(`${STORE}?tab=movements&kind=Count`, server);

  const table = within(await screen.findByRole('table', { name: 'Ledger' }));
  expect(table.queryByText('-2 pcs')).toBeNull();
  expect(server.asked(`GET ${STOCK}/movements`)).toEqual([`warehouseId=${MAIN_STORE.id}&kind=Count&page=1&pageSize=25`]);
});

test('what work holds is handed out', async () => {
  const route = `POST ${STOCK}/issue`;
  const server = stores({ [route]: () => undefined });
  const app = await openApp(`${STORE}?tab=reservations`, server);
  await press(app, 'Hand out SEAL-25');
  expect(quantity()).toHaveValue('3');
  await app.user.clear(quantity());
  await app.user.type(quantity(), '2');
  await send(app, 'Hand out');
  await closed();
  expect(server.sent(route)).toEqual([{ reservationId: HELD.id, quantity: 2, reason: null }]);
});

test('only what is still out can be taken back', async () => {
  const route = `POST ${STOCK}/return`;
  const server = stores({ [route]: () => undefined });
  const app = await openApp(`${STORE}?tab=movements`, server);
  // The other line came back completely.
  await waitFor(() => expect(screen.getAllByRole('button', { name: 'Take back SEAL-25' })).toHaveLength(1));
  await press(app, 'Take back SEAL-25');
  expect(inDialog().getByText('Still out: 1 pcs')).toBeVisible();
  await app.user.type(quantity(), '1');
  await waitFor(() => expect(inDialog().getByRole('button', { name: /^Bin/ })).toHaveTextContent(SHELF.code));
  await send(app, 'Take back');
  await closed();
  expect(server.sent(route)).toEqual([{ issueId: ISSUED.id, binId: SHELF.id, quantity: 1, reason: null }]);
});

test('a bin is added and changed', async () => {
  const add = `POST ${WAREHOUSES}/${MAIN_STORE.id}/bins`;
  const change = `PUT ${WAREHOUSES}/${MAIN_STORE.id}/bins/${DRAWER.id}`;
  const server = stores({ [add]: () => SHELF, [change]: () => DRAWER });
  const app = await openApp(`${STORE}?tab=bins`, server);
  await press(app, 'Add a bin');
  await app.user.type(inDialog().getByRole('textbox', { name: /^Code/ }), 'B-01');
  await send(app, 'Save');
  await closed();
  await press(app, 'Edit A-02');
  await app.user.click(inDialog().getByRole('checkbox', { name: /^In use/ }));
  await send(app, 'Save');
  await closed();
  expect(server.sent(add)).toEqual([{ code: 'B-01' }]);
  expect(server.sent(change)).toEqual([{ code: 'A-02', isActive: false, version: 1 }]);
});

test('the stock and the ledger are saved as files of this store', async () => {
  const file = () => new Response('sku', { headers: { 'Content-Type': 'text/csv', 'Content-Disposition': 'attachment; filename="stock-MAIN.csv"' } });
  const server = stores({ [`GET ${STOCK}/export`]: file, [`GET ${STOCK}/movements/export`]: file });
  const app = await openApp(STORE, server);
  await press(app, 'Save as CSV');
  await waitFor(() => expect(saveFile).toHaveBeenCalledWith(expect.anything(), 'stock-MAIN.csv'));
  expect(server.asked(`GET ${STOCK}/export`)).toEqual([`warehouseId=${MAIN_STORE.id}&format=Csv&language=en`]);

  await app.user.click(screen.getByRole('tab', { name: 'Ledger' }));
  await press(app, 'Save as Excel');
  await waitFor(() => expect(server.asked(`GET ${STOCK}/movements/export`)).toEqual([`warehouseId=${MAIN_STORE.id}&format=Xlsx&language=en`]));
});

test('the proposals say what waits and what was decided', async () => {
  const server = stores();
  await openApp('/stock/proposals?decision=Open', server);

  const waiting = await rowOf(PROPOSAL.sku);
  expect(waiting.getByText('Waits for a decision')).toBeVisible();
  expect(waiting.getByText('9 pcs')).toBeVisible();
  expect((await rowOf(DISMISSED.sku)).getByText('Dismissed')).toBeVisible();
  expect(server.asked(`GET ${STOCK}/proposals`)).toEqual(['state=Open&page=1&pageSize=25']);
});

test('a person accepts a proposal, and its page says that nothing is sent', async () => {
  const route = `POST ${STOCK}/proposals/${PROPOSAL.id}/accept`;
  let proposal = PROPOSAL;
  const server = stores({ [`GET ${STOCK}/proposals/${PROPOSAL.id}`]: () => proposal, [route]: () => {
    proposal = { ...PROPOSAL, state: 'Accepted', decidedBy: 'Ada Yılmaz', decidedAt: '2026-12-27T08:00:00Z', version: 2 };
    return proposal;
  } });
  const app = await openApp(PROPOSAL_PAGE, server);
  expect(await screen.findByText(/ProteoFM sends nothing to a supplier/)).toBeVisible();
  expect(server.sent(route)).toHaveLength(0);
  await press(app, 'Accept the proposal');

  expect(await screen.findByText('Accepted')).toBeVisible();
  expect(screen.getByText('Ada Yılmaz')).toBeVisible();
  expect(screen.queryByRole('button', { name: 'Accept the proposal' })).toBeNull();
  expect(screen.queryByText(/ProteoFM sends nothing to a supplier/)).toBeNull();
  expect(server.sent(route)).toEqual([{ version: 1 }]);
  expect(screen.queryByRole('link', { name: 'Show the purchase requests for this part' })).toBeNull();
});

test('an accepted proposal leads to the request that it made, for those who may ask for parts', async () => {
  const accepted = { ...PROPOSAL, state: 'Accepted' as const, decidedBy: 'Ada Yılmaz', decidedAt: '2026-12-27T08:00:00Z', version: 2 };
  await openApp(PROPOSAL_PAGE, stores(
    { [`GET ${STOCK}/proposals/${PROPOSAL.id}`]: () => accepted },
    [...STOCK_RIGHTS, LOCATIONS, { permission: 'RequestPurchases', facilityIds: null }],
  ));
  expect(await screen.findByRole('link', { name: 'Show the purchase requests for this part' }))
    .toHaveAttribute('href', `/purchasing?part=${PROPOSAL.partId}`);
});

test('a proposal is dismissed with a reason', async () => {
  const route = `POST ${STOCK}/proposals/${PROPOSAL.id}/dismiss`;
  const server = stores({ [route]: () => DISMISSED });
  const app = await openApp(PROPOSAL_PAGE, server);
  await press(app, 'Dismiss the proposal');
  await send(app, 'Dismiss the proposal');
  expect(server.sent(route)).toHaveLength(0);
  await app.user.type(inDialog().getByRole('textbox', { name: /^Reason/ }), ' Not needed. ');
  await send(app, 'Dismiss the proposal');
  await closed();
  expect(server.sent(route)).toEqual([{ version: 1, reason: 'Not needed.' }]);
});

test('whoever may not decide sees the proposal without the buttons', async () => {
  await openApp(PROPOSAL_PAGE, stores({ [`GET ${STOCK}/proposals/${PROPOSAL.id}`]: () => ({ ...PROPOSAL, mayDecide: false }) }, LOOK_ONLY));

  expect(await screen.findByText('Waits for a decision')).toBeVisible();
  expect(screen.queryByRole('button', { name: /proposal$/ })).toBeNull();
});

test('a proposal that somebody else has decided says so', async () => {
  const app = await openApp(PROPOSAL_PAGE, stores({
    [`POST ${STOCK}/proposals/${PROPOSAL.id}/accept`]: () => problem(409, 'stock.proposal_decided'),
  }));
  await press(app, 'Accept the proposal');
  await expectAlert('Somebody has already decided about this proposal.');
});

test('the slow parts say when they were handed out last, and ask for the chosen time and store', async () => {
  const server = stores();
  await openApp(`/stock/slow?days=365&warehouse=${MAIN_STORE.id}`, server);

  expect((await rowOf(LARGE_ON_SHELF.sku)).getByText('Never')).toBeVisible();
  expect((await rowOf(ON_SHELF.sku)).getByText(/2026/)).toBeVisible();
  expect(server.asked(`GET ${STOCK}/slow`)).toEqual([`warehouseId=${MAIN_STORE.id}&days=365&page=1&pageSize=25`]);
});

test('the menu names the parts and the stores only for whoever may see the stock', async () => {
  const mine = await openApp('/parts', stores());
  await rowOf(SMALL_SEAL.sku);
  expect(screen.getAllByRole('link', { name: 'Stores' })[0]).toHaveAttribute('href', '/warehouses');
  mine.unmount();

  await openApp('/parts', stores({}, [LOCATIONS]));
  await screen.findByRole('heading', { level: 1 });
  expect(screen.queryByRole('link', { name: 'Stores', hidden: true })).toBeNull();
});
