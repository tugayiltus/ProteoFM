import { expect, test } from '@playwright/test';
import { BOOSTER, MOTOR } from '../test/assets';
import { NORTH } from '../test/people';
import { STANDING } from '../test/reliability';
import { expectAccessible, expectNoSidewaysScroll, open, server } from './app';

const PHONE = { width: 360, height: 740 };
const DOWNTIMES = `/orgs/${NORTH.id}/assets/${BOOSTER.id}/downtimes`;
const PAGE = `/assets/${BOOSTER.id}/downtime`;

test('on a phone a downtime is recorded with the keyboard, and the dialog is accessible', async ({ page }) => {
  await page.setViewportSize(PHONE);
  const api = server().on({ [`POST ${DOWNTIMES}`]: () => STANDING });
  await open(page, PAGE, api);
  await page.getByRole('button', { name: 'Record a downtime' }).focus();
  await page.keyboard.press('Enter');
  const dialog = page.getByRole('dialog', { name: 'Record a downtime' });
  await expect(dialog).toBeVisible();
  await expectAccessible(page);

  await dialog.getByRole('combobox', { name: /^Kind/ }).focus();
  await page.keyboard.press('Enter');
  await page.getByRole('option', { name: 'Planned downtime', exact: true }).click();
  await dialog.getByRole('textbox', { name: /^Reason/ }).fill('Service');
  await dialog.getByRole('button', { name: 'Save' }).focus();
  await page.keyboard.press('Enter');
  await expect(dialog).toBeHidden();
  expect(api.sent(`POST ${DOWNTIMES}`)).toEqual([expect.objectContaining({ isPlanned: true, endedAt: null, reason: 'Service' })]);
  await expectNoSidewaysScroll(page);
});

test('the chart has a table with the same times, and an asset without records says so', async ({ page }) => {
  await open(page, PAGE, server());
  await expect(page.getByRole('table', { name: 'Times of running and standing' }).getByText('Unplanned downtime')).toBeVisible();
  await page.goto(`/assets/${MOTOR.id}/downtime`);
  await expect(page.getByText(/^There is nothing to draw/)).toBeVisible();
  await expect(page.getByText('Unknown: the day of commissioning is missing.')).toBeVisible();
});
