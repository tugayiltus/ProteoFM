// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { SITE, TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { MAIN_STORE, onParts, SMALL_SEAL } from '../../../test/parts';
import { account, NORTH } from '../../../test/people';
import {
  APPROVING, BUYING, COMPARED, COMPARISONS, DRAFT, DRAFT_DETAILS, FIRST_VERSION, onPurchases, ORDER, ORDERS, PACK_OFFER, SENT_DETAILS, SINGLE_OFFER,
  WORK_REQUEST,
} from '../../../test/purchasing';
import { listOf, rowOf, typeOverAndLeave } from '../../../test/queries';
import { PUMP_CARE } from '../../../test/vendors';
import type { OrderDetails } from './purchasing';

const ORDER_PAGE = `/purchasing/orders/${DRAFT.id}`;

const purchases = (more: Record<string, Handler | Reply> = {}, permissions: typeof APPROVING = BUYING) => onPurchases(onParts(new FakeApi({
  'GET /me': account({ permissions }),
  [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
}))).on(more);

/** An order whose state each step replaces by the next one. */
const steps = (first: OrderDetails, next: Record<string, OrderDetails>, permissions?: typeof APPROVING) => {
  let now = first;
  return purchases({
    [`GET ${ORDER}`]: () => now,
    ...Object.fromEntries(Object.entries(next).map(([name, details]) => [`POST ${ORDER}/${name}`, () => {
      now = details;
      return now;
    }])),
  }, permissions);
};

const at = (details: OrderDetails, state: OrderDetails['order']['state'], version: number, actions: OrderDetails['actions']): OrderDetails => ({
  ...details, order: { ...details.order, state, version }, actions,
});
const SUBMITTED = at({ ...DRAFT_DETAILS, versions: [{ ...FIRST_VERSION, submittedBy: 'Bora Kaya', submittedAt: '2026-12-26T09:00:00Z' }] }, 'Submitted', 5, ['Cancel']);
const DECIDABLE: OrderDetails = { ...SUBMITTED, actions: ['Decide', 'Cancel'] };

type App = Awaited<ReturnType<typeof openApp>>;
const press = async ({ user }: App, name: string) => user.click(await screen.findByRole('button', { name }));
const line = (number: number) => within(screen.getByRole('group', { name: `Line ${number}` }));
const pageHasFocus = () => waitFor(() => expect(screen.getByRole('heading', { level: 1 })).toHaveFocus());

test('the list shows the totals of the server with and without tax, and keeps its filter in the address', async () => {
  const server = purchases();
  const app = await openApp('/purchasing/orders', server);
  const row = await rowOf(DRAFT.number);
  expect(row.getByText('Draft')).toBeVisible();
  expect(row.getByText('TRY 1,080.00 with tax')).toBeVisible();
  expect(row.getByText('TRY 900.00 without tax')).toBeVisible();
  const state = screen.getByRole('combobox', { name: /^State/ });
  await app.user.click(state);
  await app.user.click(await listOf(state).findByRole('option', { name: 'Waits for approval', hidden: true }));
  await waitFor(() => expect(app.address()).toBe('/purchasing/orders?state=Submitted'));
  expect(server.asked(`GET ${ORDERS}`).at(-1)).toContain('state=Submitted');
});

test('whoever only receives sees no prices and cannot start an order', async () => {
  const receiver = BUYING.filter(({ permission }) => permission !== 'ManagePurchases' && permission !== 'ViewStockCosts');
  await openApp('/purchasing/orders', purchases({ [`GET ${ORDERS}`]: () => ({ items: [{ ...DRAFT, totals: null }], total: 1 }) }, receiver));
  expect((await rowOf(DRAFT.number)).getByText('You cannot see prices')).toBeVisible();
  expect(screen.queryByRole('link', { name: 'New purchase order' })).toBeNull();
});

test('an offer of the comparison becomes a draft with the price of that offer', async () => {
  const server = purchases({ [`POST ${ORDERS}`]: () => DRAFT_DETAILS });
  const app = await openApp(`/purchasing/comparison?site=${SITE.id}&part=${SMALL_SEAL.id}&quantity=10&request=${WORK_REQUEST.id}`, server);
  // The expired offer of the same vendor has no link.
  expect(await screen.findAllByRole('link', { name: /^Order from/ })).toHaveLength(2);
  await app.user.click(screen.getByRole('link', { name: 'Order from Pump Care' }));

  await app.user.click(await screen.findByRole('combobox', { name: /^Deliver to/ }));
  await app.user.click(await listOf(screen.getByRole('combobox', { name: /^Deliver to/ })).findByRole('option', { name: 'MAIN · Main store', hidden: true }));
  await app.user.type(screen.getByLabelText(/^Delivery address/), 'Dock Street 1');
  await app.user.type(screen.getByLabelText(/^Invoice address/), 'Office Road 2');
  expect(await line(1).findByText('Order whole packs of 10 pcs.')).toBeVisible();
  await press(app, 'Save draft');
  await waitFor(() => expect(app.address()).toBe(ORDER_PAGE));
  expect(server.sent(`POST ${ORDERS}`)).toEqual([{
    facilityId: SITE.id, warehouseId: MAIN_STORE.id, vendorId: PUMP_CARE.id, queueId: null, currency: 'TRY', deliveryAddress: 'Dock Street 1',
    invoiceAddress: 'Office Road 2', note: null,
    lines: [{ partId: SMALL_SEAL.id, quantity: 10, requestId: WORK_REQUEST.id, quoteLineId: PACK_OFFER.quoteLineId, price: null }],
  }]);
});

test('a draft is changed by its version, and a quantity that is no whole pack is refused beside its field', async () => {
  const server = purchases({
    [`PUT ${ORDER}`]: () => problem(400, 'validation.failed', { errors: { 'lines[0].quantity': ['not_supported'] } }),
  });
  const app = await openApp(`${ORDER_PAGE}/edit`, server);
  const quantity = await screen.findByRole('spinbutton', { name: /^Quantity/ });
  await app.user.type(quantity, '12', { initialSelectionStart: 0, initialSelectionEnd: 2 });
  await app.user.tab();
  await press(app, 'Save draft');
  await waitFor(() => expect(quantity).toBeInvalid());
  expect(server.sent(`PUT ${ORDER}`)).toMatchObject([{
    version: DRAFT.version, currency: 'TRY', lines: [{ partId: SMALL_SEAL.id, quantity: 12, quoteLineId: PACK_OFFER.quoteLineId, price: null }],
  }]);
});

test('an own price needs its numbers, and a text that is no number sends nothing', async () => {
  const server = purchases();
  const app = await openApp(`${ORDER_PAGE}/edit`, server);
  const source = await screen.findByRole('combobox', { name: /^Price from/ });
  await app.user.click(source);
  await app.user.click(await listOf(source).findByRole('option', { name: 'A price that I enter', hidden: true }));
  await press(app, 'Save draft');
  const price = line(1).getByRole<HTMLInputElement>('spinbutton', { name: /^Price of a pack/ });
  await waitFor(() => expect(price).toBeInvalid());
  await typeOverAndLeave(app.user, line(1).getByRole('spinbutton', { name: /^Units in a pack/ }), '10');
  await typeOverAndLeave(app.user, line(1).getByRole('spinbutton', { name: /^Tax rate/ }), '20');
  await typeOverAndLeave(app.user, price, '9');
  await typeOverAndLeave(app.user, price, 'nine');
  await press(app, 'Save draft');
  expect(await line(1).findByText('Enter a number.')).toBeVisible();
  expect(server.sent(`PUT ${ORDER}`)).toEqual([]);
});

test('an order that is no draft any more cannot be changed', async () => {
  await openApp(`${ORDER_PAGE}/edit`, purchases({ [`GET ${ORDER}`]: () => SUBMITTED }));
  expect(await screen.findByText('This order is not a draft now')).toBeVisible();
  expect(screen.queryByRole('button', { name: 'Save draft' })).toBeNull();
});

test('a purchaser submits the draft and reads that somebody else decides', async () => {
  const server = steps(DRAFT_DETAILS, { submit: SUBMITTED });
  const app = await openApp(ORDER_PAGE, server);
  await press(app, 'Submit for approval');
  expect(await screen.findByText(/^Somebody with the right to approve purchases decides next\. Nobody approves an own order\./)).toBeVisible();
  expect(screen.queryByRole('button', { name: 'Approve' })).toBeNull();
  expect(server.sent(`POST ${ORDER}/submit`)).toEqual([{ version: DRAFT.version }]);
  await pageHasFocus();
});

test('the refusal of the own order stays on the page', async () => {
  const server = purchases({ [`GET ${ORDER}`]: () => DECIDABLE, [`POST ${ORDER}/approve`]: () => problem(403, 'purchase.own_order') }, APPROVING);
  const app = await openApp(ORDER_PAGE, server);
  await press(app, 'Approve');
  await expectAlert('Somebody else has to decide about your own order.');
  expect(screen.getByText('Waits for approval')).toBeVisible();
});

test('an approver rejects with a reason, and the decision stays with its version', async () => {
  const rejected = at({
    ...SUBMITTED, versions: SUBMITTED.versions.map((version) => ({
      ...version, decision: 'Rejected' as const, decidedBy: 'Cem Er', decidedAt: '2026-12-26T10:00:00Z', decisionReason: 'Too expensive.',
    })),
  }, 'Rejected', 6, ['Revise']);
  const server = steps(DECIDABLE, { reject: rejected }, APPROVING);
  const app = await openApp(ORDER_PAGE, server);
  await press(app, 'Reject order');
  const dialog = within(await screen.findByRole('dialog'));
  await app.user.type(dialog.getByLabelText(/^Reason/), 'Too expensive.');
  await app.user.click(dialog.getByRole('button', { name: 'Reject order' }));
  expect(await screen.findByText('Reason: Too expensive.')).toBeVisible();
  expect(server.sent(`POST ${ORDER}/reject`)).toEqual([{ version: SUBMITTED.order.version, reason: 'Too expensive.' }]);
  await pageHasFocus();
});

test('a corrected order keeps the old version with its decision and its prices', async () => {
  await openApp(ORDER_PAGE, purchases({ [`GET ${ORDER}`]: () => SENT_DETAILS }));
  const old = within(await screen.findByRole('group', { name: 'Version 1' }));
  expect(old.getByText('Rejected')).toBeVisible();
  expect(old.getByText('Reason: Too expensive.')).toBeVisible();
  expect(old.getByText('TRY 1,080.00')).toBeVisible();
  // The totals of the version that counts, to the cent.
  for (const amount of ['TRY 850.50', 'TRY 170.10', 'TRY 1,020.60']) {
    expect(screen.getByText(amount)).toBeVisible();
    expect(old.queryByText(amount)).toBeNull();
  }
});

test('sending asks first and names the vendor', async () => {
  const approved = at(SUBMITTED, 'Approved', 6, ['Send', 'Revise', 'Cancel']);
  const server = steps(approved, { send: SENT_DETAILS });
  const app = await openApp(ORDER_PAGE, server);
  await press(app, 'Send to the vendor');
  const question = within(await screen.findByRole('alertdialog'));
  expect(question.getByText('Pump Care then sees this version and can answer it.')).toBeVisible();
  expect(server.sent(`POST ${ORDER}/send`)).toEqual([]);
  await app.user.click(question.getByRole('button', { name: 'Send to the vendor' }));
  expect(await screen.findByText('The vendor has not answered yet.')).toBeVisible();
  expect(server.sent(`POST ${ORDER}/send`)).toEqual([{ version: 6 }]);
  await pageHasFocus();
});

test('the rest of a partly received order is cancelled with a reason', async () => {
  const partly = at(SENT_DETAILS, 'PartlyReceived', 14, ['Receive', 'RecordAnswer', 'Cancel']);
  const closed: OrderDetails = { ...at(SENT_DETAILS, 'Closed', 15, []), closedAt: '2026-12-27T09:00:00Z', closeReason: 'No longer made.' };
  const server = steps(partly, { cancel: closed });
  const app = await openApp(ORDER_PAGE, server);
  await press(app, 'Cancel the rest');
  const dialog = within(await screen.findByRole('dialog'));
  expect(dialog.getByText('What was received stays in stock. The rest is no longer expected.')).toBeVisible();
  // Without a reason nothing is sent.
  await app.user.click(dialog.getByRole('button', { name: 'Cancel the rest' }));
  expect(server.sent(`POST ${ORDER}/cancel`)).toEqual([]);
  await app.user.type(dialog.getByLabelText(/^Reason/), 'No longer made.');
  await app.user.click(dialog.getByRole('button', { name: 'Cancel the rest' }));
  expect(await screen.findByText('No longer made.')).toBeVisible();
  expect(server.sent(`POST ${ORDER}/cancel`)).toEqual([{ version: 14, reason: 'No longer made.' }]);
});

test('a purchaser records what the vendor said on the telephone', async () => {
  const accepted: OrderDetails = {
    ...at(SENT_DETAILS, 'Accepted', 12, ['Receive']),
    updates: [{
      id: '0199b3a0-0000-7000-8000-00000000c701', orderVersion: 2, kind: 'Accepted', source: 'Organization', text: 'By lorry.', expectedOn: '2027-01-04',
      recordedAt: '2026-12-27T08:00:00Z',
    }],
  };
  const server = steps(SENT_DETAILS, { 'vendor-answer': accepted });
  const app = await openApp(ORDER_PAGE, server);
  await press(app, 'Record the vendor’s answer');
  const dialog = within(await screen.findByRole('dialog'));
  await app.user.type(dialog.getByLabelText(/^Expected delivery/), '2027-01-04{Enter}');
  await app.user.type(dialog.getByLabelText(/^Message/), 'By lorry.');
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  expect(await screen.findByText('Version 2, recorded by the organization')).toBeVisible();
  expect(server.sent(`POST ${ORDER}/vendor-answer`)).toEqual([{ version: 11, kind: 'Accepted', text: 'By lorry.', expectedOn: '2027-01-04' }]);
});

test('an answer with a day that cannot be read is not recorded', async () => {
  const server = steps(SENT_DETAILS, { 'vendor-answer': SENT_DETAILS });
  const app = await openApp(ORDER_PAGE, server);
  await press(app, 'Record the vendor’s answer');
  const dialog = within(await screen.findByRole('dialog'));
  const day = dialog.getByLabelText(/^Expected delivery/);
  await app.user.type(day, 'sometime');
  await app.user.tab();
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(day).toBeInvalid());
  expect(server.sent(`POST ${ORDER}/vendor-answer`)).toEqual([]);
});

test('a request leads to an order that takes it over', async () => {
  const app = await openApp('/purchasing', purchases());
  await app.user.click(await screen.findByRole('link', { name: `Order ${SMALL_SEAL.sku}` }));
  await waitFor(() => expect(app.address()).toContain(`request=${WORK_REQUEST.id}`));
  expect(await screen.findByRole('spinbutton', { name: /^Quantity/ })).toHaveValue('4');
  expect(await line(1).findByRole('combobox', { name: /^For the request/ })).toHaveTextContent(`4 pcs · ${WORK_REQUEST.workOrderNumber} · Bora Kaya`);
});

test('an offer in another currency changes the order only after a question', async () => {
  const foreign = { ...PACK_OFFER, offerId: SINGLE_OFFER.offerId, quoteLineId: SINGLE_OFFER.quoteLineId, vendorCode: 'PC-EU', currency: 'EUR' };
  const server = purchases({ [`GET ${COMPARISONS}`]: () => ({ ...COMPARED, offers: [PACK_OFFER, foreign] }) });
  const { user } = await openApp(`${ORDER_PAGE}/edit`, server);
  const source = await screen.findByRole('combobox', { name: /^Price from/ });
  const currency = screen.getByRole('button', { name: /^Currency/ });
  const choose = async () => {
    await user.click(source);
    await user.click(await listOf(source).findByRole('option', { name: /PC-EU/, hidden: true }));
    return within(await screen.findByRole('alertdialog', { name: 'Another currency' }));
  };
  await user.click((await choose()).getByRole('button', { name: 'Back' }));
  await waitFor(() => expect(screen.queryByRole('alertdialog')).toBeNull());
  expect(currency).toHaveTextContent('TRY');
  await user.click((await choose()).getByRole('button', { name: 'Change the currency' }));
  await waitFor(() => expect(currency).toHaveTextContent('EUR'));
  expect(source).toHaveTextContent('PC-EU');
});
