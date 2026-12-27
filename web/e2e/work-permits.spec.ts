import { expect, test, type Page } from '@playwright/test';
import { APPROVED_PERMIT, HOT_WORK, HOT_WORK_PAGE, PERMITS, PERMIT_TYPES, REVIEWED_PERMIT, TAKES_SIGNATURE } from '../test/permits';
import { PUMP_CHECK } from '../test/workOrders';
import { expectAccessible, expectNoSidewaysScroll, open, server } from './app';

const PHONE = { width: 320, height: 740 };
const pageOf = ({ item }: { item: { id: string } }) => `/work-permits/${item.id}`;

const expectUsable = async (page: Page) => {
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
};
const press = async (page: Page, name: string) => {
  await page.getByRole('button', { name, exact: true }).focus();
  await page.keyboard.press('Enter');
};
/** Whoever works with the keyboard goes on where the last step ended, not at the top of the browser window. */
const expectSomethingFocused = (page: Page) => (
  expect.poll(() => page.evaluate(() => document.activeElement !== null && document.activeElement !== document.body)).toBe(true)
);

test.beforeEach(async ({ page }) => {
  await page.setViewportSize(PHONE);
});

test('on a narrow phone a permit is approved with a signature, by keyboard only', async ({ page }) => {
  const api = server().on(TAKES_SIGNATURE);
  await open(page, pageOf(REVIEWED_PERMIT), api);
  await expect(page.getByRole('heading', { level: 1, name: `Hot work: permit for ${PUMP_CHECK.number}` })).toBeVisible();
  await expectUsable(page);
  await press(page, 'Approve and sign');
  const dialog = page.getByRole('dialog');
  await dialog.getByRole('button', { name: 'Type the name' }).press('Enter');
  await dialog.getByRole('textbox', { name: /^Full name/ }).focus();
  await page.keyboard.type('Ada Yılmaz');
  await expectUsable(page);
  await dialog.getByRole('button', { name: 'Approve and sign' }).press('Enter');
  await expect(dialog).toBeHidden();
  await expect(page.getByText('Approved, not started').first()).toBeVisible();
  await expectSomethingFocused(page);
  expect(api.sent(`POST ${PERMITS}/${REVIEWED_PERMIT.item.id}/approve`)).toHaveLength(1);
});

test('without a connection the approval is locked, and coming back sends nothing', async ({ page, context }) => {
  const api = server();
  await open(page, pageOf(REVIEWED_PERMIT), api);
  const approve = page.getByRole('button', { name: 'Approve and sign' });
  await expect(approve).toBeEnabled();
  await context.setOffline(true);
  await expect(page.getByText(/^No connection\. A permit is decided on the server/)).toBeVisible();
  await expect(approve).toBeDisabled();
  await expectUsable(page);
  await context.setOffline(false);
  await expect(approve).toBeEnabled();
  expect(api.sent(`POST ${PERMITS}/${REVIEWED_PERMIT.item.id}/approve`)).toHaveLength(0);
});

test('the crew confirms every point before the start', async ({ page }) => {
  const api = server();
  await open(page, pageOf(APPROVED_PERMIT), api);
  await press(page, 'Start the permit');
  const dialog = page.getByRole('dialog');
  for (const point of APPROVED_PERMIT.terms.preconditions) {
    await dialog.getByRole('checkbox', { name: point }).focus();
    await page.keyboard.press('Space');
  }

  await expectUsable(page);
  await dialog.getByRole('button', { name: 'Start the permit' }).press('Enter');
  await expect(dialog).toBeHidden();
  await expectSomethingFocused(page);
  expect(api.sent(`POST ${PERMITS}/${APPROVED_PERMIT.item.id}/start`)).toEqual([{ version: 5, confirmed: [0, 1] }]);
});

test('on a narrow phone the page of the work shows what is missing before the start', async ({ page }) => {
  await open(page, `/work-orders/${PUMP_CHECK.id}`, server());
  const needs = page.getByRole('list', { name: 'Permits that this work needs' });
  await expect(needs.getByText('Work may not begin')).toBeVisible();
  await expectUsable(page);
  await press(page, 'Choose the permits needed');
  await page.getByRole('dialog').getByRole('checkbox', { name: 'Hot work' }).focus();
  await page.keyboard.press('Space');
  await expect(page.getByRole('dialog').getByRole('textbox', { name: /^Reason/ })).toBeVisible();
  await expectUsable(page);
});

test('on a narrow phone the next version of a type is written and published', async ({ page }) => {
  const api = server();
  api.on({ [`POST ${PERMIT_TYPES}/${HOT_WORK.id}/publish`]: () => HOT_WORK_PAGE });
  await open(page, `/admin/work-permit-types/${HOT_WORK.id}`, api);
  await expectUsable(page);
  await press(page, 'Write the next version');
  await expect(page.getByRole('dialog')).toBeVisible();
  await expectUsable(page);
  await page.keyboard.press('Escape');
  await expect(page.getByRole('dialog')).toBeHidden();
  await press(page, 'Publish');
  await page.getByRole('alertdialog').getByRole('button', { name: 'Publish' }).press('Enter');
  await expect(page.getByText('Your changes are saved.')).toBeVisible();
  await expectSomethingFocused(page);
});
