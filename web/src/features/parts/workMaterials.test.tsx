// @vitest-environment jsdom
import { screen, waitFor, within } from '@testing-library/react';
import { expect, test } from 'vitest';
import { FakeApi, problem, type Handler, type Reply } from '../../../test/fakeApi';
import { FILES, MANUAL } from '../../../test/files';
import { SITE, TREE } from '../../../test/locations';
import { WORK_MATERIALS } from '../../../test/materials';
import { openApp } from '../../../test/openApp';
import { onParts, PARTS, SMALL_SEAL } from '../../../test/parts';
import { account, NORTH } from '../../../test/people';
import { ASKING, onPurchases, PURCHASE_NEEDS, REQUESTS, SHORTAGE, WORK_REQUEST } from '../../../test/purchasing';
import { screenOf } from '../../../test/screens';
import { REQUEST_CATEGORIES } from '../../../test/workCatalog';
import { JOB, PUMP_CHECK, sideRoutes, WORK_HISTORY } from '../../../test/workOrders';
import { stateOf } from './materials';

const ONE = `/orgs/${NORTH.id}/work-orders/${PUMP_CHECK.id}`;
const PAGE = `/work-orders/${PUMP_CHECK.id}`;
const MATERIALS = `GET ${ONE}/materials`;
const [NEED] = WORK_MATERIALS.parts;

const work = (more: Record<string, Handler | Reply> = {}) => onPurchases(onParts(new FakeApi({
  'GET /me': account({ permissions: ASKING }),
  ...sideRoutes(ONE),
  [`GET /orgs/${NORTH.id}/locations/tree`]: () => TREE,
  [`GET /orgs/${NORTH.id}/request-categories`]: () => ({ items: REQUEST_CATEGORIES, total: REQUEST_CATEGORIES.length }),
  [`GET ${ONE}`]: () => PUMP_CHECK,
  [`GET ${ONE}/history`]: () => ({ items: WORK_HISTORY, total: WORK_HISTORY.length }),
  [`GET ${ONE}/time-entries`]: () => ({ items: [], total: 0 }),
  [`GET ${ONE}/files`]: () => ({ items: FILES, total: FILES.length }),
  [MATERIALS]: () => WORK_MATERIALS,
}))).on(more);

const table = async () => within(await screen.findByRole('table', { name: 'Materials' }));

test('the materials of work stand in separate columns, with one sentence for all of them', async () => {
  screenOf(1600);
  await openApp(PAGE, work());
  const materials = await table();
  expect(materials.getAllByRole('columnheader').map(({ textContent }) => textContent))
    .toEqual(['Part', 'Needed', 'Spare quantity', 'Reserved', 'Used', 'Available', 'Missing']);
  const cells = within(materials.getByText(SMALL_SEAL.sku).closest('tr') as HTMLElement).getAllByRole('cell').map(({ textContent }) => textContent);
  expect(cells.slice(1, 6)).toEqual(['4 pcs', '1 pcs', '1 pcs', '0 pcs', '2 pcs']);
  expect(cells[6]).toMatch(/^2 pcs/);
  expect(materials.getByText('Needs serial numbers')).toBeVisible();
  expect(screen.getByText('Parts are missing. The work cannot start until they are there.')).toBeVisible();
});

test('the expected cost is named an estimate, the document opens and the vendor is only named', async () => {
  await openApp(PAGE, work());
  await table();
  expect(screen.getByText(/TRY\s450\.00\. This is no real cost and counts in no total\./)).toBeVisible();
  // The files of the work can name the same document again.
  const document = screen.getByRole('definition', { name: (_name, element) => element.textContent === MANUAL.name });
  expect(within(document).getByRole('link', { name: MANUAL.name })).toHaveAttribute('href', expect.stringContaining(MANUAL.id));
  expect(screen.getByText('Usual vendor')).toBeVisible();
});

test.each([
  [true, false, 'enough'], [false, false, 'missingParts'], [false, true, 'missingStops'], [null, true, 'hiddenStock'],
] as const)('enough %s and needed first %s give the sentence %s', (isEnough, requiresParts, state) => {
  expect(stateOf({ isEnough, requiresParts })).toBe(state);
});

test('a person who may not see the stock reads that it is hidden, not that nothing is there', async () => {
  await openApp(PAGE, work({
    [MATERIALS]: () => ({
      ...WORK_MATERIALS, isEnough: null, expectedCost: null, currency: null, vendor: null, canRequestPurchase: false,
      parts: [{ ...NEED, available: null, missing: null }],
    }),
  }));
  const materials = await table();
  expect(materials.queryByRole('columnheader', { name: 'Available' })).not.toBeInTheDocument();
  expect(materials.queryByRole('columnheader', { name: 'Missing' })).not.toBeInTheDocument();
  expect(screen.getByText(/^You may not see the stock/)).toBeVisible();
});

test('follow-up work shows its reason, the piece and the work that it comes from', async () => {
  await openApp(PAGE, work({
    [MATERIALS]: () => ({
      ...WORK_MATERIALS, parts: [], isEnough: true, expectedCost: null, currency: null, document: null, vendor: null,
      followUp: { reason: 'The pressure is too high.', serial: 'SN-7', needsService: true, origin: { id: JOB.id, name: JOB.number } },
    }),
  }));
  expect(await screen.findByText('The pressure is too high.')).toBeVisible();
  expect(screen.getByText('SN-7')).toBeVisible();
  expect(screen.getByText('Another company is needed for it. Nothing has been ordered.')).toBeVisible();
  expect(screen.getByRole('link', { name: JOB.number })).toHaveAttribute('href', `/work-orders/${JOB.id}`);
  expect(screen.queryByRole('table', { name: 'Materials' })).not.toBeInTheDocument();
});

test('a missing part leads to a request that is filled in and goes out only when the person sends it', async () => {
  const route = `POST ${REQUESTS}`;
  const server = work({ [route]: () => WORK_REQUEST });
  const { user } = await openApp(PAGE, server);
  await user.click((await table()).getByRole('link', { name: 'Ask for SEAL-25' }));
  const dialog = within(await screen.findByRole('dialog'));
  expect(dialog.getByRole('spinbutton', { name: /^Quantity/ })).toHaveValue('2');
  expect(server.sent(route)).toEqual([]);
  await user.click(dialog.getByRole('button', { name: 'Ask for a part' }));
  await waitFor(() => expect(screen.queryByRole('dialog')).toBeNull());
  expect(server.sent(route)).toEqual([expect.objectContaining({ workOrderId: PUMP_CHECK.id, partId: SMALL_SEAL.id, quantity: 2 })]);
});

test('a link to a part that somebody has asked for in the meantime opens no request', async () => {
  await openApp(`/purchasing?work=${PUMP_CHECK.id}&ask=${SMALL_SEAL.id}&site=${PUMP_CHECK.facilityId}&quantity=2`, work({
    [`GET ${PURCHASE_NEEDS}`]: () => [{ ...SHORTAGE, requested: 6, missing: 0 }],
  }));
  expect(await screen.findByText(/^There is nothing to ask for: this part is no longer missing/)).toBeVisible();
  expect(screen.queryByRole('dialog')).toBeNull();
});

test('a link without a work order fills in the site, the part and the quantity', async () => {
  const route = `POST ${REQUESTS}`;
  const server = work({
    [route]: () => WORK_REQUEST,
    [`GET ${PARTS}/${SMALL_SEAL.id}`]: () => ({ part: SMALL_SEAL, equivalents: [], assets: [] }),
  });
  const { user } = await openApp(`/purchasing?ask=${SMALL_SEAL.id}&site=${SITE.id}&quantity=3`, server);
  const dialog = within(await screen.findByRole('dialog'));
  expect(dialog.getByRole('button', { name: /SEAL-25 · Shaft seal/ })).toBeVisible();
  await user.click(dialog.getByRole('button', { name: 'Ask for a part' }));
  await waitFor(() => expect(server.sent(route)).toEqual([expect.objectContaining({ facilityId: SITE.id, partId: SMALL_SEAL.id, quantity: 3 })]));
});

test('a start that is refused for missing parts names them', async () => {
  const start = `POST ${ONE}/start`;
  const { user } = await openApp(`/field/my-jobs/${PUMP_CHECK.id}`, work({
    [`GET ${ONE}`]: () => ({ ...JOB, id: PUMP_CHECK.id, status: 'Assigned' }),
    [start]: () => problem(409, 'work_order.parts_missing'),
  }));
  expect(screen.queryByRole('list', { name: 'Missing for the start' })).not.toBeInTheDocument();
  await user.click(await screen.findByRole('button', { name: 'Start the work' }));
  const missing = within(await screen.findByRole('list', { name: 'Missing for the start' }));
  expect(missing.getByText('SEAL-25 · Shaft seal')).toBeVisible();
  expect(missing.getByText('2 pcs')).toBeVisible();
});
