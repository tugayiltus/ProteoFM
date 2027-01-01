// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { openApp } from '../../../test/openApp';
import { listOf } from '../../../test/queries';
import { personOf, PORTAL_ORDERS, PUMP_CARE, SENT_ORDER } from '../../../test/vendors';
import { PORTAL_ORDER_COLORS } from './portal';

const ONE = `${PORTAL_ORDERS}/${SENT_ORDER.id}`;
const PAGE = `/vendor/orders/${SENT_ORDER.id}`;
const ANSWER = `POST ${ONE}/updates`;
type Order = typeof SENT_ORDER;

/** The fake server throws on every other request, so a page that asks for something from inside fails its test. */
const portal = (now: () => Order = () => SENT_ORDER, more: Record<string, Handler | Reply> = {}) => new FakeApi({
  'GET /me': personOf(PUMP_CARE),
  [`GET ${PORTAL_ORDERS}`]: () => ({ items: [now()], total: 1 }),
  [`GET ${ONE}`]: now,
  ...more,
});

type App = Awaited<ReturnType<typeof openApp>>;
const answerDialog = async ({ user }: App) => {
  await user.click(await screen.findByRole('button', { name: 'Answer this order' }));
  return within(await screen.findByRole('dialog'));
};

test('a vendor finds the orders that were sent to it', async () => {
  await openApp('/vendor/orders', portal());
  expect(await screen.findByRole('link', { name: SENT_ORDER.number })).toHaveAttribute('href', PAGE);
  expect(screen.getByText('Waits for your answer')).toBeVisible();
  expect(screen.getByText('TRY 1,020.60 with tax')).toBeVisible();
});

test('the states that read the same for the vendor have the same colour, and only the open question asks for attention', () => {
  const { Draft, Submitted, Approved, Rejected, ...seen } = PORTAL_ORDER_COLORS;
  expect(new Set([Draft, Submitted, Approved, Rejected])).toEqual(new Set(['neutral']));
  expect(Object.entries(seen).filter(([, color]) => color === 'warning').map(([state]) => state)).toEqual(['Sent']);
});

test('without orders the page says when one appears', async () => {
  await openApp('/vendor/orders', portal(undefined, { [`GET ${PORTAL_ORDERS}`]: () => ({ items: [], total: 0 }) }));
  expect(await screen.findByRole('heading', { level: 2, name: 'No orders' })).toBeVisible();
});

test('an order shows its lines, its own codes and its totals to the cent', async () => {
  await openApp(PAGE, portal());
  expect(await screen.findByText('Your code PC-25, theirs SEAL-25')).toBeVisible();
  for (const amount of ['TRY 850.50', 'TRY 170.10', 'TRY 1,020.60', 'Deliver to the gate.']) {
    expect(screen.getByText(amount)).toBeVisible();
  }
  // The frame leads only to the own account, and no part leads into the organization.
  const addresses = screen.getAllByRole('link').map((link) => link.getAttribute('href')).filter((href) => !href?.startsWith('#'));
  expect(new Set(addresses)).toEqual(new Set(['/vendor/jobs', '/vendor/orders', '/profile', '/profile/security', '/profile/data']));
});

test('a vendor accepts, ships, and ships again after a partial delivery', async () => {
  let now: Order = SENT_ORDER;
  const server = portal(() => now, { [ANSWER]: (body) => {
    const { kind, text, expectedOn } = body as { kind: 'Accepted' | 'Shipped'; text: string | null; expectedOn: string | null };
    now = {
      ...now, version: now.version + 1, state: kind === 'Accepted' ? 'Accepted' : now.state,
      updates: [{ kind, text, expectedOn, recordedAt: `2026-12-2${8 + now.updates.length}T08:00:00Z` }, ...now.updates],
    };
    return now;
  } });
  const app = await openApp(PAGE, server);
  const first = await answerDialog(app);
  await app.user.type(first.getByLabelText(/^Expected delivery/), '2027-01-04');
  await app.user.tab();
  await app.user.click(first.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
  expect(await screen.findByText(/^Delivery expected on /)).toBeVisible();

  // The organization has received four of ten in the meantime.
  now = { ...now, state: 'PartlyReceived', version: 14, lines: now.lines.map((line) => ({ ...line, received: 4 })) };
  const second = await answerDialog(app);
  await app.user.type(second.getByLabelText(/^Message/), 'The rest left today.');
  // Whoever ships says when it arrives.
  await app.user.click(second.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(second.getByLabelText(/^Expected delivery/)).toBeInvalid());
  await app.user.type(second.getByLabelText(/^Expected delivery/), '2027-01-06');
  await app.user.tab();
  await app.user.click(second.getByRole('button', { name: 'Save' }));
  expect(await screen.findByText('The rest left today.')).toBeVisible();
  expect(screen.getByText('4 pcs received')).toBeVisible();
  expect(server.sent(ANSWER)).toEqual([
    { version: 11, kind: 'Accepted', text: null, expectedOn: '2027-01-04' },
    { version: 12, kind: 'Shipped', text: 'The rest left today.', expectedOn: '2027-01-06' },
  ]);
});

test('an answer with a day that cannot be read is not sent', async () => {
  const server = portal();
  const app = await openApp(PAGE, server);
  const dialog = await answerDialog(app);
  const day = dialog.getByLabelText(/^Expected delivery/);
  await app.user.type(day, 'sometime');
  await app.user.tab();
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(day).toBeInvalid());
  expect(server.sent(ANSWER)).toEqual([]);
});

test('declining needs a reason', async () => {
  const server = portal(undefined, { [ANSWER]: () => ({ ...SENT_ORDER, state: 'Declined' }) });
  const app = await openApp(PAGE, server);
  const dialog = await answerDialog(app);
  const kind = dialog.getByRole('combobox', { name: /^Answer/ });
  await app.user.click(kind);
  await app.user.click(await listOf(kind).findByRole('option', { name: 'Declined', hidden: true }));
  expect(dialog.queryByLabelText(/^Expected delivery/)).toBeNull();
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(dialog.getByLabelText(/^Message/)).toBeInvalid());
  expect(server.sent(ANSWER)).toEqual([]);
  await app.user.type(dialog.getByLabelText(/^Message/), 'Out of stock.');
  await app.user.click(dialog.getByRole('button', { name: 'Save' }));
  await waitFor(() => expect(server.sent(ANSWER)).toEqual([{ version: 11, kind: 'Declined', text: 'Out of stock.', expectedOn: null }]));
});

test('an order that the organization changes now says so and shows nothing of it', async () => {
  await openApp(PAGE, portal(undefined, { [`GET ${ONE}`]: () => problem(404, 'not_found') }));
  expect(await screen.findByRole('heading', { level: 2, name: 'This order is not open to you' })).toBeVisible();
  expect(screen.queryByText('Deliver to the gate.')).toBeNull();
});
