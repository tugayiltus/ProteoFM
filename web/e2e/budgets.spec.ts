import { expect, test, type Page } from '@playwright/test';
import { COMMITMENTS, onAnnualBudgets, YEAR_PLAN } from '../test/annualBudgets';
import { MANAGING_COSTS, onCosts } from '../test/costs';
import { administrator } from '../test/people';
import { expectAccessible, expectNoSidewaysScroll, NARROW_SCREEN, open, server } from './app';

const DESKTOP = { width: 1280, height: 800 };

const expectUsable = async (page: Page) => {
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
};
const press = async (page: Page, target: ReturnType<Page['getByRole']>) => {
  await target.focus();
  await page.keyboard.press('Enter');
};
const budgets = (permissions = MANAGING_COSTS) => onAnnualBudgets(onCosts(server())).on({ 'GET /me': administrator({ permissions }) });

for (const [size, screen] of [['a phone', NARROW_SCREEN], ['a wide screen', DESKTOP]] as const) {
  test(`the plan of a year leads from the list to its numbers and to an open order on ${size}`, async ({ page }) => {
    await page.setViewportSize(screen);
    await open(page, '/budgets', budgets());
    await press(page, page.getByRole('tab', { name: 'Annual plans' }));
    await expect(page.getByRole('table', { name: 'Annual plans' })).toBeVisible();
    await expectUsable(page);
    await press(page, page.getByRole('link', { name: '2027', exact: true }));

    await expect(page.getByRole('heading', { level: 1, name: 'Annual plan 2027, TRY' })).toBeVisible();
    await expect(page.getByText(/^TRY\s50,000\.00$/)).toBeVisible();
    await expect(page.getByRole('img', { name: /^By month/ })).toBeVisible();
    await expect(page.getByRole('table', { name: 'By month' })).toBeVisible();
    await expectUsable(page);

    await press(page, page.getByRole('tab', { name: 'Open commitments' }));
    await expect(page.getByRole('link', { name: 'PO-000007' }).first()).toHaveAttribute('href', `/purchasing/orders/${COMMITMENTS[0]?.orderId}`);
    await expectUsable(page);
    await expect(page).toHaveURL(new RegExp(`/budgets/annual/${YEAR_PLAN.id}\\?tab=commitments$`));
  });
}
