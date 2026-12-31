import { expect, test } from '@playwright/test';
import { CATALOGUE, COMPLETED_WORK } from '../test/reportCatalogue';
import { PUMP_CHECK } from '../test/workOrders';
import { NARROW_SCREEN, expectAccessible, expectNoSidewaysScroll, open, searchFor, server } from './app';

const RESULT = `GET ${CATALOGUE}/${COMPLETED_WORK.id}`;
const EXPORT = `${RESULT}/export`;
const FILE_NAME = 'R02-2027-01-04.pdf';
const last = (api: ReturnType<typeof server>, route: string) => Object.fromEntries(new URLSearchParams(api.asked(route).at(-1)));

test('on a phone a report is found, grouped and saved, and leads to its records', async ({ page }) => {
  await page.setViewportSize(NARROW_SCREEN);
  const api = server().on({
    [EXPORT]: () => new Response('%PDF-1.7', { headers: { 'Content-Type': 'application/pdf', 'Content-Disposition': `attachment; filename=${FILE_NAME}` } }),
  });
  await open(page, '/reports', api);
  await page.getByRole('searchbox', { name: 'Search by name or description' }).focus();
  await searchFor(page, COMPLETED_WORK.name);
  // Playwright counts the level of the element, and the page tells level 2 through `aria-level`.
  await expect(page.getByRole('main').getByRole('heading', { level: 3 })).toHaveCount(1);
  await page.getByRole('link', { name: COMPLETED_WORK.name, exact: true }).focus();
  await page.keyboard.press('Enter');
  await expect(page.getByRole('heading', { level: 1, name: COMPLETED_WORK.name })).toBeVisible();

  await page.getByRole('combobox', { name: 'Group by' }).click();
  await page.getByRole('option', { name: 'Site', exact: true }).click();
  await expect(page).toHaveURL(/dimension=Site/);
  await expect(page.getByRole('table', { name: 'By Site' })).toBeVisible();
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);

  const download = page.waitForEvent('download');
  await page.getByRole('button', { name: 'Export as PDF' }).focus();
  await page.keyboard.press('Enter');
  expect((await download).suggestedFilename()).toBe(FILE_NAME);
  expect(last(api, EXPORT)).toEqual({ format: 'Pdf', language: 'en' });
  await expect(page.getByText(`The file ${FILE_NAME} was handed to the browser.`)).toBeVisible();

  await page.getByRole('table', { name: 'Records' }).getByRole('link', { name: PUMP_CHECK.title }).focus();
  await page.keyboard.press('Enter');
  await expect(page).toHaveURL(new RegExp(`/work-orders/${PUMP_CHECK.id}$`));
});
