import { expect, type Browser, type Page } from '@playwright/test';
import { CHECKED, test } from './installation';
import { administer, choose, closeWork, join, submit, type Row } from './people';

const TITLE = 'New belts for the pump';
const SKU = 'BELT-7';
const BIN = 'S-1';
const TEXT = 'The second belt is on its way.';
const [PRICE, NEEDED, IN_STORE] = [250, 2, 1];
const SPENT = PRICE * NEEDED;
// Between the currency and the amount stands a space that does not break.
const [SPENT_TEXT, ANY_AMOUNT] = [/^TRY\s500\.00$/, /TRY\s\d/];

interface Order { order: Row }
interface Summary { totals: { currency: string; parts: number; total: number }[] }

/** The administrator prepares a site with a pump, one belt in the store and a plan of money, and invites two people. */
async function prepare(browser: Browser, organization: string) {
  const { context, base, read, add, put, memberOf } = await administer(browser, organization);
  const facility = await add('locations', { kind: 'Facility', parentId: null, code: 'DEPOT', name: 'Depot', timeZone: 'UTC' });
  const kind = await add('asset-categories', { code: 'PUMP', name: 'Pumps' });
  const pump = await add('assets', { code: 'P-7', name: 'Pump', categoryId: kind.id, facilityId: facility.id, criticality: 'Low' });
  const { part } = await add<{ part: Row }>('parts', { sku: SKU, name: 'Belt', unit: 'Piece', unitCost: PRICE, currency: 'TRY' });
  const store = await add('warehouses', { facilityId: facility.id, code: 'DEPOT', name: 'Depot store' });
  const bin = await add(`warehouses/${store.id}/bins`, { code: BIN });
  await add('stock/receive', { partId: part.id, binId: bin.id, quantity: IN_STORE });
  const vendor = await add('vendors', {
    kind: 'Service', name: 'Belts and more', facilityIds: [facility.id], categoryIds: [], partIds: [], assetIds: [],
  });
  const year = new Date().getUTCFullYear();
  const budget = await add('annual-budgets', {
    year, currency: 'TRY', lines: [{ facilityId: facility.id, kind: 'Part', month: null, amount: 1000 }],
  });
  await add(`annual-budgets/${budget.id}/approve`, { version: 1 });
  for (const [name, role] of [['tess', 'Technician'], ['finn', 'FacilityAdmin']]) {
    await add('invitations', { email: `${name}@${organization}.test`, grants: [{ role, facilityId: facility.id }] });
  }

  /** The work is for Tess, who must have joined. */
  const plan = async () => {
    const { items: [corrective] } = await read<{ items: Row[] }>('work-types?key=corrective');
    const work = await add('work-orders', {
      facilityId: facility.id, workTypeId: corrective?.id, priority: 'Medium', title: TITLE, description: 'Both belts are worn.',
      assetId: pump.id, assignment: { assigneeId: await memberOf('tess'), teamId: null },
    });
    await put(`work-orders/${work.id}/parts/${part.id}`, { quantity: NEEDED, version: 0 });
    return work.id;
  };

  /** Writes the order for what Tess asked for. It waits until somebody else approves it. */
  const order = async () => {
    const { items: [request] } = await read<{ items: Row[] }>(`purchase-requests?facilityId=${facility.id}`);
    const { order: written } = await add<Order>('purchase-orders', {
      facilityId: facility.id, warehouseId: store.id, vendorId: vendor.id, currency: 'TRY', deliveryAddress: 'Gate 2', invoiceAddress: 'Office 1',
      lines: [{
        partId: part.id, quantity: NEEDED - IN_STORE, requestId: request?.id,
        price: { packSize: 1, packPrice: PRICE, discountPercent: 0, taxPercent: 20, carriage: 0 },
      }],
    });
    await add<Order>(`purchase-orders/${written.id}/submit`, { version: written.version });
    return written.id;
  };
  const send = async (id: string) => {
    const { order: { version } } = await read<Order>(`purchase-orders/${id}`);
    await add<Order>(`purchase-orders/${id}/send`, { version });
  };
  const reserve = (work: string) => add('stock/reserve', { workOrderId: work, partId: part.id, binId: bin.id, quantity: NEEDED });
  return { base, budget: budget.id, plan, order, send, reserve, close: () => context.close() };
}

type Setup = Awaited<ReturnType<typeof prepare>>;

/** Tess asks for the belt that is missing, Finn approves the order and books what arrived. */
async function buy(tess: Page, finn: Page, setup: Setup, work: string) {
  await tess.goto(`/work-orders/${work}`);
  await tess.getByRole('button', { name: `Ask for ${SKU}` }).click();
  const request = tess.getByRole('dialog', { name: 'Ask for a part' });
  await expect(request.getByRole('spinbutton', { name: /^Quantity/ })).toHaveValue('1');
  await request.getByRole('button', { name: 'Ask for a part' }).click();
  await expect(request).toBeHidden();
  await expect(tess.getByText('Nothing to ask for: 1 pcs are already being bought.')).toBeVisible();

  const order = await setup.order();
  await finn.goto(`/purchasing/orders/${order}`);
  await finn.getByRole('button', { name: 'Approve', exact: true }).click();
  await expect(finn.getByRole('button', { name: 'Approve', exact: true })).toHaveCount(0);
  await setup.send(order);
  await finn.reload();
  await finn.getByRole('button', { name: 'Receive goods' }).click();
  const delivery = finn.getByRole('dialog', { name: 'Receive goods' });
  await delivery.getByRole('spinbutton', { name: /^Quantity/ }).fill('1');
  await delivery.getByRole('combobox', { name: /^Bin/ }).click();
  await finn.getByRole('option', { name: BIN }).click();
  await delivery.getByRole('button', { name: 'Book' }).click();
  await expect(delivery).toBeHidden();
  await expect(finn.getByRole('button', { name: 'Receive goods' })).toHaveCount(0);

  await tess.reload();
  await expect(tess.getByText('Nothing is missing.')).toBeVisible();
}

/** Tess writes about the work, and Finn opens it from the message. */
async function talk(tess: Page, finn: Page, work: string) {
  await tess.goto('/messages');
  await tess.getByRole('button', { name: 'New conversation' }).click();
  const dialog = tess.getByRole('dialog', { name: 'New conversation' });
  await dialog.getByRole('button', { name: /Finn/ }).click();
  await dialog.getByRole('button', { name: 'Open the conversation' }).click();
  await expect(tess).toHaveURL(/\/messages\/[0-9a-f-]{36}$/);
  await tess.getByRole('button', { name: 'Link a work order' }).click();
  await choose(tess, /^Work order/, TITLE);
  await tess.getByRole('textbox', { name: 'Message' }).fill(TEXT);
  await tess.getByRole('button', { name: 'Send' }).click();
  await expect(tess.getByText('Sent', { exact: true })).toBeVisible();

  await finn.goto('/messages');
  await finn.getByRole('link', { name: /Tess/ }).click();
  const thread = finn.getByRole('group', { name: 'Conversation: Tess' });
  await expect(thread.getByText(TEXT)).toBeVisible(CHECKED);
  await thread.getByRole('link', { name: new RegExp(TITLE) }).click();
  await expect(finn).toHaveURL(new RegExp(`/work-orders/${work}$`));
}

test('a missing belt is asked for, bought, used and counted, and the same amount stands on every page', async ({ browser, page: tess }, { project }) => {
  test.slow();
  const organization = project.name;
  const setup = await prepare(browser, organization);
  const window = await browser.newContext();
  const finn = await window.newPage();
  await join(tess, `tess@${organization}.test`, 'Tess');
  await join(finn, `finn@${organization}.test`, 'Finn');
  const work = await setup.plan();

  await tess.goto(`/field/my-jobs/${work}`);
  await tess.getByRole('button', { name: 'Start the work' }).click();
  await expect(tess.getByRole('button', { name: 'Submit for review' })).toBeVisible();
  await buy(tess, finn, setup, work);
  await talk(tess, finn, work);

  await setup.reserve(work);
  await finn.reload();
  await finn.getByRole('button', { name: `Hand out ${SKU}` }).click();
  const handOut = finn.getByRole('dialog', { name: 'Hand out' });
  await handOut.getByRole('button', { name: 'Hand out', exact: true }).click();
  await expect(handOut).toBeHidden();
  await tess.goto(`/field/my-jobs/${work}`);
  await submit(tess, 'Both belts are new');
  await closeWork(finn, work);

  // The work, the list of costs, the plan of the year and the report name one amount.
  const sums = finn.getByRole('table', { name: 'Sums by currency' });
  await expect(sums.getByText(SPENT_TEXT).last()).toBeVisible();
  await finn.goto(`/costs?work=${work}`);
  await expect(sums.getByText(SPENT_TEXT).last()).toBeVisible();
  await finn.goto(`/budgets/annual/${setup.budget}`);
  // What is spent and what is left of 1000 are the same amount.
  await expect(finn.getByText(SPENT_TEXT).first()).toBeVisible();
  await finn.goto('/reports/R42');
  await expect(finn.getByRole('row', { name: new RegExp(TITLE) })).toContainText(SPENT.toFixed(2));
  const { totals } = await (await finn.request.get(`${setup.base}/costs/summary?workOrderId=${work}`)).json() as Summary;
  expect(totals).toMatchObject([{ currency: 'TRY', parts: SPENT, total: SPENT }]);

  // Tess used the belts and sees no amount, on the page of the work or by the address of the costs.
  await tess.goto(`/work-orders/${work}`);
  await expect(tess.getByRole('table', { name: 'Parts', exact: true })).toBeVisible();
  await expect(tess.getByText(ANY_AMOUNT)).toHaveCount(0);
  expect((await tess.request.get(`${setup.base}/costs/summary?workOrderId=${work}`)).status()).toBe(403);
  await window.close();
  await setup.close();
});
