import { expect, test } from '@playwright/test';
import { BOOSTER } from '../test/assets';
import { SITE } from '../test/locations';
import { NORTH } from '../test/people';
import { LEAK, WAITING } from '../test/requests';
import { WATER } from '../test/workCatalog';
import { expectAccessible, expectNoSidewaysScroll, open, server } from './app';

const PHONE = { width: 360, height: 740 };
const REQUESTS = `POST /orgs/${NORTH.id}/requests`;
const REJECT = `POST /orgs/${NORTH.id}/work-orders/${WAITING.id}/reject`;

test('on a phone a scanned asset is reported, and the photo page follows', async ({ page }) => {
  await page.setViewportSize(PHONE);
  const api = server().on({ [REQUESTS]: () => Response.json(LEAK, { status: 201 }) });
  await open(page, `/portal/requests/new?asset=${BOOSTER.id}`, api);

  await page.getByRole('combobox', { name: /^Category/ }).click();
  await page.getByRole('option', { name: WATER.name }).click();
  await page.getByRole('textbox', { name: /^Subject/ }).fill(LEAK.title);
  await page.getByRole('textbox', { name: /^Description/ }).fill(LEAK.description);
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
  await page.getByRole('button', { name: 'Send the request' }).click();

  await expect(page).toHaveURL(`/portal/requests/${LEAK.id}`);
  await expect(page.getByText('Choose a photo')).toBeVisible();
  expect(api.sent(REQUESTS)).toEqual([{
    facilityId: SITE.id, locationId: null, assetId: BOOSTER.id, categoryId: WATER.id, title: LEAK.title, description: LEAK.description,
  }]);
});

test('on a phone a request is rejected with the keyboard only', async ({ page }) => {
  await page.setViewportSize(PHONE);
  const api = server().on({ [REJECT]: () => ({ id: WAITING.id, number: WAITING.number, status: 'Rejected', version: 2 }) });
  await open(page, '/operations/approvals', api);
  await page.getByRole('button', { name: `Decide on ${WAITING.title}` }).focus();
  await page.keyboard.press('Enter');
  const dialog = page.getByRole('dialog', { name: WAITING.title });
  await expect(dialog).toBeVisible();
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);

  await dialog.getByRole('radio', { name: 'Approve' }).focus();
  await page.keyboard.press('ArrowRight');
  await expect(dialog.getByRole('radio', { name: 'Reject' })).toBeChecked();
  await expectAccessible(page);
  await dialog.getByRole('textbox', { name: /^Reason/ }).focus();
  await page.keyboard.type('Not ours');
  await dialog.getByRole('button', { name: 'Reject' }).focus();
  await page.keyboard.press('Enter');

  await expect(dialog).toBeHidden();
  expect(api.sent(REJECT)).toEqual([{ version: 1, reason: 'Not ours', internalNote: null }]);
});
