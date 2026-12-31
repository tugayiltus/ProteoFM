import { expect, test } from '@playwright/test';
import { problem } from '../test/fakeApi';
import { account } from '../test/people';
import { open, server } from './app';

test('a person signs in with the keyboard only', async ({ page }) => {
  let isSignedIn = false;
  const api = server().on({
    'GET /me': () => (isSignedIn ? account() : problem(401, 'auth.required')),
    'POST /auth/local/sign-in': () => { isSignedIn = true; return undefined; },
  });
  await open(page, '/profile', api);
  await expect(page).toHaveURL(/\/sign-in/);
  await page.getByRole('textbox', { name: /organization/i }).focus();
  await page.keyboard.type('north');
  await page.getByRole('textbox', { name: /email/i }).focus();
  await page.keyboard.type('ada@north.test');
  await page.keyboard.press('Enter');
  await page.getByLabel(/^Password/).focus();
  await page.keyboard.type('a long password');
  await page.keyboard.press('Enter');
  await expect(page).toHaveURL(/\/profile$/);
  await expect(page.getByRole('heading', { level: 1 })).toBeFocused();
});

test('the table sorts and turns pages with the keyboard', async ({ page }) => {
  await open(page, '/trial/table', server());
  const firstCell = page.getByRole('row').nth(1).getByRole('cell').first();
  await expect(firstCell).toHaveText('Task 001');
  await page.getByRole('columnheader', { name: /Task/ }).getByRole('button').focus();
  await page.keyboard.press('Enter');
  await expect(firstCell).toHaveText('Task 200');
  await page.getByRole('button', { name: /next/i }).focus();
  await page.keyboard.press('Enter');
  await expect(firstCell).toHaveText('Task 180');
});

for (const timezoneId of ['Pacific/Kiritimati', 'America/Los_Angeles']) {
  test.describe(timezoneId, () => {
    test.use({ timezoneId });

    test('a chosen day stays the same day', async ({ page }) => {
      await open(page, '/trial/form', server('tr'));
      await page.getByRole('button', { name: 'Send' }).click();
      await expect(page.getByRole('textbox', { name: /^Title/ })).toBeFocused();
      await page.keyboard.type('Filter');
      await page.getByLabel(/^Due date/).first().fill('2026-12-31');
      await page.keyboard.press('Tab');
      await page.getByRole('button', { name: 'Send' }).click();
      await expect(page.getByText('Filter: 31 Ara 2026')).toBeVisible();
    });
  });
}

test('a new page takes the focus to its heading', async ({ page }) => {
  await open(page, '/menu', server());
  await page.getByRole('main').getByRole('link', { name: 'Security', exact: true }).click();
  await expect(page).toHaveURL(/\/profile\/security$/);
  await expect(page.getByRole('heading', { level: 1 })).toBeFocused();
});
