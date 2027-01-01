import { expect, test, type Page } from '@playwright/test';
import { CLOSED_OFF, CORRECTED, FINDINGS, LEAKING, UNSIGNED } from '../test/findings';
import { NORTH } from '../test/people';
import { NIGHT } from '../test/teams';
import { CLEANING } from '../test/workCatalog';
import { PUMP_CHECK } from '../test/workOrders';
import { NARROW_SCREEN, expectAccessible, expectNoSidewaysScroll, open, server } from './app';

const expectUsable = async (page: Page) => {
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
};

const press = async (page: Page, button: ReturnType<Page['getByRole']>) => {
  await button.focus();
  await page.keyboard.press('Enter');
};

test.beforeEach(async ({ page }) => {
  await page.setViewportSize(NARROW_SCREEN);
});

test('on a phone the queue of missing signatures is opened', async ({ page }) => {
  await open(page, '/findings', server());
  await expect(page.getByRole('link', { name: LEAKING.item.title })).toBeVisible();
  await page.getByRole('button', { name: /^Filters/ }).click();
  await page.getByRole('combobox', { name: 'Queue' }).click();
  await page.getByRole('option', { name: 'Signature missing' }).click();
  await expect(page.getByRole('table', { name: 'Signature missing' })).toContainText(UNSIGNED.procedure.title);
  await expectUsable(page);
});

test('on a phone a correction is refused with the keyboard only', async ({ page }) => {
  const verify = `POST ${FINDINGS}/${CORRECTED.id}/verify`;
  const api = server().on({ [verify]: () => CORRECTED });
  await open(page, `/findings/${CORRECTED.id}`, api);
  await expectUsable(page);
  const opener = page.getByRole('button', { name: 'Verify the correction' });
  await press(page, opener);
  const dialog = page.getByRole('dialog', { name: 'Verify the correction' });
  await dialog.getByRole('radio', { name: 'Not enough' }).press('Space');
  await dialog.getByRole('textbox', { name: /^Reason/ }).fill('It still moves.');
  await expectUsable(page);
  await press(page, dialog.getByRole('button', { name: 'Save the decision' }));
  await expect(dialog).toBeHidden();
  expect(api.sent(verify)).toEqual([{ version: CORRECTED.version, passed: false, reason: 'It still moves.' }]);
  await expect(opener).toBeFocused();
});

test('on a phone work for another team is opened', async ({ page }) => {
  const one = `/orgs/${NORTH.id}/work-orders/${PUMP_CHECK.id}`;
  const add = `POST ${one}/dependents`;
  const api = server().on({ [add]: () => ({}) });
  await open(page, `/work-orders/${PUMP_CHECK.id}`, api);
  await expect(page.getByRole('list', { name: 'Work of other teams' })).toContainText('The shaft is bent.');
  await expect(page.getByRole('list', { name: 'Work of other teams' })).toContainText(CLOSED_OFF.number);
  const opener = page.getByRole('button', { name: 'Open work for another team' });
  await press(page, opener);
  const dialog = page.getByRole('dialog', { name: 'Open work for another team' });
  await dialog.getByRole('textbox', { name: /^Subject/ }).fill('Change the shaft');
  await dialog.getByRole('combobox', { name: /^Work type/ }).click();
  await page.getByRole('option', { name: CLEANING.name ?? '' }).click();
  await dialog.getByRole('combobox', { name: /^Team/ }).click();
  await page.getByRole('option', { name: NIGHT.name }).click();
  await dialog.getByRole('textbox', { name: /^Diagnosis/ }).fill('The shaft is bent.');
  await dialog.getByRole('textbox', { name: /^Reason/ }).fill('The motor cannot turn.');
  await expectUsable(page);
  await press(page, dialog.getByRole('button', { name: 'Open work for another team' }));
  await expect(dialog).toBeHidden();
  expect(api.sent(add)).toEqual([expect.objectContaining({
    title: 'Change the shaft', assignment: { assigneeId: null, teamId: NIGHT.id, departmentId: null }, isRequired: true,
  })]);
  await expect(opener).toBeFocused();
});
