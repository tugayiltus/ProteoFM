import { expect, test, type Page } from '@playwright/test';
import { NORTH } from '../test/people';
import { DRAFT_RULES, IN_STEPS, OWN_STEP, POWER_RULE, ROUTING, WATER_RULE } from '../test/requestRouting';
import { expectAccessible, expectNoSidewaysScroll, open, server } from './app';

const SAVE = `PUT ${ROUTING}`;
const PUBLISH = `POST ${ROUTING}/publish`;
const APPROVE = `POST /orgs/${NORTH.id}/work-orders/${IN_STEPS.id}/approval-steps/${OWN_STEP.id}/approve`;
const SMALLEST = { width: 320, height: 640 };

async function press(page: Page, name: string | RegExp) {
  await page.getByRole('button', { name }).focus();
  await page.keyboard.press('Enter');
}

test('rules are moved, changed and published with the keyboard only', async ({ page }) => {
  await page.setViewportSize(SMALLEST);
  const api = server();
  api.on({
    [SAVE]: (body) => ({ ...DRAFT_RULES, ...(body as object), version: 8 }),
    [PUBLISH]: () => ({ ...DRAFT_RULES, ...(api.sent(SAVE).at(-1) as object), publishedNumber: 3, version: 9 }),
  });
  await open(page, '/admin/request-routing', api);
  const rules = page.getByRole('list', { name: 'Rules in their order' });
  await rules.getByRole('button', { name: new RegExp(`^Reorder ${WATER_RULE.name}`) }).focus();
  await page.keyboard.press('Space');
  await page.keyboard.press('ArrowUp');
  await page.keyboard.press('Escape');
  await expect(rules.getByRole('listitem').first()).toContainText(WATER_RULE.name);

  await rules.getByRole('button', { name: new RegExp(`^${POWER_RULE.name}`) }).focus();
  await page.keyboard.press('Enter');
  await expect(page.getByRole('heading', { name: POWER_RULE.name })).toBeFocused();
  await page.getByRole('textbox', { name: /^Name of the rule/ }).focus();
  await page.keyboard.press('End');
  await page.keyboard.type(' at night');
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
  await page.screenshot({ path: 'test-results/routing-rule.png', fullPage: true });

  await press(page, 'Save');
  await expect(page.getByText('The rules are saved. They count once they are published.')).toBeVisible();
  expect(api.sent(SAVE)).toMatchObject([{ rules: [{ name: WATER_RULE.name, order: 1 }, { name: `${POWER_RULE.name} at night`, order: 2 }, {}] }]);
  await press(page, 'Publish the rules');
  await page.getByRole('alertdialog').getByRole('button', { name: 'Publish the rules' }).focus();
  await page.keyboard.press('Enter');
  await expect(page.getByText('Version 3 is published.')).toBeVisible();
  expect(api.sent(PUBLISH)).toEqual([{ version: 8 }]);
});

test('an approval step is decided on the smallest screen with the keyboard only', async ({ page }) => {
  await page.setViewportSize(SMALLEST);
  const api = server().on({
    [`GET /orgs/${NORTH.id}/approvals`]: () => ({ items: [IN_STEPS], total: 1 }),
    [APPROVE]: () => ({ id: IN_STEPS.id, version: 2 }),
  });
  await open(page, '/operations/approvals', api);
  await press(page, /^Decide on/);
  const dialog = page.getByRole('dialog', { name: IN_STEPS.title });
  await expect(dialog.getByRole('list', { name: 'Approval steps' }).getByRole('listitem')).toHaveCount(2);
  await dialog.getByRole('textbox', { name: /^Reason/ }).focus();
  await page.keyboard.type('Fits the budget');
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
  await page.screenshot({ path: 'test-results/approval-step.png', fullPage: true });
  await dialog.getByRole('button', { name: 'Approve' }).focus();
  await page.keyboard.press('Enter');
  await expect(dialog).toBeHidden();
  expect(api.sent(APPROVE)).toEqual([{ version: 1, reason: 'Fits the budget' }]);
});
