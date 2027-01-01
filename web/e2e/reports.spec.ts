import { readFile } from 'node:fs/promises';
import { expect, test } from '@playwright/test';
import { problem } from '../test/fakeApi';
import { BORA, MEMBERS } from '../test/members';
import { NORTH } from '../test/people';
import { PORTAL_DASHBOARD } from '../test/reports';
import { CAN, PUMP_CHECK } from '../test/workOrders';
import { NARROW_SCREEN, expectAccessible, expectNoSidewaysScroll, open, searchFor, server } from './app';

const DASHBOARD = `GET /orgs/${NORTH.id}/dashboard`;
const REPORT = `GET /orgs/${NORTH.id}/reports/work-orders`;
const EXPORT = `${REPORT}/export`;
const ACTIVITIES = `GET /orgs/${NORTH.id}/activities`;
const WORK = `GET /orgs/${NORTH.id}/work-orders`;
const PEOPLE = `GET /orgs/${NORTH.id}/members`;
const FILE_NAME = 'work-orders-2027-01-04.csv';

test('on a phone a figure leads to the work behind it with the keyboard only, and its filter can be taken away', async ({ page }) => {
  await page.setViewportSize(NARROW_SCREEN);
  const api = server();
  await open(page, '/dashboard', api);
  await page.getByRole('link', { name: 'Overdue: 2' }).focus();
  await page.keyboard.press('Enter');

  await expect(page).toHaveURL(/\/work-orders\?/);
  // The address changes a moment before the page, and the dashboard shows the same work.
  await expect(page.getByRole('heading', { level: 1, name: 'Work orders' })).toBeVisible();
  await expect(page.getByRole('link', { name: PUMP_CHECK.title })).toBeVisible();
  expect(Object.fromEntries(new URLSearchParams(api.asked(WORK).at(-1)))).toMatchObject({ measure: 'Overdue', today: 'true' });
  const filters = page.getByRole('group', { name: 'Also filtered by' });
  await expect(filters).toContainText('Overdue');
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);

  await filters.getByRole('button', { name: /Overdue/ }).focus();
  await page.keyboard.press('Enter');
  await expect(page).not.toHaveURL(/measure=/);
  await expect.poll(() => new URLSearchParams(api.asked(WORK).at(-1)).has('measure')).toBe(false);
});

test('somebody who only asks for work gets a dashboard with short cuts and without figures', async ({ page }) => {
  await open(page, '/dashboard', server().on({ [DASHBOARD]: PORTAL_DASHBOARD }));
  await expect(page.getByRole('link', { name: 'New request' })).toBeVisible();
  await expect(page.getByRole('link', { name: /^Overdue/ })).toHaveCount(0);
  await expectAccessible(page);
});

test('on a phone the report is narrowed to a person and saved as a file with the keyboard only', async ({ page }) => {
  await page.setViewportSize(NARROW_SCREEN);
  const api = server().on({
    [EXPORT]: () => new Response('Number\r\n2026-00021\r\n', {
      headers: { 'Content-Type': 'text/csv; charset=utf-8', 'Content-Disposition': `attachment; filename=${FILE_NAME}` },
    }),
  });
  await open(page, '/reports/work-orders?measure=Open', api);
  await page.getByRole('table', { name: 'By person' }).getByRole('link', { name: CAN.name, exact: true }).focus();
  await page.keyboard.press('Enter');
  await page.getByRole('button', { name: 'Filters (2)' }).focus();
  await page.keyboard.press('Enter');
  await expect(page.getByRole('button', { name: new RegExp(`Person: ${CAN.name}`) })).toBeVisible();

  const download = page.waitForEvent('download');
  await page.getByRole('button', { name: 'Export as CSV' }).focus();
  await page.keyboard.press('Enter');
  const file = await download;
  expect(file.suggestedFilename()).toBe(FILE_NAME);
  expect(await readFile(await file.path(), 'utf8')).toContain(PUMP_CHECK.number);
  await expect(page.getByText(`The file ${FILE_NAME} was handed to the browser.`)).toBeVisible();
  expect(Object.fromEntries(new URLSearchParams(api.asked(EXPORT).at(-1)))).toEqual({
    measure: 'Open', assigneeId: CAN.id, format: 'Csv', language: 'en',
  });
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
});

test('a report that is too large for a file says what to do', async ({ page }) => {
  await page.setViewportSize(NARROW_SCREEN);
  await open(page, '/reports/work-orders', server().on({ [EXPORT]: () => problem(422, 'report.export_too_large') }));
  await page.getByRole('button', { name: 'Export as Excel file' }).click();
  await expect(page.getByText(/Choose a shorter period or more filters/)).toBeVisible();
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
});

test('on a phone the activity of a person is found with the keyboard only', async ({ page }) => {
  await page.setViewportSize(NARROW_SCREEN);
  const api = server();
  api.on({
    [PEOPLE]: () => {
      const search = new URLSearchParams(api.asked(PEOPLE).at(-1)).get('search') ?? '';
      const items = MEMBERS.filter(({ displayName }) => displayName.includes(search));
      return { items, total: items.length };
    },
  });
  await open(page, '/activity', api);
  await page.getByRole('button', { name: 'Filters', exact: true }).click();
  await page.getByRole('combobox', { name: /^Person/ }).focus();
  await searchFor(page, 'Bora');
  // The field first offers everybody. It takes no key for a choice until the answer to the typed name is there.
  await expect(page.getByRole('option')).toHaveText([BORA.displayName]);
  await page.keyboard.press('ArrowDown');
  await page.keyboard.press('Enter');
  await expect(page).toHaveURL(`/activity?person=${BORA.id}`);
  await expect.poll(() => new URLSearchParams(api.asked(ACTIVITIES).at(-1)).get('actorId')).toBe(BORA.id);
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
});
