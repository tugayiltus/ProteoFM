// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { expectAlert } from '../../../test/alerts';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { FILES } from '../../../test/files';
import { WORK_MATERIALS } from '../../../test/materials';
import { openApp } from '../../../test/openApp';
import { HELD, ISSUED, LARGE_SEAL, NEEDED, NEEDS, ON_SHELF, onParts, SERIAL_OUT, SHELF, SMALL_SEAL, STOCK, WORK_PARTS } from '../../../test/parts';
import { account, NORTH } from '../../../test/people';
import { chooseEntry, listOf, rowOf } from '../../../test/queries';
import { screenOf } from '../../../test/screens';
import { JOB, PUMP_CHECK, sideRoutes, WORK_HISTORY } from '../../../test/workOrders';

const ONE = `/orgs/${NORTH.id}/work-orders/${PUMP_CHECK.id}`;
const PAGE = `/work-orders/${PUMP_CHECK.id}`;
const CHANGE = `PUT ${NEEDS}/${SMALL_SEAL.id}`;
const PLANNER = ['ViewWorkOrders', 'ManageWorkOrders', 'ViewStock', 'ViewStockCosts'] as const;

const work = (more: Record<string, Handler | Reply> = {}, permissions: readonly ((typeof PLANNER)[number] | 'IssueStock')[] = PLANNER) => (
  onParts(new FakeApi({
    'GET /me': account({ permissions: permissions.map((permission) => ({ permission, facilityIds: null })) }),
    ...sideRoutes(ONE),
    [`GET ${ONE}`]: () => PUMP_CHECK,
    [`GET ${ONE}/history`]: () => ({ items: WORK_HISTORY, total: WORK_HISTORY.length }),
    [`GET ${ONE}/time-entries`]: () => ({ items: [], total: 0 }),
    [`GET ${ONE}/files`]: () => ({ items: FILES, total: FILES.length }),
  })).on(more)
);

type App = Awaited<ReturnType<typeof openApp>>;
const press = async ({ user }: App, name: string | RegExp) => user.click(await screen.findByRole('button', { name }));
const inDialog = () => within(screen.getByRole('dialog'));
const send = async ({ user }: App, name: string) => user.click(inDialog().getByRole('button', { name }));
const table = async () => within(await screen.findByRole('table', { name: 'Parts' }));
const act = async ({ user }: App, action: string) => {
  const trigger = await screen.findByRole('button', { name: 'Actions for SEAL-25 · Shaft seal' });
  await user.click(trigger);
  await user.click(await listOf(trigger).findByRole('menuitem', { name: action, hidden: true }));
};
const closed = () => waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());

test('what work needs, holds and has used stand beside each other', async () => {
  screenOf(1600);
  await openApp(PAGE, work());

  const parts = await table();
  expect(parts.getAllByRole('columnheader').map(({ textContent }) => textContent))
    .toEqual(['Part', 'Needed', 'Reserved', 'Used', 'Available', 'Unit cost', 'Actions']);
  const cells = within(parts.getByText(SMALL_SEAL.sku).closest('tr') as HTMLElement).getAllByRole('cell').map(({ textContent }) => textContent);
  expect(cells.slice(1, 6)).toEqual(['5 pcs', '3 pcs', '1 pcs', '1 pcs', '€12.50']);
});

test('without a right to the stock the needed parts have no link, no available quantity and no ledger', async () => {
  const server = work({ [`GET ${NEEDS}`]: () => ({
    parts: [{ ...NEEDED, available: null, unitCost: null, currency: null }], reservations: [], canPlan: false,
  }) }, ['ViewWorkOrders']);
  await openApp(PAGE, server);

  const parts = await table();
  expect(parts.queryByRole('link')).toBeNull();
  expect(parts.queryByRole('columnheader', { name: 'Available' })).toBeNull();
  expect(screen.queryByRole('button', { name: 'Add a needed part' })).toBeNull();
  expect(server.asked(`GET ${STOCK}/movements`)).toEqual([]);
});

test('the needed quantity is changed with the version that the person has seen', async () => {
  const server = work({ [CHANGE]: () => WORK_PARTS });
  const app = await openApp(PAGE, server);
  await act(app, 'Change the needed quantity');
  const quantity = inDialog().getByRole('spinbutton', { name: /^Needed/ });
  expect(quantity).toHaveValue('5');
  await app.user.clear(quantity);
  await app.user.type(quantity, '6');
  await send(app, 'Save');
  await closed();
  expect(server.sent(CHANGE)).toEqual([{ quantity: 6, version: 4 }]);
});

test('a part that is planned already says so before its need is replaced', async () => {
  const large = `PUT ${NEEDS}/${LARGE_SEAL.id}`;
  const server = work({ [large]: () => WORK_PARTS });
  const app = await openApp(PAGE, server);
  await press(app, 'Add a needed part');
  await chooseEntry(app.user, inDialog().getByRole('combobox', { name: /^Part/ }), 'SEAL-25 · Shaft seal');
  expect(await screen.findByText('This part is already planned: 5 pcs. Saving replaces that quantity.')).toBeVisible();

  await send(app, 'Cancel');
  await app.user.click(within(await screen.findByRole('alertdialog', { name: 'Close without saving?' })).getByRole('button', { name: 'Close without saving' }));
  await closed();
  await press(app, 'Add a needed part');
  await chooseEntry(app.user, inDialog().getByRole('combobox', { name: /^Part/ }), 'SEAL-40 · Shaft seal');
  await app.user.type(inDialog().getByRole('spinbutton', { name: /^Needed/ }), '2');
  await send(app, 'Save');
  await closed();
  expect(server.sent(large)).toEqual([{ quantity: 2, version: 0 }]);
});

test('a part is reserved from a bin of the site that has some of it, with what is still missing', async () => {
  const route = `POST ${STOCK}/reserve`;
  const empty = { ...ON_SHELF, binId: HELD.id, binCode: 'EMPTY', onHand: 3, reserved: 3 };
  const server = work({ [route]: () => undefined, [`GET ${STOCK}`]: () => ({ items: [ON_SHELF, empty], total: 2 }) });
  const app = await openApp(PAGE, server);
  await act(app, 'Reserve');
  expect(inDialog().getByRole('spinbutton', { name: /^Quantity/ })).toHaveValue('1');
  const bin = inDialog().getByRole('button', { name: /^Bin/ });
  await app.user.click(bin);
  await listOf(bin).findByRole('option', { name: 'Main store · A-01 (available: 1 pcs)', hidden: true });
  expect(listOf(bin).queryByRole('option', { name: /EMPTY/, hidden: true })).toBeNull();
  await app.user.click(listOf(bin).getByRole('option', { name: 'Main store · A-01 (available: 1 pcs)', hidden: true }));
  await send(app, 'Reserve');
  await closed();
  expect(server.sent(route)).toEqual([{ workOrderId: PUMP_CHECK.id, partId: SMALL_SEAL.id, binId: SHELF.id, quantity: 1 }]);
  expect(server.asked(`GET ${STOCK}`)[0]).toContain(`partId=${SMALL_SEAL.id}&facilityId=${PUMP_CHECK.facilityId}`);
});

test('the planner releases what is held, after a question', async () => {
  const route = `POST ${STOCK}/reservations/${HELD.id}/release`;
  const server = work({ [route]: () => undefined });
  const app = await openApp(PAGE, server);
  // Handing out has a right of its own.
  await screen.findByRole('button', { name: 'Release SEAL-25' });
  expect(screen.queryByRole('button', { name: 'Hand out SEAL-25' })).toBeNull();
  await press(app, 'Release SEAL-25');
  const question = await screen.findByRole('alertdialog');
  expect(within(question).getByText(/3 pcs of Shaft seal are no longer held/)).toBeVisible();
  await app.user.click(within(question).getByRole('button', { name: 'Release SEAL-25' }));
  await waitFor(() => expect(server.sent(route)).toHaveLength(1));
});

test('what was handed out stands with the work, and the rest goes back to its bin', async () => {
  const issues = `GET ${STOCK}/movements`;
  const back = `POST ${STOCK}/return`;
  const server = work({ [issues]: () => ({ items: [ISSUED], total: 1 }), [back]: () => undefined }, [...PLANNER, 'IssueStock']);
  const app = await openApp(PAGE, server);
  const issued = within(await screen.findByRole('list', { name: 'Handed out for this work' }));
  expect(issued.getByText(/^2 pcs, Main store · A-01/)).toBeVisible();
  expect(issued.getByText('Came back: 1 pcs')).toBeVisible();
  expect(server.asked(issues)[0]).toContain(`workOrderId=${PUMP_CHECK.id}&kind=Issue`);

  await press(app, 'Take back SEAL-25');
  await app.user.type(inDialog().getByRole('spinbutton', { name: /^Quantity/ }), '1');
  await waitFor(() => expect(inDialog().getByRole('button', { name: /^Bin/ })).toHaveTextContent(SHELF.code));
  await send(app, 'Take back');
  await closed();
  expect(server.sent(back)).toEqual([{ issueId: ISSUED.id, binId: SHELF.id, quantity: 1, reason: null }]);
});

const SERIALS = `GET ${STOCK}/serials`;
const HAND_OUT = `POST ${STOCK}/issue`;
/** Work whose template says that each seal needs its number. */
const numbered = (reply: Handler | Reply = () => undefined) => work({
  [`GET ${ONE}/materials`]: () => WORK_MATERIALS, [HAND_OUT]: reply,
}, [...PLANNER, 'IssueStock']);
const serials = () => inDialog().getByRole('textbox', { name: /^Serial numbers/ });
const code = () => inDialog().getByRole('textbox', { name: /^Code on the part/ });

test('a part that needs its number is handed out with the code and one number in each line', async () => {
  const server = numbered();
  const app = await openApp(PAGE, server);
  await press(app, 'Hand out SEAL-25');
  await waitFor(() => expect(serials()).toBeRequired());
  await send(app, 'Hand out');
  await waitFor(() => expect(serials()).toBeInvalid());
  expect(server.sent(HAND_OUT)).toEqual([]);

  // A hand scanner ends with Enter. That fills in the code and hands out nothing.
  await app.user.type(code(), 'SEAL-25{Enter}');
  await app.user.type(serials(), 'SN-1{Enter} SN-2 {Enter}{Enter}SN-3');
  expect(server.sent(HAND_OUT)).toEqual([]);
  await send(app, 'Hand out');
  await closed();
  expect(server.sent(HAND_OUT)).toEqual([
    { reservationId: HELD.id, quantity: 3, reason: null, code: 'SEAL-25', serials: ['SN-1', 'SN-2', 'SN-3'] },
  ]);
});

test.each([
  ['stock.wrong_code', 'This code belongs to another part. Scan the part that is reserved.'],
  ['stock.serial_in_use', 'This serial number is already in use. Check the number on the part.'],
])('the refusal %s stands in plain words and keeps what was entered', async (refusal, text) => {
  const app = await openApp(PAGE, numbered(problem(409, refusal)));
  await press(app, 'Hand out SEAL-25');
  await app.user.type(code(), 'SEAL-40');
  await app.user.type(serials(), 'SN-1');
  await send(app, 'Hand out');
  await expectAlert(text);
  expect(code()).toHaveValue('SEAL-40');
  expect(serials()).toHaveValue('SN-1');
});

test('a wrong count of numbers is explained at the numbers', async () => {
  const app = await openApp(PAGE, numbered(problem(400, 'validation.failed', { errors: { serials: ['not_supported'] } })));
  await press(app, 'Hand out SEAL-25');
  await app.user.type(serials(), 'SN-1');
  await send(app, 'Hand out');
  await waitFor(() => expect(serials()).toBeInvalid());
  expect(inDialog().getAllByText('Enter one serial number in each line, as many as pieces, and each only once.').length).toBeGreaterThan(0);
});

test('a numbered part comes back with a number that this issue handed out', async () => {
  const back = `POST ${STOCK}/return`;
  const server = work({
    [`GET ${STOCK}/movements`]: () => ({ items: [ISSUED], total: 1 }),
    [SERIALS]: () => ({ items: [SERIAL_OUT, { ...SERIAL_OUT, id: HELD.id, issueId: HELD.id, serial: 'SN-OTHER' }], total: 2 }),
    [back]: problem(409, 'stock.serial_not_issued'),
  }, [...PLANNER, 'IssueStock']);
  const app = await openApp(PAGE, server);
  await press(app, 'Take back SEAL-25');
  // Only the numbers of this issue: another one handed out the other number.
  expect(await screen.findByText('Still out: SN-1001')).toBeVisible();
  expect(server.asked(SERIALS)[0]).toContain(`partId=${SMALL_SEAL.id}&workOrderId=${PUMP_CHECK.id}&isOut=true`);
  await waitFor(() => expect(inDialog().getByRole('button', { name: /^Bin/ })).toHaveTextContent(SHELF.code));
  await app.user.type(inDialog().getByRole('spinbutton', { name: /^Quantity/ }), '1');
  await app.user.type(serials(), 'SN-9');
  await send(app, 'Take back');
  await expectAlert('This serial number was not issued here, or it is already back.');
  expect(server.sent(back)).toEqual([{ issueId: ISSUED.id, binId: SHELF.id, quantity: 1, reason: null, serials: ['SN-9'] }]);
});

test('work without parts says so', async () => {
  await openApp(PAGE, work({ [`GET ${NEEDS}`]: () => ({ parts: [], reservations: [], canPlan: true }) }));
  expect(await screen.findByText('No parts are planned for this work.')).toBeVisible();
  expect(screen.queryByRole('table', { name: 'Parts' })).toBeNull();
});

test('a part keeps its SKU on the page of the work', async () => {
  await openApp(PAGE, work());
  expect((await rowOf(SMALL_SEAL.sku)).getByRole('link', { name: 'Shaft seal' })).toHaveAttribute('href', `/parts/${SMALL_SEAL.id}`);
});

/** The page of the technician, who sees the stock but neither its costs nor a way to hand it out. */
const JOB_PAGE = `/field/my-jobs/${PUMP_CHECK.id}`;
const job = (more: Record<string, Handler | Reply> = {}) => work({
  [`GET ${ONE}`]: () => ({ ...JOB, id: PUMP_CHECK.id }),
  [`GET ${NEEDS}`]: () => ({ ...WORK_PARTS, parts: [{ ...NEEDED, unitCost: null, currency: null }] }),
  ...more,
}, ['ViewWorkOrders', 'ViewStock']);

test('the technician sees the parts of the own work and can neither hand them out nor take them back', async () => {
  screenOf(1600);
  await openApp(JOB_PAGE, job({ [`GET ${STOCK}/movements`]: () => ({ items: [ISSUED], total: 1 }) }));

  const parts = await table();
  expect(parts.getAllByRole('columnheader').map(({ textContent }) => textContent))
    .toEqual(['Part', 'Needed', 'Reserved', 'Used', 'Available', 'Actions']);
  const cells = within(parts.getByText(SMALL_SEAL.sku).closest('tr') as HTMLElement).getAllByRole('cell').map(({ textContent }) => textContent);
  expect(cells.slice(1, 5)).toEqual(['5 pcs', '3 pcs', '1 pcs', '1 pcs']);
  expect(await screen.findByRole('list', { name: 'Handed out for this work' })).toBeVisible();
  expect(screen.getByRole('button', { name: 'Release SEAL-25' })).toBeVisible();
  expect(screen.queryByRole('button', { name: 'Hand out SEAL-25' })).toBeNull();
  expect(screen.queryByRole('button', { name: 'Take back SEAL-25' })).toBeNull();
});

test('the technician says on the page of the job how much the work needs', async () => {
  const server = job({ [CHANGE]: () => WORK_PARTS });
  const app = await openApp(JOB_PAGE, server);
  await act(app, 'Change the needed quantity');
  const quantity = inDialog().getByRole('spinbutton', { name: /^Needed/ });
  await app.user.clear(quantity);
  await app.user.type(quantity, '6');
  await send(app, 'Save');
  await closed();
  expect(server.sent(CHANGE)).toEqual([{ quantity: 6, version: 4 }]);
});

test('on the page of a job that somebody else has the parts can only be read', async () => {
  await openApp(JOB_PAGE, job({
    [`GET ${ONE}`]: () => ({ ...JOB, id: PUMP_CHECK.id, canWork: false }),
    [`GET ${NEEDS}`]: () => ({ ...WORK_PARTS, canPlan: false }),
  }));
  await table();
  expect(screen.queryByRole('button', { name: 'Add a needed part' })).toBeNull();
  expect(screen.queryByRole('button', { name: 'Actions for SEAL-25 · Shaft seal' })).toBeNull();
  expect(screen.queryByRole('button', { name: 'Release SEAL-25' })).toBeNull();
});
