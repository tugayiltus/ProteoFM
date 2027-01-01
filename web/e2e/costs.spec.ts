import { expect, test, type Page } from '@playwright/test';
import { DEPRECIATION, HALF_ACCEPTED, onAssetLife, TRANSFERS } from '../test/assetLife';
import { BOOSTER } from '../test/assets';
import {
  BUDGETS, COST_SUMMARY, COSTS, CRANE, ELECTRIC_BUDGET, MANAGING_COSTS, onCosts, READING_COSTS, SUMMARY_WITHOUT_LABOUR,
} from '../test/costs';
import { problem } from '../test/fakeApi';
import { administrator } from '../test/people';
import { expectAccessible, expectNoSidewaysScroll, open, server } from './app';

/** The narrowest screen that every page must fit. */
const NARROW = { width: 320, height: 640 };

const expectUsable = async (page: Page) => {
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
};
const press = async (page: Page, target: ReturnType<Page['getByRole']>) => {
  await target.focus();
  await page.keyboard.press('Enter');
};
const costs = (permissions = MANAGING_COSTS) => onCosts(server()).on({ 'GET /me': administrator({ permissions }) });

test.beforeEach(async ({ page }) => {
  await page.setViewportSize(NARROW);
});

test('a wrong cost is taken back on a phone with the keyboard only', async ({ page }) => {
  const route = `POST ${COSTS}/${CRANE.id}/reverse`;
  const api = costs().on({ [route]: () => CRANE });
  await open(page, '/costs', api);
  await expectUsable(page);
  await press(page, page.getByRole('button', { name: /^Take back TRY\s250\.00$/ }));
  const dialog = page.getByRole('dialog');
  await dialog.getByRole('textbox', { name: /^Reason/ }).fill('Paid twice');
  await expectUsable(page);
  await press(page, dialog.getByRole('button', { name: 'Take back a cost' }));
  await expect(dialog).toBeHidden();
  expect(api.sent(route)).toEqual([{ reason: 'Paid twice' }]);
});

test('whoever may not read the rates is told on a phone that labour is left out', async ({ page }) => {
  await open(page, '/costs', costs(READING_COSTS).on({ [`GET ${COST_SUMMARY}`]: () => SUMMARY_WITHOUT_LABOUR }));
  await expect(page.getByText('Labour is left out', { exact: true })).toBeVisible();
  await expect(page.getByRole('columnheader', { name: 'Sum without all labour' })).toBeVisible();
  await expectUsable(page);
});

test('a budget gets a new plan on a phone with the keyboard only', async ({ page }) => {
  const route = `PUT ${BUDGETS}/${ELECTRIC_BUDGET.id}`;
  const api = costs().on({ [route]: () => ELECTRIC_BUDGET });
  await open(page, '/budgets', api);
  await expect(page.getByText('More than planned', { exact: true })).toBeVisible();
  await expectUsable(page);
  await press(page, page.getByRole('button', { name: `Change the plan of ${ELECTRIC_BUDGET.departmentName}` }));
  const dialog = page.getByRole('dialog');
  await dialog.getByRole('spinbutton', { name: /^Planned/ }).fill('1500');
  await dialog.getByRole('textbox', { name: /^Reason/ }).fill('The crane was dear');
  await expectUsable(page);
  await press(page, dialog.getByRole('button', { name: 'Save' }));
  await expect(dialog).toBeHidden();
  expect(api.sent(route)).toEqual([{ amount: 1500, reason: 'The crane was dear', version: ELECTRIC_BUDGET.version }]);
});

test('the loss of value is calculated on a phone and says that it is no accounting', async ({ page }) => {
  const api = onAssetLife(costs());
  await open(page, `/assets/${BOOSTER.id}?tab=life`, api);
  await expect(page.getByText('A calculation for planning, not accounting')).toBeVisible();
  await page.getByRole('spinbutton', { name: /^Price of the asset/ }).fill('12000');
  await page.getByRole('button', { name: /^Currency/ }).click();
  await page.getByRole('option', { name: 'EUR · Euro' }).click();
  await page.getByRole('spinbutton', { name: /^Planned use in months/ }).fill('48');
  await press(page, page.getByRole('button', { name: 'Calculate' }));
  await expect(page.getByRole('table', { name: 'Calculated loss of value' })).toBeVisible();
  await expectUsable(page);
  expect(api.calls.filter(({ route }) => route === `GET ${DEPRECIATION}`)).toHaveLength(1);
});

test('a move is accepted on a phone with the keyboard only, after a decision about the serial number', async ({ page }) => {
  const route = `POST ${TRANSFERS}/${HALF_ACCEPTED.id}/accept`;
  let hasClash = true;
  const api = onAssetLife(costs()).on({
    [`GET ${TRANSFERS}`]: () => ({ items: [HALF_ACCEPTED], total: 1 }),
    [route]: () => (hasClash ? problem(409, 'asset_transfer.serial_clash') : HALF_ACCEPTED),
  });
  await open(page, '/assets/transfers', api);
  await expectUsable(page);
  await press(page, page.getByRole('button', { name: `Accept for ${HALF_ACCEPTED.toFacilityName}: ${BOOSTER.name}` }));
  const dialog = page.getByRole('dialog');
  await expect(dialog.getByText(`What stays at ${HALF_ACCEPTED.fromFacilityName}`)).toBeVisible();
  await press(page, dialog.getByRole('button', { name: 'Accept the move' }));
  await press(page, dialog.getByRole('combobox', { name: /^Serial number/ }));
  await page.getByRole('option', { name: 'Leave it empty' }).click();
  await expectUsable(page);
  hasClash = false;
  await press(page, dialog.getByRole('button', { name: 'Accept the move' }));
  await expect(dialog).toBeHidden();
  expect(api.sent(route).at(-1)).toEqual({ facilityId: HALF_ACCEPTED.toFacilityId, version: 2, serialChoice: 'Clear' });
});
