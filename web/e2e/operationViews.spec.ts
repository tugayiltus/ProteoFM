import { expect, test, type Page } from '@playwright/test';
import { SITE } from '../test/locations';
import { OPERATION_ROUTE } from '../test/operationViews';
import { PUMP_CHECK } from '../test/workOrders';
import { NARROW_SCREEN, expectAccessible, expectNoSidewaysScroll, open, searchFor, server } from './app';

const WIDE_SCREEN = { width: 1280, height: 800 };
const PRODUCTIVITY = `GET ${OPERATION_ROUTE}/OP01`;
const WORKS = `${PRODUCTIVITY}/work-orders`;
const EXPORT = `${PRODUCTIVITY}/export`;
const PERFORMANCE = `GET ${OPERATION_ROUTE}/OP03`;
const FILE_NAME = 'OP01-2027-01-05.csv';
const last = (api: ReturnType<typeof server>, route: string) => Object.fromEntries(new URLSearchParams(api.asked(route).at(-1)));

const expectUsable = async (page: Page) => {
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
};

for (const [size, viewport] of [['a wide screen', WIDE_SCREEN], ['a phone', NARROW_SCREEN]] as const) {
  test(`on ${size} a view is found, narrowed and compared, and a count leads to its works and back`, async ({ page }) => {
    await page.setViewportSize(viewport);
    const api = server().on({
      [EXPORT]: () => new Response('Site', { headers: { 'Content-Type': 'text/csv', 'Content-Disposition': `attachment; filename=${FILE_NAME}` } }),
    });
    await open(page, '/reports/operations', api);
    await page.getByRole('link', { name: 'Productivity', exact: true }).focus();
    await page.keyboard.press('Enter');
    await expect(page.getByRole('heading', { level: 1, name: 'Productivity' })).toBeVisible();

    await page.getByLabel(/^First day/).first().fill('2027-01-04');
    await page.keyboard.press('Enter');
    await expect.poll(() => last(api, PRODUCTIVITY)).toEqual({ from: '2027-01-04', page: '1', pageSize: '25' });
    await page.getByRole('textbox', { name: /^From time/ }).fill('8:00 AM');
    await page.keyboard.press('Tab');
    await expect.poll(() => last(api, PRODUCTIVITY)).toEqual({ from: '2027-01-04', fromTime: '08:00', page: '1', pageSize: '25' });
    await page.getByRole('button', { name: /^Site/ }).click();
    await searchFor(page, SITE.name);
    await expect(page.getByRole('option')).toHaveText([new RegExp(SITE.name)]);
    await page.keyboard.press('ArrowDown');
    await page.keyboard.press('Enter');
    // The chosen site takes the focus one frame later. Before that, it would take it back from the next field.
    await expect(page.getByRole('button', { name: new RegExp(`^Site.*${SITE.name}`) })).toBeFocused();
    const question = { from: '2027-01-04', fromTime: '08:00', facilityId: SITE.id };
    await expect.poll(() => last(api, PRODUCTIVITY)).toEqual({ ...question, page: '1', pageSize: '25' });

    await page.getByRole('combobox', { name: /^Figure/ }).click();
    await page.getByRole('option', { name: 'Works per hour', exact: true }).click();
    await expect(page.getByRole('img', { name: /^Works per hour by kind of work/ })).toBeVisible();
    await expect(page.getByRole('table', { name: 'Works per hour by kind of work' }).getByText('No time entered', { exact: true })).toBeVisible();
    await expectUsable(page);

    const download = page.waitForEvent('download');
    await page.getByRole('button', { name: 'Export as CSV' }).focus();
    await page.keyboard.press('Enter');
    expect((await download).suggestedFilename()).toBe(FILE_NAME);
    expect(last(api, EXPORT)).toEqual({ ...question, format: 'Csv', language: 'en' });

    await page.getByRole('table', { name: 'Productivity', exact: true }).getByRole('link', { name: 'Completed: 4' }).focus();
    await page.keyboard.press('Enter');
    await expect(page.getByText('4 works', { exact: true })).toBeVisible();
    expect(last(api, WORKS)).toEqual({ ...question, figure: 'Completed', row: 'main-inspection', page: '1', pageSize: '25' });
    await expect(page.getByRole('link', { name: PUMP_CHECK.title })).toHaveAttribute('href', `/work-orders/${PUMP_CHECK.id}`);
    await expectUsable(page);

    await page.getByRole('link', { name: 'Back to the report' }).focus();
    await page.keyboard.press('Enter');
    await expect(page).toHaveURL(/\/reports\/operations\/OP01\?from=2027-01-04&fromTime=08%3A00&site=[^&]+&measure=WorksPerHour$/);
    await expect(page.getByRole('table', { name: 'Works per hour by kind of work' })).toBeVisible();
  });

  test(`on ${size} the times of like work are explained and split by person only on request`, async ({ page }) => {
    await page.setViewportSize(viewport);
    const api = server();
    await open(page, '/reports/operations/OP03', api);
    const table = page.getByRole('table', { name: 'Performance', exact: true });
    await expect(table.getByText('40 minutes', { exact: true })).toBeVisible();
    await expect(page.getByRole('heading', { name: 'How to read the times' })).toBeVisible();
    await expect(table.getByRole('columnheader', { name: 'Person', exact: true })).toHaveCount(0);
    await expectUsable(page);

    const split = page.getByRole('switch', { name: /^Split by person/ });
    await expect(split).not.toBeChecked();
    await split.focus();
    await page.keyboard.press('Space');
    await expect.poll(() => last(api, PERFORMANCE)).toEqual({ byPerson: 'true', page: '1', pageSize: '25' });
    await expect(table.getByRole('columnheader', { name: 'Person', exact: true })).toHaveCount(1);
    await expect(table.getByText('Deniz Kaya', { exact: true })).toBeVisible();
    await expect(page).toHaveURL(/byPerson=true$/);
    await expectUsable(page);
  });
}
