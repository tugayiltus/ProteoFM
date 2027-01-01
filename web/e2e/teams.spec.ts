import { expect, test } from '@playwright/test';
import { BORA, CEM } from '../test/members';
import { NORTH } from '../test/people';
import { ELECTRIC, NIGHT, OPERATIONS } from '../test/teams';
import { NARROW_SCREEN, expectAccessible, expectNoSidewaysScroll, open, server } from './app';

const DEPARTMENT = `PUT /orgs/${NORTH.id}/departments/${ELECTRIC.id}`;
const LEADER = `PUT /orgs/${NORTH.id}/teams/${NIGHT.id}/leader`;
const MEMBERS = `PUT /orgs/${NORTH.id}/teams/${NIGHT.id}/members`;

test('a department is changed with the keyboard only', async ({ page }) => {
  const api = server().on({ [DEPARTMENT]: () => ELECTRIC });
  await open(page, '/admin/departments', api);
  const menu = page.getByRole('button', { name: 'Actions for Electric' });
  await menu.focus();
  await page.keyboard.press('Enter');
  await expect(page.getByRole('menuitem', { name: 'Edit' })).toBeFocused();
  await page.keyboard.press('Enter');
  const dialog = page.getByRole('dialog', { name: 'Edit Electric' });
  await expect(dialog).toBeVisible();
  await expectAccessible(page);

  await dialog.getByRole('textbox', { name: /Name/ }).focus();
  await page.keyboard.press('End');
  await page.keyboard.type(' 2');
  await page.keyboard.press('Enter');
  await expect(dialog).toBeHidden();
  expect(api.sent(DEPARTMENT)).toEqual([{ version: ELECTRIC.version, name: 'Electric 2', code: 'EL', parentId: OPERATIONS.id, managerId: null }]);
  await expect(menu).toBeFocused();
});

test('the member dialog of a team fits a phone, and Escape does not lose a choice', async ({ page }) => {
  await page.setViewportSize(NARROW_SCREEN);
  const api = server().on({ [MEMBERS]: () => NIGHT });
  await open(page, '/admin/teams', api);
  await page.getByRole('button', { name: 'Actions for Night shift' }).click();
  await page.getByRole('menuitem', { name: 'Members' }).click();
  const dialog = page.getByRole('dialog', { name: 'Members of Night shift' });
  await expect(dialog.getByRole('button', { name: 'Add Ada Yılmaz' })).toBeVisible();
  await expectAccessible(page);
  await dialog.getByRole('list', { name: 'Members' }).getByRole('button', { name: `Remove ${BORA.displayName}` }).click();
  await expect(dialog.getByRole('searchbox', { name: 'Search for a person' })).toBeFocused();
  await page.keyboard.press('Escape');
  await page.getByRole('alertdialog').getByRole('button', { name: 'Keep editing' }).click();
  await expect(dialog).toBeVisible();
  await expectNoSidewaysScroll(page);
  await expect(dialog.getByRole('button', { name: 'Save' })).toBeInViewport();
  await page.screenshot({ path: 'test-results/team-members.png' });
  await dialog.getByRole('button', { name: 'Save' }).click();
  await expect(dialog).toBeHidden();
  expect(api.sent(MEMBERS)).toEqual([{ version: NIGHT.version, memberIds: [CEM.id] }]);
});

test('the leader of a team is taken away', async ({ page }) => {
  const api = server().on({ [LEADER]: () => NIGHT });
  await open(page, '/admin/teams', api);
  await page.screenshot({ path: 'test-results/teams.png' });
  await page.getByRole('button', { name: 'Actions for Night shift' }).click();
  await page.getByRole('menuitem', { name: 'Choose the leader' }).click();
  const dialog = page.getByRole('dialog', { name: 'Leader of Night shift' });
  await dialog.getByRole('combobox', { name: 'Leader' }).click();
  await page.getByRole('option', { name: 'No leader' }).click();
  await expectAccessible(page);
  await dialog.getByRole('button', { name: 'Save' }).click();
  await expect(dialog).toBeHidden();
  expect(api.sent(LEADER)).toEqual([{ version: NIGHT.version, leaderId: null }]);
});
