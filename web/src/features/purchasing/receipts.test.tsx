// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { TREE } from '../../../test/locations';
import { openApp } from '../../../test/openApp';
import { onParts, SHELF, SMALL_SEAL } from '../../../test/parts';
import { account, NORTH } from '../../../test/people';
import { APPROVING, DRAFT, onPurchases, ORDER, PARTLY_DETAILS, RECEIPTS, SENT_DETAILS } from '../../../test/purchasing';
import { listOf } from '../../../test/queries';
import type { OrderDetails } from './purchasing';

const ORDER_PAGE = `/purchasing/orders/${DRAFT.id}`;
const RECEIVE = `POST ${ORDER}/receive`;
const LINE = SENT_DETAILS.versions[0]?.lines[0]?.id;
const [FIRST] = PARTLY_DETAILS.receipts;
const FIRST_LINE = FIRST?.lines[0]?.id;

const store = (now: () => OrderDetails, more: Record<string, Handler | Reply> = {}) => onPurchases(onParts(new FakeApi({
  'GET /me': account({ permissions: APPROVING }),
  [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
}))).on({ [`GET ${ORDER}`]: now, ...more });

type App = Awaited<ReturnType<typeof openApp>>;
const dialog = () => within(screen.getByRole('dialog'));
const openDialog = async ({ user }: App, name: string) => {
  await user.click(await screen.findByRole('button', { name }));
  await screen.findByRole('dialog');
};
const quantity = () => dialog().getByRole('spinbutton', { name: /^Quantity/ });
const book = ({ user }: App) => user.click(dialog().getByRole('button', { name: 'Book' }));
const enter = async (app: App, amount: string) => {
  await app.user.type(quantity(), amount);
  const bin = dialog().getByRole('combobox', { name: /^Bin/ });
  await app.user.click(bin);
  await app.user.click(await listOf(bin).findByRole('option', { name: SHELF.code, hidden: true }));
};
const delivery = (version: number, amount: number) => ({
  version, orderVersion: 2, deliveryNote: null, lines: [{ orderLineId: LINE, binId: SHELF.id, quantity: amount }],
});

test('ten seals arrive as four and as six', async () => {
  let now = SENT_DETAILS;
  const all: OrderDetails = {
    ...PARTLY_DETAILS, order: { ...PARTLY_DETAILS.order, state: 'Received', version: 13 }, actions: [],
  };
  const server = store(() => now, { [RECEIVE]: () => {
    now = now === SENT_DETAILS ? PARTLY_DETAILS : all;
    return now;
  } });
  const app = await openApp(ORDER_PAGE, server);
  await openDialog(app, 'Receive goods');
  expect(dialog().getByText('Still expected: 10 pcs')).toBeVisible();
  await enter(app, '4');
  await book(app);
  expect(await screen.findByText('Partly received')).toBeVisible();
  await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());

  await openDialog(app, 'Receive goods');
  expect(dialog().getByText('Still expected: 6 pcs')).toBeVisible();
  await enter(app, '6');
  await book(app);
  await waitFor(() => expect(screen.queryByRole('button', { name: 'Receive goods' })).toBeNull());
  expect(server.sent(RECEIVE)).toEqual([delivery(SENT_DETAILS.order.version, 4), delivery(PARTLY_DETAILS.order.version, 6)]);
  await waitFor(() => expect(screen.getByRole('heading', { level: 1 })).toHaveFocus());
});

test('more than ordered is refused beside the field, and nothing is sent', async () => {
  const server = store(() => PARTLY_DETAILS);
  const app = await openApp(ORDER_PAGE, server);
  await openDialog(app, 'Receive goods');
  await enter(app, '7');
  await book(app);
  expect(await dialog().findByText('This is more than what the order still expects.')).toBeVisible();
  expect(quantity()).toBeInvalid();
  expect(server.sent(RECEIVE)).toEqual([]);
});

test('a delivery without a quantity, without a bin or with an unreadable quantity is not sent', async () => {
  const server = store(() => SENT_DETAILS);
  const app = await openApp(ORDER_PAGE, server);
  await openDialog(app, 'Receive goods');
  await book(app);
  await waitFor(() => expect(quantity()).toBeInvalid());
  await app.user.type(quantity(), '4');
  await book(app);
  await waitFor(() => expect(dialog().getByRole('combobox', { name: /^Bin/ })).toBeInvalid());
  await app.user.type(quantity(), 'four', { initialSelectionStart: 0, initialSelectionEnd: 1 });
  await app.user.tab();
  await book(app);
  expect(server.sent(RECEIVE)).toEqual([]);
});

test('a lost connection keeps what was typed, and the second try is the same request', async () => {
  let isLost = true;
  let now = SENT_DETAILS;
  const server = store(() => now, { [RECEIVE]: () => {
    // The server has booked the goods. Only the answer is lost.
    now = PARTLY_DETAILS;
    if (isLost) {
      isLost = false;
      throw new TypeError('Failed to fetch');
    }

    return problem(409, 'idempotency.replayed');
  } });
  const app = await openApp(ORDER_PAGE, server);
  await openDialog(app, 'Receive goods');
  await enter(app, '4');
  await book(app);
  expect(await screen.findByText(/It is not certain that this was saved/)).toBeVisible();
  expect(quantity()).toHaveValue('4');
  await waitFor(() => expect(dialog().getByRole('button', { name: 'Book' })).not.toHaveAttribute('aria-disabled', 'true'));
  await book(app);
  await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
  expect(await screen.findByText('Partly received')).toBeVisible();
  const [first, second, ...more] = server.calls.filter((call) => call.route === RECEIVE).map(({ headers }) => headers.get('Idempotency-Key'));
  expect(first).toBeTruthy();
  expect(second).toBe(first);
  expect(more).toEqual([]);
});

test('goods go back with a reason, and not more than what is left', async () => {
  const route = `POST ${RECEIPTS}/${FIRST?.id ?? ''}/return`;
  let now = PARTLY_DETAILS;
  const server = store(() => now, { [route]: () => {
    now = {
      ...PARTLY_DETAILS,
      receipts: PARTLY_DETAILS.receipts.flatMap((receipt) => [receipt, {
        ...receipt, id: '0199b3a0-0000-7000-8000-00000000c802', kind: 'Return' as const, sourceId: receipt.id, deliveryNote: null, reason: 'Torn.',
        recordedAt: '2026-12-28T09:00:00Z', mayReverse: false, lines: receipt.lines.map((line) => ({ ...line, quantity: -1, returnable: 0 })),
      }]),
    };
    return now;
  } });
  const app = await openApp(ORDER_PAGE, server);
  await openDialog(app, 'Send goods back');
  await app.user.type(quantity(), '5');
  await app.user.type(dialog().getByLabelText(/^Reason/), 'Torn.');
  await book(app);
  expect(await dialog().findByText('This is more than what is left of this receipt.')).toBeVisible();
  await app.user.type(quantity(), '1', { initialSelectionStart: 0, initialSelectionEnd: 1 });
  await book(app);
  expect(await screen.findByText('Reason: Torn.')).toBeVisible();
  expect(screen.getByText(`${SMALL_SEAL.sku}: 1 pcs, bin ${SHELF.code}`)).toBeVisible();
  expect(server.sent(route)).toEqual([{ version: PARTLY_DETAILS.order.version, reason: 'Torn.', lines: [{ receiptLineId: FIRST_LINE, quantity: 1 }] }]);
});

test('a return with a quantity that cannot be read is not sent', async () => {
  const server = store(() => PARTLY_DETAILS);
  const app = await openApp(ORDER_PAGE, server);
  await openDialog(app, 'Send goods back');
  await app.user.type(quantity(), 'one');
  await app.user.type(dialog().getByLabelText(/^Reason/), 'Torn.');
  await book(app);
  expect(await dialog().findByText('Enter a number.')).toBeVisible();
  expect(server.sent(`POST ${RECEIPTS}/${FIRST?.id ?? ''}/return`)).toEqual([]);
});

test('a delivery that was booked by mistake is reversed, and both stay in the list', async () => {
  const route = `POST ${RECEIPTS}/${FIRST?.id ?? ''}/reverse`;
  let now = PARTLY_DETAILS;
  const server = store(() => now, { [route]: () => {
    now = {
      ...SENT_DETAILS,
      receipts: PARTLY_DETAILS.receipts.flatMap((receipt) => [{ ...receipt, mayReverse: false, lines: receipt.lines.map((line) => ({ ...line, returnable: 0 })) }, {
        ...receipt, id: '0199b3a0-0000-7000-8000-00000000c803', kind: 'Reversal' as const, sourceId: receipt.id, reason: 'Wrong order.', mayReverse: false,
        recordedAt: '2026-12-28T09:00:00Z', lines: receipt.lines.map((line) => ({ ...line, quantity: -4, returnable: 0 })),
      }]),
    };
    return now;
  } });
  const app = await openApp(ORDER_PAGE, server);
  await openDialog(app, 'Reverse delivery');
  await app.user.type(dialog().getByLabelText(/^Reason/), 'Wrong order.');
  await app.user.click(dialog().getByRole('button', { name: 'Reverse delivery' }));
  expect(await screen.findByRole('group', { name: /^Reversed, / })).toBeVisible();
  expect(screen.getByRole('group', { name: /^Received, / })).toBeVisible();
  expect(server.sent(route)).toEqual([{ version: PARTLY_DETAILS.order.version, reason: 'Wrong order.' }]);
  await waitFor(() => expect(screen.getByRole('heading', { level: 1 })).toHaveFocus());
});
