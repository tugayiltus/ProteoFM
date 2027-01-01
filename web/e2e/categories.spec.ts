import { expect, test } from '@playwright/test';
import { CATEGORIES, DRIVE, POWER, PUMP } from '../test/categories';
import { NORTH } from '../test/people';
import { NARROW_SCREEN, expectAccessible, expectNoSidewaysScroll, open, server } from './app';

const FIELDS = `PUT /orgs/${NORTH.id}/asset-categories/${PUMP.id}/attributes`;
const sent = ({ id: _id, isActive: _isActive, ...attribute }: typeof POWER) => attribute;

test('a field is added with the keyboard only', async ({ page }) => {
  const api = server().on({ [FIELDS]: () => PUMP });
  await open(page, '/admin/categories', api);
  await expect(page.getByRole('row')).toHaveCount(CATEGORIES.length + 1);
  await page.getByRole('button', { name: 'Actions for Pumps' }).focus();
  await page.keyboard.press('Enter');
  // The menu takes the focus a moment after it opens. An arrow key before that is lost.
  await expect(page.getByRole('menuitem', { name: 'Edit' })).toBeFocused();
  await page.keyboard.press('ArrowDown');
  await expect(page.getByRole('menuitem', { name: 'Fields' })).toBeFocused();
  await page.keyboard.press('Enter');
  const dialog = page.getByRole('dialog', { name: 'Fields of Pumps' });
  await expect(dialog).toBeVisible();
  await expectAccessible(page);

  await dialog.getByRole('button', { name: 'Add a field' }).focus();
  await page.keyboard.press('Enter');
  await expect(dialog.getByRole('group', { name: 'Field 3' }).getByRole('textbox', { name: /Label/ })).toBeFocused();
  await page.keyboard.type('Serial plate');
  await dialog.getByRole('button', { name: 'Save' }).focus();
  await page.keyboard.press('Enter');
  await expect(dialog).toBeHidden();
  expect(api.sent(FIELDS)).toEqual([{
    version: PUMP.version,
    attributes: [sent(POWER), sent(DRIVE), {
      key: 'serial_plate', group: 'Physical', label: 'Serial plate', type: 'Text', unit: null, options: [], isRequired: false,
    }],
  }]);
});

test('the fields fit a phone, and the focus stays in the dialog after a removal', async ({ page }) => {
  await page.setViewportSize(NARROW_SCREEN);
  const api = server().on({ [FIELDS]: () => PUMP });
  await open(page, '/admin/categories', api);
  await page.getByRole('button', { name: 'Actions for Pumps' }).click();
  await page.getByRole('menuitem', { name: 'Fields' }).click();
  const dialog = page.getByRole('dialog', { name: 'Fields of Pumps' });
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
  await page.screenshot({ path: 'test-results/category-fields.png' });

  await dialog.getByRole('button', { name: 'Actions for Power' }).click();
  await page.getByRole('menuitem', { name: 'Remove' }).click();
  await expect(dialog.getByRole('button', { name: 'Add a field' })).toBeFocused();
  await page.keyboard.press('Escape');
  await page.getByRole('alertdialog').getByRole('button', { name: 'Keep editing' }).click();
  await expect(dialog).toBeVisible();
  await expect(dialog.getByRole('button', { name: 'Save' })).toBeInViewport();
  await dialog.getByRole('button', { name: 'Save' }).click();
  await expect(dialog).toBeHidden();
  expect(api.sent(FIELDS)).toEqual([{ version: PUMP.version, attributes: [sent(DRIVE)] }]);
});
