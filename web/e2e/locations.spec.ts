import { expect, test } from '@playwright/test';
import { BUILDING, details, FLOOR, ROOM, SITE } from '../test/locations';
import { NORTH } from '../test/people';
import { open, server } from './app';

const ROOT = `/orgs/${NORTH.id}/locations`;

test('a location is found and opened with the keyboard only', async ({ page }) => {
  await open(page, '/locations', server());
  await page.getByRole('searchbox').focus();
  await page.keyboard.type('b1-2');
  await expect(page).toHaveURL(/\?search=b1-2$/);
  await expect(page.getByRole('searchbox')).toBeFocused();
  await expect(page.getByRole('table').getByRole('link')).toHaveText([SITE.name, BUILDING.name, FLOOR.name]);

  await page.getByRole('link', { name: FLOOR.name }).focus();
  await page.keyboard.press('Enter');
  await expect(page).toHaveURL(new RegExp(`/locations/${FLOOR.id}$`));
  await expect(page.getByRole('heading', { level: 1, name: FLOOR.name })).toBeFocused();

  await page.goBack();
  await expect(page.getByRole('searchbox')).toHaveValue('b1-2');
});

test('unsaved changes are kept until the person decides', async ({ page }) => {
  await open(page, '/locations', server());
  await page.goto(`/locations/${BUILDING.id}`);
  await page.getByRole('textbox', { name: /^Name/ }).fill('Research');
  await page.getByRole('link', { name: 'All locations' }).click();
  await page.getByRole('alertdialog').getByRole('button', { name: 'Cancel' }).click();
  await expect(page.getByRole('textbox', { name: /^Name/ })).toHaveValue('Research');
  await page.getByRole('link', { name: 'All locations' }).click();
  await page.getByRole('alertdialog').getByRole('button', { name: 'Leave' }).click();
  await expect(page).toHaveURL(/\/locations$/);
});

test('a building is deactivated after its effect was shown', async ({ page }) => {
  let building = details(BUILDING);
  const route = `${ROOT}/${BUILDING.id}`;
  const api = server().on({
    [`GET ${route}`]: () => building,
    [`POST ${route}/deactivate`]: () => { building = { ...building, isActive: false, version: 2 }; return building; },
  });
  await open(page, `/locations/${BUILDING.id}`, api);
  await page.getByRole('button', { name: 'Deactivate' }).click();
  const question = page.getByRole('alertdialog');
  await expect(question).toContainText('2 active locations below it');
  await question.getByRole('button', { name: 'Deactivate' }).click();
  await expect(page.getByRole('button', { name: 'Activate', exact: true })).toBeVisible();
  await expect(page.getByText('Inactive', { exact: true })).toBeVisible();
});

test('a deep location keeps a readable name on a narrow screen', async ({ page }) => {
  await page.setViewportSize({ width: 360, height: 800 });
  await open(page, '/locations?search=r204', server());
  const name = page.getByRole('link', { name: ROOM.name });
  const lines = await name.evaluate((link) => {
    const range = document.createRange();
    range.selectNodeContents(link);
    return new Set([...range.getClientRects()].map(({ top }) => top)).size;
  });
  expect(lines).toBeLessThanOrEqual(ROOM.name.split(' ').length);
  await expect(page.getByText('Inactive', { exact: true })).toBeInViewport({ ratio: 1 });
});
