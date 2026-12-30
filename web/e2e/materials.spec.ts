import { expect, test, type Page } from '@playwright/test';
import { MANUAL } from '../test/files';
import { SITE } from '../test/locations';
import { SEAL_CHANGE, WORK_MATERIALS } from '../test/materials';
import { SERIAL_OUT, SMALL_SEAL, STOCK } from '../test/parts';
import { NORTH } from '../test/people';
import { procedureServer } from '../test/procedures';
import { REQUESTS, SHORTAGE } from '../test/purchasing';
import { PUMP_CARE } from '../test/vendors';
import { PUMP_CHECK } from '../test/workOrders';
import { expectAccessible, expectNoSidewaysScroll, NARROW_SCREEN, open, server } from './app';

const TEMPLATES = `/orgs/${NORTH.id}/work-order-templates`;
const WORK = `/orgs/${NORTH.id}/work-orders/${PUMP_CHECK.id}`;

const expectUsable = async (page: Page) => {
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
};

test.beforeEach(async ({ page }) => {
  await page.setViewportSize(NARROW_SCREEN);
});

test('a template says on a phone what new work needs', async ({ page }) => {
  const change = `PUT ${TEMPLATES}/${SEAL_CHANGE.id}`;
  const api = server().on({
    ...procedureServer({ files: [MANUAL] }).routes,
    [`GET ${TEMPLATES}`]: () => ({ items: [SEAL_CHANGE], total: 1 }),
    [change]: () => SEAL_CHANGE,
  });
  await open(page, '/admin/templates', api);
  await page.getByRole('button', { name: `Actions for ${SEAL_CHANGE.name}` }).click();
  await page.getByRole('menuitem', { name: 'Edit' }).click();
  const dialog = page.getByRole('dialog');
  await expect(dialog.getByRole('group', { name: 'Part 1' })).toBeVisible();
  await expectUsable(page);
  await dialog.getByRole('spinbutton', { name: /^Spare quantity/ }).fill('2');
  await dialog.getByRole('button', { name: 'Save' }).click();
  await expect(dialog).toBeHidden();
  expect(api.sent(change)).toEqual([expect.objectContaining({ materials: {
    parts: [{ partId: SMALL_SEAL.id, quantity: 2, spareQuantity: 2, needsSerial: true }],
    expectedCost: 450, currency: 'TRY', documentId: MANUAL.id, vendorId: PUMP_CARE.id, requiresParts: true,
  } })]);
});

test('work says on a phone what is missing and leads to a request that is filled in', async ({ page }) => {
  const api = server().on({
    [`GET ${WORK}/materials`]: () => WORK_MATERIALS,
    [`GET ${WORK}/purchase-needs`]: () => [SHORTAGE],
  });
  await open(page, `/work-orders/${PUMP_CHECK.id}`, api);
  await expect(page.getByText('Parts are missing. The work cannot start until they are there.')).toBeVisible();
  await expectUsable(page);
  await page.getByRole('table', { name: 'Materials' }).getByRole('link', { name: 'Ask for SEAL-25' }).press('Enter');
  const dialog = page.getByRole('dialog');
  await expect(dialog.getByRole('spinbutton', { name: /^Quantity/ })).toHaveValue('2');
  await expectUsable(page);
  expect(api.sent(`POST ${REQUESTS}`)).toEqual([]);
});

test('a numbered part is handed out on a phone with its code and its numbers', async ({ page }) => {
  const issue = `POST ${STOCK}/issue`;
  const api = server().on({ [`GET ${WORK}/materials`]: () => WORK_MATERIALS, [issue]: () => undefined });
  await open(page, `/work-orders/${PUMP_CHECK.id}`, api);
  await page.getByRole('button', { name: 'Hand out SEAL-25' }).click();
  const dialog = page.getByRole('dialog');
  await expectUsable(page);
  await dialog.getByRole('textbox', { name: /^Code on the part/ }).fill('SEAL-25');
  await dialog.getByRole('textbox', { name: /^Serial numbers/ }).fill('SN-1\nSN-2\nSN-3');
  await dialog.getByRole('button', { name: 'Hand out' }).click();
  await expect(dialog).toBeHidden();
  expect(api.sent(issue)).toEqual([expect.objectContaining({ quantity: 3, code: 'SEAL-25', serials: ['SN-1', 'SN-2', 'SN-3'] })]);
});

test('the history of the serial numbers can be read on a phone', async ({ page }) => {
  const api = server().on({ [`GET ${STOCK}/serials`]: () => ({ items: [SERIAL_OUT], total: 1 }) });
  await open(page, `/parts/${SMALL_SEAL.id}?tab=serials`, api);
  await expect(page.getByRole('table', { name: 'Serial numbers' }).getByText(SERIAL_OUT.serial)).toBeVisible();
  await expectUsable(page);
});

test('the needs of some days can be read on a phone', async ({ page }) => {
  await open(page, `/stock/window-needs?site=${SITE.id}&from=2027-01-04&to=2027-01-10`, server());
  const table = page.getByRole('table', { name: 'Needs of a window' });
  await expect(table.getByText('Main store: 2 pcs late. Do not count on it.')).toBeVisible();
  await expectUsable(page);
});
