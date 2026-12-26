import { expect, test, type Page } from '@playwright/test';
import { problem } from '../test/fakeApi';
import { APPLIED, BLOCKED, IMPORTS, LOCATIONS_CSV, PREVIEW, READY } from '../test/imports';
import { expectAccessible, expectNoSidewaysScroll, open, server } from './app';

const APPLY = `POST ${IMPORTS}/${READY.id}/apply`;
const NARROW = { width: 320, height: 700 };
const created = (body: object) => Response.json(body, { status: 201 });
const file = (content = LOCATIONS_CSV) => ({ name: 'places.csv', mimeType: 'text/csv', buffer: Buffer.from(content) });

async function prepare(page: Page) {
  // The keyboard is enough: Enter opens a list, a letter finds the entry, and Enter takes it.
  await page.getByRole('combobox', { name: 'Type of data' }).focus();
  await page.keyboard.press('Enter');
  await page.keyboard.press('L');
  await page.keyboard.press('Enter');
  await expect(page.getByRole('combobox', { name: 'Type of data' })).toHaveText(/Locations/);

  await page.getByRole('button', { name: /^Site/ }).click();
  await page.getByRole('option', { name: 'Main site' }).click();
  await page.locator('input[type=file]').setInputFiles(file());
}

async function check(page: Page) {
  await page.getByRole('button', { name: 'Check the file' }).focus();
  await page.keyboard.press('Enter');
}

test('a file goes from the choice to the result', async ({ page }) => {
  const api = server().on({ [PREVIEW]: () => created(READY), [APPLY]: () => created(APPLIED) });
  await open(page, '/admin/imports', api);
  await prepare(page);
  await expect(page.getByRole('combobox', { name: 'code' })).toHaveText(/Code/);
  await expectAccessible(page);

  await check(page);
  await expect(page.getByRole('heading', { name: 'Preview' })).toBeFocused();
  await expectAccessible(page);

  await page.getByRole('button', { name: 'Import 2 rows' }).focus();
  await page.keyboard.press('Enter');
  await expect(page.getByRole('heading', { name: 'The import is finished' })).toBeFocused();
  await expect(page.getByText('2 records were added.')).toBeVisible();
  await expect(page).toHaveURL(/\/admin\/imports$/);
  await expectAccessible(page);
});

test('faulty rows fit on a narrow screen, and their list is stored as a file', async ({ page }) => {
  await page.setViewportSize(NARROW);
  await open(page, '/admin/imports', server().on({ [PREVIEW]: () => created(BLOCKED) }));
  await prepare(page);
  await expectNoSidewaysScroll(page);
  await check(page);
  await expect(page.getByText(/Some rows are faulty/)).toBeVisible();
  await expect(page.getByRole('button', { name: 'Import 0 rows' })).toBeDisabled();
  await expectNoSidewaysScroll(page);
  await expectAccessible(page);

  const download = page.waitForEvent('download');
  await page.getByRole('button', { name: 'Download the errors' }).click();
  expect((await download).suggestedFilename()).toBe('errors.csv');
});

test('a refused column takes the focus and tells the reason', async ({ page }) => {
  await open(page, '/admin/imports', server().on({
    [PREVIEW]: () => problem(400, 'import.mapping', { errors: { 'columns.1': ['import.column_unknown'], 'fields.name': ['required'] } }),
  }));
  await prepare(page);
  await page.locator('input[type=file]').setInputFiles(file('Label,code,type\nPump house,B7,Building\n'));
  await expect(page.getByRole('combobox', { name: 'Label' })).toBeVisible();
  await check(page);
  await expect(page.getByRole('combobox', { name: 'Label' })).toBeFocused();
  await expect(page.getByRole('main').getByText(/This header is not known/)).toBeVisible();
  await expect(page.getByText('No column stands for: Name.')).toBeVisible();
  await expectAccessible(page);
});
