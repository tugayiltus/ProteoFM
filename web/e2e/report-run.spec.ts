import { expect, test } from '@playwright/test';
import { problem } from '../test/fakeApi';
import { MY_RUN, RUNS } from '../test/reportSchedules';
import { NARROW_SCREEN, expectAccessible, expectNoSidewaysScroll, open, server } from './app';

const FILE = `GET ${RUNS}/${MY_RUN.id}/file`;
const FILE_NAME = 'R02-2027-01-04.pdf';

test('on a phone the keyboard leads from a delivery to its file, and an old link says so', async ({ page }) => {
  await page.setViewportSize(NARROW_SCREEN);
  let isExpired = false;
  const api = server().on({
    [FILE]: () => (isExpired
      ? problem(409, 'report_run.expired')
      : new Response('%PDF-1.7', { headers: { 'Content-Type': 'application/pdf', 'Content-Disposition': `attachment; filename=${FILE_NAME}` } })),
  });
  await open(page, '/reports/schedules?tab=deliveries', api);
  await page.getByRole('link', { name: MY_RUN.name, exact: true }).focus();
  await page.keyboard.press('Enter');
  await expect(page.getByRole('heading', { level: 1, name: 'Planned report', exact: true })).toBeVisible();
  const button = page.getByRole('button', { name: 'Download report' });
  await expect(button).toBeVisible();
  expect(api.asked(FILE)).toEqual([]);

  const download = page.waitForEvent('download');
  await button.focus();
  await page.keyboard.press('Enter');
  expect((await download).suggestedFilename()).toBe(FILE_NAME);
  await expect(page.getByText(`The file ${FILE_NAME} was handed to the browser.`)).toBeVisible();
  expect(api.asked(FILE)).toEqual(['language=en']);

  isExpired = true;
  await button.press('Enter');
  await expect(page.getByRole('alert').filter({ hasText: 'This link does not work any more.' })).toBeVisible();
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
});
