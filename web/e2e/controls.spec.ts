import { expect, test } from '@playwright/test';
import { BOOSTER } from '../test/assets';
import { BEYOND, CONTROLS, FAILED_CONTROL, PASSED_RECORD, VESSEL, YEARLY } from '../test/controls';
import { PUMP_CHECK } from '../test/workOrders';
import { NARROW_SCREEN, expectAccessible, expectNoSidewaysScroll, open, server } from './app';

test.beforeEach(async ({ page }) => {
  await page.setViewportSize(NARROW_SCREEN);
});

test('on a phone a control is found, recorded, and its certificate and measurement are read', async ({ page }) => {
  const record = `POST ${CONTROLS}/${YEARLY.id}/records`;
  const api = server().on({ [record]: () => PASSED_RECORD });
  await open(page, '/checks', api);
  await page.getByRole('link', { name: YEARLY.title }).click();
  await expect(page.getByRole('heading', { level: 1, name: YEARLY.title })).toBeVisible();

  await page.getByRole('button', { name: 'Record a control' }).click();
  const dialog = page.getByRole('dialog', { name: 'Record a control' });
  await dialog.getByLabel(/^Day of the control/).first().fill('2027-01-03');
  await dialog.getByLabel(/^Day of the control/).first().press('Enter');
  await dialog.getByRole('combobox', { name: /^Result/ }).click();
  await page.getByRole('option', { name: 'Passed' }).click();
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
  await dialog.getByRole('button', { name: 'Save' }).click();
  await expect(dialog).toBeHidden();
  expect(api.sent(record)).toEqual([{ version: YEARLY.version, performedOn: '2027-01-03', outcome: 'Passed', note: null }]);

  await page.getByRole('button', { name: 'More actions' }).click();
  await page.getByRole('menuitem', { name: 'All controls' }).click();
  await page.getByRole('button', { name: /^Filters/ }).click();
  await page.getByRole('combobox', { name: /^List/ }).click();
  await page.getByRole('option', { name: 'Certificates' }).click();
  await expect(page.getByRole('link', { name: VESSEL.name })).toBeVisible();
  await page.getByRole('combobox', { name: /^List/ }).click();
  await page.getByRole('option', { name: 'Measurements' }).click();
  await expect(page.getByRole('table').getByText('Outside the tolerance')).toBeVisible();
  await expect(page.getByRole('link', { name: 'Finding', exact: true })).toHaveAttribute('href', `/findings/${BEYOND.findingId}`);
});

test('on a phone the asset and the work show their controls', async ({ page }) => {
  await open(page, `/assets/${BOOSTER.id}?tab=compliance`, server());
  await expect(page.getByRole('tabpanel', { name: 'Compliance' }).getByRole('link', { name: YEARLY.title })).toBeVisible();
  await expectNoSidewaysScroll(page);

  await open(page, `/work-orders/${PUMP_CHECK.id}`, server());
  const controls = page.getByRole('list', { name: 'Last control of the work' });
  await expect(controls.getByRole('link', { name: FAILED_CONTROL.findings[0]?.title ?? '' })).toBeVisible();
  await expect(controls.getByText('Repeated control')).toBeVisible();
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
});
