import { expect, test, type Page } from '@playwright/test';
import { ACCEPTED_LINE, COSTS, CRANE, FILTER, LABOUR, LEDGER, LEDGER_LINES, LEDGER_LINK, MANAGING_COSTS, onCosts, REFUSED_LINE } from '../test/costs';
import { administrator } from '../test/people';
import { PUMP_CHECK } from '../test/workOrders';
import { NARROW_SCREEN, expectAccessible, expectNoSidewaysScroll, open, server } from './app';

const DESKTOP = { width: 1280, height: 800 };
const SCREENS = [['a phone', NARROW_SCREEN], ['a wide screen', DESKTOP]] as const;

const expectUsable = async (page: Page) => {
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
};
const press = async (page: Page, target: ReturnType<Page['getByRole']>) => {
  await target.focus();
  await page.keyboard.press('Enter');
};

for (const [size, screen] of SCREENS) {
  test(`on ${size} the costs of a work go to the ledger, and only the refused line is sent again`, async ({ page }) => {
    await page.setViewportSize(screen);
    const send = `POST ${LEDGER}`;
    const repeat = `${send}/${REFUSED_LINE.id}/repeat`;
    let refused = REFUSED_LINE;
    const api = onCosts(server()).on({
      'GET /me': administrator({ permissions: MANAGING_COSTS }),
      [`GET ${COSTS}`]: () => ({ items: [LABOUR, FILTER, CRANE], total: 3, isWithoutLabour: false }),
      [`GET ${LEDGER}`]: () => ({ items: LEDGER_LINES.map((line) => (line.id === refused.id ? refused : line)), total: LEDGER_LINES.length }),
      [send]: () => ({ items: LEDGER_LINES, added: 3, otherCosts: 1, isWithoutLabour: false }),
      [repeat]: () => (refused = { ...REFUSED_LINE, state: 'Waiting', problem: null, version: REFUSED_LINE.version + 1 }),
    });
    await open(page, `/work-orders/${PUMP_CHECK.id}`, api);
    await press(page, page.getByRole('button', { name: 'Send costs to a ledger' }));
    const dialog = page.getByRole('dialog', { name: /^Send costs to a ledger/ });
    await expect(dialog.getByRole('button', { name: 'Send costs' })).toBeVisible();
    await expectUsable(page);
    await press(page, dialog.getByRole('button', { name: 'Send costs' }));
    await expect(dialog.getByText('3 new lines are on their way to the ledger.', { exact: true })).toBeVisible();
    await expect(dialog.getByText(/^1 other cost stays here/)).toBeVisible();
    await expectUsable(page);
    expect(api.sent(send)).toEqual([{ connectorId: LEDGER_LINK.id, workOrderNumber: PUMP_CHECK.number }]);

    await press(page, dialog.getByRole('link', { name: 'Ledger lines of this work' }));
    await expect(page.getByRole('heading', { level: 1, name: 'Ledger lines' })).toBeVisible();
    await expect(page.getByText(`Acceptance number: ${ACCEPTED_LINE.acceptanceNumber}`, { exact: true })).toBeVisible();
    await expect(page.getByText(/^The period of this day is closed in the ledger/)).toBeVisible();
    await expectUsable(page);
    await press(page, page.getByRole('button', { name: /^Send TRY\s600\.00 of .* again$/ }));
    await expect(page.getByText('The line is on its way again. The other lines stay as they are.', { exact: true })).toBeVisible();
    await expect(page.getByRole('button', { name: /^Send TRY\s600\.00 of .* again$/ })).toHaveCount(0);
    await expect(page.getByRole('heading', { level: 1, name: 'Ledger lines' })).toBeFocused();
    await expectUsable(page);
    expect(api.sent(repeat)).toEqual([{ version: REFUSED_LINE.version }]);
    expect(api.sent(send)).toHaveLength(1);
  });
}
