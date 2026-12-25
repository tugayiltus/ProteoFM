import { expect, test } from '@playwright/test';
import { BOOSTER } from '../test/assets';
import { NORTH } from '../test/people';
import { open, server } from './app';

const ONE = `/orgs/${NORTH.id}/assets/${BOOSTER.id}`;

// East and west of the date line: a day that went through a time zone would be another one in one of them.
for (const timezoneId of ['Pacific/Auckland', 'America/Los_Angeles']) {
  test.describe(`in ${timezoneId}`, () => {
    test.use({ timezoneId });

    test('a day stays the same day', async ({ page }) => {
      const api = server().on({ [`PUT ${ONE}`]: () => BOOSTER });
      await open(page, `/assets/${BOOSTER.id}?tab=service`, api);
      await expect(page.getByText('Jan 1, 2026').first()).toBeVisible();
      await expect(page.getByText('Dec 31, 2027')).toBeVisible();

      await page.goto(`/assets/${BOOSTER.id}/edit`);
      const end = page.getByLabel(/^Warranty until/);
      await end.fill('01/01/2028');
      await end.press('Enter');
      await page.getByRole('button', { name: 'Save' }).click();
      await expect(page).toHaveURL(new RegExp(`/assets/${BOOSTER.id}$`));
      expect(api.sent(`PUT ${ONE}`)).toEqual([expect.objectContaining({
        version: BOOSTER.version, installedOn: '2026-01-01', warrantyStartsOn: '2026-01-01', warrantyEndsOn: '2028-01-01',
      })]);
    });
  });
}

test('the filters stay in the address after opening an asset and going back', async ({ page }) => {
  await open(page, '/assets?criticality=High', server());
  await page.getByRole('searchbox', { name: 'Search by name, code or serial number' }).fill('pump');
  await expect(page).toHaveURL(/criticality=High&search=pump/);
  await page.getByRole('link', { name: BOOSTER.name }).click();
  await expect(page.getByRole('heading', { level: 1, name: BOOSTER.name })).toBeVisible();
  await page.goBack();
  await expect(page).toHaveURL(/criticality=High&search=pump/);
  await expect(page.getByRole('searchbox', { name: 'Search by name, code or serial number' })).toHaveValue('pump');
});
