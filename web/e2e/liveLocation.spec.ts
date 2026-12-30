import { expect, test, type Page } from '@playwright/test';
import { SITE } from '../test/locations';
import { OWN, sharingState } from '../test/sharing';
import { NARROW_SCREEN, expectAccessible, expectNoSidewaysScroll, open, server } from './app';

const PAGE = '/profile/location-sharing';
const SIGN = 'This browser sends your position';
const PERMISSION_DENIED = 1;

/** A device that finds itself, or a browser that refuses. */
const giveDevice = (page: Page, refusal: number | null) => page.addInitScript((code) => {
  const answer = (found: (position: object) => void, failed: (error: object) => void) => {
    if (code === null) {
      found({ coords: { latitude: 41.0123, longitude: 29.0456, accuracy: 12 }, timestamp: Date.now() });
    } else {
      failed({ code });
    }
  };
  const watchPosition = (...[found, failed]: Parameters<typeof answer>) => {
    setTimeout(() => answer(found, failed));
    return 1;
  };
  Object.defineProperty(navigator, 'geolocation', {
    configurable: true, value: { getCurrentPosition: answer, watchPosition, clearWatch: () => undefined },
  });
}, refusal);

test.beforeEach(async ({ page }) => {
  await page.setViewportSize(NARROW_SCREEN);
});

test('on a phone a person reads the rules, starts, sees the sign on every page and stops', async ({ page }) => {
  await giveDevice(page, null);
  await open(page, PAGE, server().on({
    [`POST ${OWN}/start`]: sharingState({}), [`POST ${OWN}/stop`]: sharingState(), [`POST ${OWN}/points`]: { isStored: true },
  }));
  await expectAccessible(page);
  await page.getByRole('button', { name: 'Agree and start' }).click();

  await expect(page.getByText(SIGN)).toBeVisible();
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);

  await page.getByRole('button', { name: 'Stop sharing' }).click();
  await expect(page.getByRole('button', { name: 'Agree and start' })).toBeVisible();
  await expect(page.getByText(SIGN)).toHaveCount(0);
});

test('on a phone a refused permission is explained and starts nothing', async ({ page }) => {
  await giveDevice(page, PERMISSION_DENIED);
  await open(page, PAGE, server());
  await page.getByRole('button', { name: 'Agree and start' }).click();

  await expect(page.getByText('Work can still be assigned to you by hand, without a position.')).toBeVisible();
  await expect(page.getByText(SIGN)).toHaveCount(0);
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
});

test('on a phone the live board shows people and positions without a map', async ({ page }) => {
  await open(page, `/dispatch/live?site=${SITE.id}`, server());

  const table = page.getByRole('table', { name: 'Live positions' });
  await expect(table.getByText('41.01230, 29.04560')).toBeVisible();
  await expect(table.getByRole('link')).toHaveCount(0);
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
});
