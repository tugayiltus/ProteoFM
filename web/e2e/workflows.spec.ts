import { expect, test } from '@playwright/test';
import { SITE } from '../test/locations';
import { BORA } from '../test/members';
import { NORTH } from '../test/people';
import { DRIP } from '../test/workOrders';
import { READER, RULE_LIST, WATER_RULE } from '../test/workflows';
import { expectAccessible, expectNoSidewaysScroll, open, server } from './app';

const PAGE = '/admin/workflows';

test('on a screen of 320 px a rule is tried and published with the keyboard only', async ({ page }) => {
  await page.setViewportSize({ width: 320, height: 740 });
  const publish = `POST ${RULE_LIST}/${WATER_RULE.id}/publish`;
  const api = server().on({ [publish]: () => WATER_RULE });
  await open(page, `${PAGE}/${WATER_RULE.id}`, api);
  await page.getByRole('button', { name: 'Try the draft' }).focus();
  await page.keyboard.press('Enter');
  const trial = page.getByRole('table', { name: 'Result of the trial' });
  await expect(trial.getByRole('link', { name: new RegExp(DRIP.title) })).toBeVisible();
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);

  await page.getByRole('button', { name: 'Publish the draft' }).focus();
  await page.keyboard.press('Enter');
  const question = page.getByRole('alertdialog');
  await expect(question).toBeVisible();
  await expectAccessible(page);
  await question.getByRole('button', { name: 'Publish the draft' }).focus();
  await page.keyboard.press('Enter');
  await expect(question).toBeHidden();
  expect(api.sent(publish)).toEqual([{ version: WATER_RULE.version }]);
});

test('the form of a rule is accessible and fits a narrow screen', async ({ page }) => {
  await page.setViewportSize({ width: 320, height: 740 });
  await open(page, PAGE, server());
  await page.getByRole('button', { name: 'Add rule' }).click();
  const dialog = page.getByRole('dialog', { name: 'Add rule' });
  await expect(dialog).toBeVisible();
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
  await dialog.getByRole('button', { name: 'Cancel' }).click();
  await expect(dialog).toBeHidden();
});

test('an own role is given for the whole organization with the keyboard only', async ({ page }) => {
  await page.setViewportSize({ width: 320, height: 740 });
  const save = `PUT /orgs/${NORTH.id}/members/${BORA.id}/role-profiles`;
  const api = server().on({ [save]: () => BORA });
  await open(page, '/admin/roles', api);
  await page.getByRole('button', { name: `Own roles of ${BORA.displayName}` }).focus();
  await page.keyboard.press('Enter');
  const dialog = page.getByRole('dialog', { name: `Own roles of ${BORA.displayName}` });
  await expect(dialog.getByRole('group', { name: READER.name })).toContainText(SITE.name);
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
  await dialog.getByRole('checkbox', { name: 'Whole organization' }).focus();
  await page.keyboard.press('Space');
  await dialog.getByRole('button', { name: 'Save' }).focus();
  await page.keyboard.press('Enter');
  await expect(dialog).toBeHidden();
  expect(api.sent(save)).toEqual([{ version: BORA.version, grants: [{ profileId: READER.id, facilityId: null }] }]);
});

test('names of a state are changed on a narrow screen', async ({ page }) => {
  await page.setViewportSize({ width: 320, height: 740 });
  const save = `PUT /orgs/${NORTH.id}/status-names/Open`;
  const api = server().on({ [save]: () => ({ status: 'Open', names: { en: 'To plan' } }) });
  await open(page, `${PAGE}?tab=states`, api);
  await page.getByRole('button', { name: 'Change names of Open' }).click();
  const dialog = page.getByRole('dialog', { name: 'Names of the state Open' });
  await dialog.getByRole('textbox', { name: 'English' }).fill('To plan');
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
  await dialog.getByRole('button', { name: 'Save' }).click();
  await expect(dialog).toBeHidden();
  expect(api.sent(save)).toEqual([{ names: { en: 'To plan' } }]);
});
