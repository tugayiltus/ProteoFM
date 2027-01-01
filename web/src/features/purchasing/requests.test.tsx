// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { FILES } from '../../../test/files';
import { SITE, TREE } from '../../../test/locations';
import { ADA, MEMBERS } from '../../../test/members';
import { openApp } from '../../../test/openApp';
import { MAIN_STORE, onParts, SMALL_SEAL } from '../../../test/parts';
import { account, NORTH } from '../../../test/people';
import {
  APPROVING, ASKING, BUYING, GENERAL_QUEUE, MAINTENANCE_QUEUE, onPurchases, PURCHASE_NEEDS, QUEUES, REQUESTS, SHORTAGE, WORK_REQUEST,
} from '../../../test/purchasing';
import { chooseEntry, listOf, rowOf } from '../../../test/queries';
import { REQUEST_CATEGORIES, WATER } from '../../../test/workCatalog';
import { PUMP_CHECK, sideRoutes, WORK_HISTORY } from '../../../test/workOrders';

const ONE = `/orgs/${NORTH.id}/work-orders/${PUMP_CHECK.id}`;
const WORK_PAGE = `/work-orders/${PUMP_CHECK.id}`;

const purchases = (more: Record<string, Handler | Reply> = {}, permissions: typeof APPROVING = BUYING) => onPurchases(onParts(new FakeApi({
  'GET /me': account({ permissions }),
  [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
  [`GET /orgs/${NORTH.id}/members`]: () => ({ items: MEMBERS, total: MEMBERS.length }),
  [`GET /orgs/${NORTH.id}/request-categories`]: () => ({ items: REQUEST_CATEGORIES, total: REQUEST_CATEGORIES.length }),
  ...sideRoutes(ONE),
  [`GET ${ONE}`]: () => PUMP_CHECK,
  [`GET ${ONE}/history`]: () => ({ items: WORK_HISTORY, total: WORK_HISTORY.length }),
  [`GET ${ONE}/time-entries`]: () => ({ items: [], total: 0 }),
  [`GET ${ONE}/files`]: () => ({ items: FILES, total: FILES.length }),
}))).on(more);

type App = Awaited<ReturnType<typeof openApp>>;
const press = async ({ user }: App, name: string) => user.click(await screen.findByRole('button', { name }));
const inDialog = () => within(screen.getByRole('dialog'));
const send = async ({ user }: App, name: string) => user.click(inDialog().getByRole('button', { name }));
const closed = () => waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
const needs = async () => within(await screen.findByRole('table', { name: 'Parts to buy' }));

test('a technician asks for what a work order still lacks', async () => {
  const route = `POST ${REQUESTS}`;
  const server = purchases({ [route]: () => WORK_REQUEST }, ASKING);
  const app = await openApp(WORK_PAGE, server);
  expect((await needs()).getByText('4 pcs', { selector: 'td:last-child *' })).toBeVisible();
  await press(app, 'Ask for SEAL-25');
  expect(inDialog().getByText('4 pcs are still missing for this work order.')).toBeVisible();
  const quantity = inDialog().getByRole('spinbutton', { name: /^Quantity/ });
  expect(quantity).toHaveValue('4');
  await app.user.clear(quantity);
  await app.user.type(quantity, '3');
  await app.user.type(inDialog().getByRole('textbox', { name: /^Note for the purchaser/ }), ' Urgent. ');
  await send(app, 'Ask for a part');
  await closed();

  expect(server.sent(route)).toEqual([{
    facilityId: PUMP_CHECK.facilityId, workOrderId: PUMP_CHECK.id, partId: SMALL_SEAL.id, quantity: 3, warehouseId: null, neededOn: null, note: 'Urgent.',
  }]);
  expect(server.asked(`GET ${PURCHASE_NEEDS}`)).toHaveLength(2);
});

test('a shortage that is already bought is explained and cannot be asked for again', async () => {
  await openApp(WORK_PAGE, purchases({}, ASKING));
  expect((await needs()).getByText('Nothing to ask for: 2 pcs are already being bought.')).toBeVisible();
  expect(screen.queryByRole('button', { name: 'Ask for SEAL-40' })).toBeNull();
});

test('a quantity that somebody else has asked for in the meantime is refused, and the page reads the new state', async () => {
  let shortage = SHORTAGE;
  const app = await openApp(WORK_PAGE, purchases({
    [`GET ${PURCHASE_NEEDS}`]: () => [shortage],
    [`POST ${REQUESTS}`]: () => {
      shortage = { ...SHORTAGE, requested: 6, missing: 0 };
      return problem(409, 'purchase.already_requested');
    },
  }, ASKING));
  await press(app, 'Ask for SEAL-25');
  await send(app, 'Ask for a part');
  expect(await inDialog().findByText('This is more than what is still missing. Load the page again.')).toBeVisible();
  expect(await (await needs()).findByText('Nothing to ask for: 6 pcs are already being bought.')).toBeInTheDocument();
});

test('a quantity that cannot be read stops the request', async () => {
  const server = purchases({}, ASKING);
  const app = await openApp(WORK_PAGE, server);
  await press(app, 'Ask for SEAL-25');
  // The text takes the place of the old number at once, so the field is never empty.
  await app.user.type(inDialog().getByRole('spinbutton', { name: /^Quantity/ }), 'many', { initialSelectionStart: 0, initialSelectionEnd: 1 });
  await app.user.tab();
  await send(app, 'Ask for a part');
  expect(await inDialog().findByText('Enter a number.')).toBeVisible();
  expect(server.sent(`POST ${REQUESTS}`)).toEqual([]);
});

test('a day that cannot be read stops the request', async () => {
  const route = `POST ${REQUESTS}`;
  const server = purchases({ [route]: () => WORK_REQUEST }, ASKING);
  const app = await openApp(WORK_PAGE, server);
  await press(app, 'Ask for SEAL-25');
  const day = inDialog().getByLabelText(/^Needed on/);
  await app.user.type(day, 'sometime');
  await app.user.tab();
  await send(app, 'Ask for a part');
  await waitFor(() => expect(day).toBeInvalid());
  expect(server.sent(route)).toEqual([]);
});

test('without the right to ask, a work order says nothing about purchases', async () => {
  const server = purchases({}, ASKING.filter(({ permission }) => permission !== 'RequestPurchases'));
  await openApp(WORK_PAGE, server);
  await screen.findByRole('table', { name: 'Parts' });
  expect(screen.queryByRole('table', { name: 'Parts to buy' })).toBeNull();
  expect(server.asked(`GET ${PURCHASE_NEEDS}`)).toEqual([]);
});

test('a purchaser sees why a part is wanted and which queue it waits in', async () => {
  await openApp('/purchasing', purchases());
  const row = await rowOf('SEAL-25');
  expect(row.getByText('Waiting')).toBeVisible();
  expect(row.getByText('Technical purchases')).toBeVisible();
  expect(row.getByText('The pump stands still.')).toBeVisible();
  expect(row.getByText('Proposed vendor: Pump Care')).toBeVisible();
  const stock = await rowOf('SEAL-40');
  expect(stock.getByText('From a low stock proposal')).toBeVisible();
  expect(stock.getByText('No queue')).toBeVisible();
  expect(stock.queryByRole('button')).toBeNull();
});

test('the own queue can be chosen, and the address keeps the choice', async () => {
  const server = purchases();
  const app = await openApp('/purchasing', server);
  await chooseEntry(app.user, await screen.findByRole('button', { name: /^Queue/ }), 'Technical purchases (yours)');
  await waitFor(() => expect(server.asked(`GET ${REQUESTS}`).at(-1)).toContain(`queueId=${MAINTENANCE_QUEUE.id}`));
});

test('the requests of one part lead back to all requests', async () => {
  const server = purchases();
  await openApp(`/purchasing?part=${SMALL_SEAL.id}`, server);
  await rowOf('SEAL-25');
  expect(server.asked(`GET ${REQUESTS}`)[0]).toContain(`partId=${SMALL_SEAL.id}`);
  expect(screen.getByRole('link', { name: 'Show all' })).toHaveAttribute('href', '/purchasing');
});

test('a request is cancelled for a reason', async () => {
  const route = `POST ${REQUESTS}/${WORK_REQUEST.id}/cancel`;
  const server = purchases({ [route]: () => ({ ...WORK_REQUEST, state: 'Cancelled' }) });
  const app = await openApp('/purchasing', server);
  await press(app, 'Cancel the request for SEAL-25');
  await send(app, 'Cancel the request');
  expect(server.sent(route)).toEqual([]);
  await app.user.type(inDialog().getByRole('textbox', { name: /^Reason/ }), ' Found one. ');
  await send(app, 'Cancel the request');
  await closed();
  expect(server.sent(route)).toEqual([{ version: 1, reason: 'Found one.' }]);
});

test('a part is asked for without a work order', async () => {
  const route = `POST ${REQUESTS}`;
  const server = purchases({ [route]: () => WORK_REQUEST });
  const app = await openApp('/purchasing', server);
  await press(app, 'Ask for a part');
  await chooseEntry(app.user, inDialog().getByRole('button', { name: /^Site/ }), SITE.name);
  await chooseEntry(app.user, inDialog().getByRole('combobox', { name: /^Part/ }), 'SEAL-25 · Shaft seal');
  await chooseEntry(app.user, inDialog().getByRole('button', { name: /^Category/ }), WATER.name);
  await chooseEntry(app.user, inDialog().getByRole('button', { name: /^Deliver to/ }), `${MAIN_STORE.code} · ${MAIN_STORE.name}`);
  await app.user.type(inDialog().getByRole('spinbutton', { name: /^Quantity/ }), '2');
  await send(app, 'Ask for a part');
  await closed();
  expect(server.sent(route)).toEqual([{
    facilityId: SITE.id, categoryId: WATER.id, partId: SMALL_SEAL.id, quantity: 2, warehouseId: MAIN_STORE.id, neededOn: null, note: null,
  }]);
});

test('the bar of the purchases leads only to pages that the person may open', async () => {
  await openApp('/purchasing', purchases({}, ASKING));
  const bar = within(await screen.findByRole('navigation', { name: 'Purchasing pages' }));
  expect(bar.getAllByRole('link').map(({ textContent }) => textContent)).toEqual(['Purchase requests', 'Purchase queues']);
  expect(bar.getByRole('link', { name: 'Purchase requests' })).toHaveAttribute('aria-current');
  expect(bar.getByRole('link', { name: 'Purchase queues' })).not.toHaveAttribute('aria-current');
});

test('a purchaser sees the queues and cannot change them', async () => {
  await openApp('/purchasing/queues', purchases());
  const queues = await screen.findByRole('list', { name: 'Purchase queues' });
  expect(within(queues).getByText('You buy here')).toBeVisible();
  expect(within(queues).getByText('Inactive')).toBeVisible();
  expect(screen.queryByRole('button', { name: 'Add a queue' })).toBeNull();
  expect(screen.queryByRole('button', { name: `Change ${GENERAL_QUEUE.name}` })).toBeNull();
});

test('whoever approves adds a queue with its categories and purchasers', async () => {
  const route = `POST ${QUEUES}`;
  const server = purchases({ [route]: () => MAINTENANCE_QUEUE }, APPROVING);
  const app = await openApp('/purchasing/queues', server);
  await press(app, 'Add a queue');
  await chooseEntry(app.user, inDialog().getByRole('button', { name: /^Site/ }), SITE.name);
  await app.user.type(inDialog().getByRole('textbox', { name: /^Name/ }), 'Plumbing');
  const members = inDialog().getByRole('button', { name: /^Purchasers/ });
  await app.user.click(members);
  const list = listOf(members);
  await app.user.click(await list.findByRole('option', { name: ADA.displayName, hidden: true }));
  // A planner may not buy.
  expect(list.queryByRole('option', { name: 'Bora Kaya', hidden: true })).toBeNull();
  await send(app, 'Save');
  await closed();
  expect(server.sent(route)).toEqual([{ facilityId: SITE.id, kind: 'General', name: 'Plumbing', categoryIds: [], memberIds: [ADA.id] }]);
});

test('a queue is changed with the version that the person has seen', async () => {
  const route = `PUT ${QUEUES}/${MAINTENANCE_QUEUE.id}`;
  const server = purchases({ [route]: () => MAINTENANCE_QUEUE }, APPROVING);
  const app = await openApp('/purchasing/queues', server);
  await press(app, `Change ${MAINTENANCE_QUEUE.name}`);
  await app.user.click(inDialog().getByRole('checkbox', { name: /^In use/ }));
  await send(app, 'Save');
  await closed();
  expect(server.sent(route)).toEqual([{
    kind: 'Maintenance', name: MAINTENANCE_QUEUE.name, categoryIds: [WATER.id], memberIds: [ADA.id], isActive: false, version: 3,
  }]);
});
