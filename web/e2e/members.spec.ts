import { expect, test, type Page } from '@playwright/test';
import { OTHER_SITE, SITE } from '../test/locations';
import { BORA, LIMITED_MEMBERS } from '../test/members';
import { NORTH } from '../test/people';
import { CLEANING, INSPECTION, NO_LONGER_USED, WORK_TYPES } from '../test/workCatalog';
import { NARROW_SCREEN, expectAccessible, expectNoSidewaysScroll, open, server } from './app';

const ROLES = `PUT /orgs/${NORTH.id}/members/${BORA.id}/roles`;
const row = (page: Page) => page.getByRole('row', { name: new RegExp(BORA.displayName) });

test('a role is given for a further site with the keyboard only', async ({ page }) => {
  const api = server().on({ [ROLES]: () => BORA });
  await open(page, '/admin/roles', api);
  await row(page).getByRole('button', { name: 'Change roles: Bora Kaya' }).focus();
  await page.keyboard.press('Enter');
  const dialog = page.getByRole('dialog', { name: `Roles of ${BORA.displayName}` });
  await expect(dialog).toBeVisible();
  await expectAccessible(page);

  await dialog.getByRole('combobox', { name: 'Planner' }).focus();
  await page.keyboard.press('Enter');
  await page.keyboard.press('ArrowDown');
  await page.keyboard.press('Enter');
  await page.keyboard.press('Escape');
  await expect(dialog).toBeVisible();
  await dialog.getByRole('button', { name: 'Save' }).focus();
  await page.keyboard.press('Enter');
  await expect(dialog).toBeHidden();
  const planner = [{ role: 'Planner', facilityId: SITE.id }, { role: 'Planner', facilityId: OTHER_SITE.id }];
  expect(api.sent(ROLES)).toEqual([{ version: BORA.version, grants: [...planner, { role: 'Technician', facilityId: OTHER_SITE.id }] }]);
  await expect(row(page).getByRole('button', { name: 'Change roles: Bora Kaya' })).toBeFocused();
});

test('the dialog fits a phone, and Escape does not lose a choice', async ({ page }) => {
  await page.setViewportSize(NARROW_SCREEN);
  await open(page, '/admin/roles', server());
  await row(page).getByRole('button', { name: 'Change roles: Bora Kaya' }).click();
  const dialog = page.getByRole('dialog');
  await dialog.getByRole('checkbox', { name: /Organization administrator/ }).check();
  await page.keyboard.press('Escape');
  await page.getByRole('alertdialog', { name: 'Close without saving?' }).getByRole('button', { name: 'Keep editing' }).click();
  await expect(dialog.getByRole('checkbox', { name: /Organization administrator/ })).toBeChecked();
  await expectNoSidewaysScroll(page);
  await expect(dialog.getByRole('button', { name: 'Save' })).toBeInViewport();
  await page.screenshot({ path: process.env.SHOT ?? 'test-results/roles.png' });
  await dialog.getByRole('button', { name: 'Cancel' }).click();
  await page.getByRole('alertdialog', { name: 'Close without saving?' }).getByRole('button', { name: 'Close without saving' }).click();
  await expect(dialog).toBeHidden();
});

test('on a screen of 320 px a person is limited to kinds of work with the keyboard only', async ({ page }) => {
  await page.setViewportSize(NARROW_SCREEN);
  const [, limited] = LIMITED_MEMBERS;
  const save = `PUT /orgs/${NORTH.id}/work-type-grants/${limited.id}`;
  const types = [...WORK_TYPES, NO_LONGER_USED];
  // The dialog reads all pages, so the total has to be the true one: otherwise each kind comes back once for each page.
  const api = server().on({ [`GET /orgs/${NORTH.id}/work-types`]: () => ({ items: types, total: types.length }), [save]: () => limited });
  await open(page, '/admin/permissions', api);
  // The button waits until the kinds of work are read.
  const change = page.getByRole('button', { name: `Change limit for ${limited.displayName}` });
  await expect(change).toBeEnabled();
  await change.focus();
  await page.keyboard.press('Enter');
  const dialog = page.getByRole('dialog');
  await dialog.getByRole('checkbox', { name: 'Cleaning', exact: true }).focus();
  await page.keyboard.press('Space');
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
  await dialog.getByRole('button', { name: 'Save' }).focus();
  await page.keyboard.press('Enter');
  await expect(dialog).toBeHidden();
  expect(api.sent(save)).toEqual([{ version: limited.version, workTypeIds: [INSPECTION.id, NO_LONGER_USED.id, CLEANING.id] }]);
});
