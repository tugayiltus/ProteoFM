import { expect, test, type Page } from '@playwright/test';
import { LATE_ANSWER, onInterventions, PAUSED_ANSWER } from '../test/interventions';
import { SITE } from '../test/locations';
import { OPERATION_ROUTE } from '../test/operationViews';
import { NORTH } from '../test/people';
import { CAN, DRIP, ECE, PUMP_CHECK } from '../test/workOrders';
import { NARROW_SCREEN, expectAccessible, expectNoSidewaysScroll, open, searchFor, server } from './app';

const WIDE_SCREEN = { width: 1280, height: 800 };
const ORG = `/orgs/${NORTH.id}`;
const ONE = `${ORG}/work-orders/${PUMP_CHECK.id}`;
const [LATE, PAUSED] = [`GET ${OPERATION_ROUTE}/V04`, `GET ${OPERATION_ROUTE}/A13`];
const REASSIGN = `POST ${ORG}/service-calls/${PUMP_CHECK.id}/reassign`;
const RESUME = `POST ${ONE}/resume`;
const [LATE_WORK, PAUSED_WORK] = ['Late work and work without a person', 'Paused work'];
const VERSION = 9;
const PAGE_SIZE = 25;
const SHOWN = { ...PUMP_CHECK, version: VERSION };
const SAVED = `${PUMP_CHECK.number} is saved, and the list has been read again.`;
const last = (api: ReturnType<typeof server>, route: string) => Object.fromEntries(new URLSearchParams(api.asked(route).at(-1)));
const expectUsable = async (page: Page) => {
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
};
const title = (page: Page, name: string) => page.getByRole('heading', { level: 1, name, exact: true });

for (const [size, viewport] of [['a wide screen', WIDE_SCREEN], ['a phone', NARROW_SCREEN]] as const) {
  test(`on ${size} late work goes to somebody else from its row, and filter and page stay`, async ({ page }) => {
    await page.setViewportSize(viewport);
    let isTaken = false;
    const rows = LATE_ANSWER.rows.items.map((row) => (row.actions ? { ...row, actions: { ...row.actions, isCall: true } } : row));
    const api = onInterventions(server()).on({
      [LATE]: () => ({ ...LATE_ANSWER, rows: { items: isTaken ? rows.slice(1) : rows, total: PAGE_SIZE + rows.length } }),
      [`GET ${ONE}`]: () => SHOWN,
      [`GET ${ORG}/work-orders/assignees`]: (_body, _path, query) => {
        const items = [CAN, ECE].filter((person) => person.name.includes(query?.get('search') ?? ''));
        return { items, total: items.length };
      },
      [REASSIGN]: () => {
        isTaken = true;
        return SHOWN;
      },
    });
    await open(page, `/dashboard?site=${SITE.id}`, api);
    // The whole card takes the click, so it lies over its link.
    await expect(page.getByRole('link', { name: LATE_WORK, exact: true })).toHaveAttribute('href', new RegExp(`site=${SITE.id}`));
    await page.getByText(LATE_WORK, { exact: true }).click();
    await expect(title(page, LATE_WORK)).toBeVisible();
    await expect.poll(() => last(api, LATE)).toMatchObject({ facilityId: SITE.id, page: '1' });
    await page.getByRole('combobox', { name: /^Priority/ }).click();
    await page.getByRole('option', { name: 'High', exact: true }).click();
    await expect.poll(() => last(api, LATE)).toMatchObject({ facilityId: SITE.id, priority: 'High', page: '1' });
    await page.getByRole('button', { name: /next/i }).click();
    const question = { facilityId: SITE.id, priority: 'High', page: '2' };
    await expect.poll(() => last(api, LATE)).toMatchObject(question);
    await expectUsable(page);

    await page.getByRole('button', { name: `Actions for ${PUMP_CHECK.number}` }).click();
    await page.getByRole('menuitem', { name: 'Give to somebody else', exact: true }).click();
    const dialog = page.getByRole('dialog', { name: 'Give to somebody else' });
    await dialog.getByRole('combobox', { name: /^Person/ }).focus();
    await searchFor(page, 'Ece');
    await expect(page.getByRole('option')).toHaveText([new RegExp(ECE.name)]);
    await page.keyboard.press('ArrowDown');
    await page.keyboard.press('Enter');
    // The chosen person takes the focus one frame later. Before that, it would take it back from the next field.
    await expect(dialog.getByRole('button', { name: new RegExp(`^Person.*${ECE.name}`) })).toBeFocused();
    await dialog.getByRole('textbox', { name: /^Reason/ }).fill('Can is ill.');
    await expectUsable(page);
    await dialog.getByRole('button', { name: 'Give to somebody else' }).click();

    await expect(dialog).toBeHidden();
    await expect(page.getByText(SAVED, { exact: true })).toBeVisible();
    await expect(page.getByRole('link', { name: PUMP_CHECK.number, exact: true })).toBeHidden();
    await expect(page.getByRole('link', { name: DRIP.number, exact: true })).toBeVisible();
    expect(api.sent(REASSIGN)).toMatchObject([{ version: VERSION, assigneeId: ECE.id, reason: 'Can is ill.' }]);
    expect(last(api, LATE)).toMatchObject(question);
    expect(new URL(page.url()).searchParams.get('priority')).toBe('High');
    expect(new URL(page.url()).searchParams.get('page')).toBe('2');

    await page.getByRole('link', { name: 'Back to Dashboard', exact: true }).click();
    await expect(page).toHaveURL(new RegExp(`/dashboard\\?site=${SITE.id}$`));
  });

  test(`on ${size} paused work goes on from its row and leaves the list`, async ({ page }) => {
    await page.setViewportSize(viewport);
    let isPaused = true;
    const api = onInterventions(server()).on({
      [PAUSED]: () => ({ ...PAUSED_ANSWER, rows: isPaused ? PAUSED_ANSWER.rows : { items: [], total: 0 } }),
      [`GET ${ONE}`]: () => SHOWN,
      [RESUME]: () => {
        isPaused = false;
        return SHOWN;
      },
    });
    await open(page, '/reports/operations/A13', api);
    await expect(title(page, PAUSED_WORK)).toBeVisible();
    await expectUsable(page);
    const actions = page.getByRole('button', { name: `Actions for ${PUMP_CHECK.number}` });
    await actions.focus();
    // WebKit scrolls to the focus a moment later. A person presses the key when the button is in sight.
    await expect(actions).toBeInViewport();
    await page.keyboard.press('Enter');
    await page.getByRole('menuitem', { name: 'Continue the work', exact: true }).click();
    const dialog = page.getByRole('dialog', { name: 'Continue the work' });
    await expect(dialog).toBeVisible();
    await expectUsable(page);
    await dialog.getByRole('button', { name: 'Continue the work' }).click();

    await expect(dialog).toBeHidden();
    await expect(page.getByText(SAVED, { exact: true })).toBeVisible();
    await expect(page.getByRole('link', { name: PUMP_CHECK.number, exact: true })).toBeHidden();
    expect(api.sent(RESUME)).toHaveLength(1);
    await expect(title(page, PAUSED_WORK)).toBeFocused();
  });
}
