import { expect, test, type Page } from '@playwright/test';
import { COMMITMENTS, onAnnualBudgets, onScenario, SCENARIO, YEAR_PLAN } from '../test/annualBudgets';
import { MANAGING_COSTS, onCosts, PLANNING_COSTS } from '../test/costs';
import { ACTIVE_PLAN, onMaintenance, PLANS } from '../test/maintenance';
import { administrator } from '../test/people';
import { expectAccessible, expectNoSidewaysScroll, NARROW_SCREEN, open, searchFor, server } from './app';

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

  test(`two distances of a maintenance plan are compared over the same days on ${size}`, async ({ page }) => {
    await page.setViewportSize(screen);
    const api = onScenario(onMaintenance(budgets(PLANNING_COSTS)));
    await open(page, '/budgets/scenario?from=2027-02-01&to=2028-01-31', api);
    await expect(page.getByRole('heading', { level: 1, name: 'Maintenance scenario' })).toBeVisible();
    await expect(page.getByText('A scenario changes no plan')).toBeVisible();
    await expect(page.getByRole('table', { name: 'Maintenance of the period' })).toBeVisible();
    await expectUsable(page);

    await page.getByRole('combobox', { name: /^Maintenance plan/ }).focus();
    await searchFor(page, 'Check');
    await expect.poll(() => api.asked(`GET ${PLANS}`).at(-1)).toContain('search=Check');
    await page.getByRole('option', { name: /^Check the pump/ }).click();
    // The field gives the focus to the chosen entry one frame later.
    await expect(page.getByRole('button', { name: /^Maintenance plan.*Check the pump/ })).toBeFocused();
    const distance = page.getByRole('spinbutton', { name: 'Length of the interval' });
    await distance.fill('4');
    await distance.press('Tab');

    const both = page.getByRole('table', { name: 'Both distances' });
    await expect(both.getByRole('row', { name: /3 months/ })).toContainText('4,000.00');
    await expect(both.getByRole('row', { name: /4 months/ })).toContainText('3,000.00');
    await expect(page.getByText('1 work fewer', { exact: true })).toBeVisible();
    await expect(page.getByText(/^TRY\s1,000\.00 less$/)).toBeVisible();
    await expect(page).toHaveURL(new RegExp(`plan=${ACTIVE_PLAN.id}&every=4$`));
    expect(api.asked(`GET ${SCENARIO}`).at(-1)).toContain('from=2027-02-01&to=2028-01-31');
    await expectUsable(page);
  });
}
