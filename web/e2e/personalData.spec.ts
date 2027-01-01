import { expect, test } from '@playwright/test';
import { NORTH } from '../test/people';
import { CLEARED, DATA_REQUESTS, GONE, OWN_APPROVED, OWN_OPEN } from '../test/personalData';
import { NARROW_SCREEN, expectAccessible, expectNoSidewaysScroll, open, server } from './app';

const SCREENS = [{ name: 'a desktop', width: 1280, height: 800 }, { name: 'a phone', ...NARROW_SCREEN }];
const LIST = `/orgs/${NORTH.id}/personal-data-requests`;

for (const { name, ...size } of SCREENS) {
  test(`a person asks for deletion and an administrator decides on ${name}`, async ({ page }) => {
    let isAsked = false;
    let isDecided = false;
    const api = server().on({
      'GET /profile/security': { hasPassword: true, emailVerified: true, mfaEnabled: false, recoveryCodesLeft: 0 },
      'GET /profile/data-requests': () => ({ items: isAsked ? [OWN_APPROVED, OWN_OPEN] : [OWN_OPEN], total: isAsked ? 2 : 1 }),
      'POST /profile/data-requests': () => {
        isAsked = true;
        return OWN_APPROVED;
      },
      [`GET ${LIST}`]: () => ({ items: isDecided ? [CLEARED] : DATA_REQUESTS, total: isDecided ? 1 : DATA_REQUESTS.length }),
      [`POST ${LIST}/${GONE.id}/approve`]: () => {
        isDecided = true;
        return CLEARED;
      },
    });
    await page.setViewportSize(size);
    await open(page, '/profile/data', api);

    await page.getByRole('radio', { name: /^Delete my personal data/ }).check();
    await page.getByRole('button', { name: 'Send request' }).click();
    await page.getByLabel('Password').fill('old words');
    await expectAccessible(page);
    await page.getByRole('button', { name: 'Send request' }).click();
    await expect(page.getByText('Your request is sent. Nothing has changed yet.')).toBeVisible();
    await expect(page.getByText('Audit trail: kept. It shows later who changed what.')).toBeVisible();
    await expectNoSidewaysScroll(page);

    await page.getByRole('button', { name: 'Close account' }).click();
    await expect(page.getByText(/^Nobody can open this account again/)).toBeVisible();
    await expectAccessible(page);
    await page.getByRole('button', { name: 'Cancel' }).click();
    expect(api.sent('POST /profile/close')).toEqual([]);

    await page.goto('/admin/personal-data');
    await page.getByRole('button', { name: `Actions for ${GONE.displayName}` }).click();
    await page.getByRole('menuitem', { name: 'Approve' }).click();
    const dialog = page.getByRole('dialog');
    await dialog.getByLabel('Reason').fill('Nothing speaks against it.');
    await expectAccessible(page);
    await dialog.getByRole('button', { name: 'Approve' }).click();

    await expect(page.getByText('The request of Deniz Ak is approved.')).toBeVisible();
    await expect(page.getByText(CLEARED.displayName)).toBeVisible();
    await expectNoSidewaysScroll(page);
    await expectAccessible(page);
  });
}
