import { expect, test, type Page } from '@playwright/test';
import { CONNECTIONS, PURCHASING, PURCHASING_LINK, SHOWN_ONCE } from '../test/integrations';
import { SITE } from '../test/locations';
import { NARROW_SCREEN, expectAccessible, expectNoSidewaysScroll, open, server } from './app';

const DESKTOP = { width: 1280, height: 800 };
const SCREENS = [['a phone', NARROW_SCREEN], ['a wide screen', DESKTOP]] as const;

const expectUsable = async (page: Page) => {
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
};

for (const [size, screen] of SCREENS) {
  test(`on ${size} a system is connected, its key is shown once, and its records are fetched and compared`, async ({ page }) => {
    await page.setViewportSize(screen);
    const api = server();
    await open(page, '/integrations', api);
    await expect(page.getByRole('link', { name: PURCHASING_LINK.name, exact: true })).toBeVisible();
    await page.getByRole('button', { name: 'New connection' }).click();
    const dialog = page.getByRole('dialog', { name: 'New connection' });
    await dialog.getByRole('textbox', { name: /^Name/ }).fill('Purchasing of the west');
    await dialog.getByRole('textbox', { name: /^System/ }).fill('west-erp');
    await dialog.getByRole('checkbox', { name: 'Send orders' }).check();
    await dialog.getByRole('button', { name: /^Sites/ }).click();
    await page.getByRole('option', { name: SITE.name }).click();
    // The list of sites stays open for more choices.
    await page.keyboard.press('Escape');
    await expect(page.getByRole('option', { name: SITE.name })).toBeHidden();
    await expectUsable(page);
    await dialog.getByRole('button', { name: 'Open the connection' }).click();

    const shown = page.getByRole('dialog', { name: 'Key of the connection' });
    await expect(shown.getByRole('textbox', { name: 'Key' })).toHaveValue(SHOWN_ONCE);
    await expectUsable(page);
    await page.keyboard.press('Escape');
    await expect(shown).toBeVisible();
    await shown.getByRole('button', { name: 'I have stored it' }).click();
    await expect(shown).toBeHidden();
    expect(api.sent(`POST ${CONNECTIONS}`)).toEqual([
      { name: 'Purchasing of the west', sourceSystem: 'west-erp', scopes: ['SendOrders'], facilityIds: [SITE.id], validDays: 180 },
    ]);
    const kept = await page.evaluate(() => JSON.stringify([{ ...localStorage }, { ...sessionStorage }, window.history.state, window.location.href]));
    expect(kept).not.toContain(SHOWN_ONCE);

    await page.getByRole('link', { name: PURCHASING_LINK.name, exact: true }).click();
    await expect(page.getByRole('heading', { level: 1, name: PURCHASING_LINK.name })).toBeVisible();
    await page.getByRole('button', { name: 'Send a test message' }).click();
    await expect(page.getByText(/The test message is in the queue/).first()).toBeVisible();
    await page.getByRole('button', { name: 'Fetch now' }).click();
    await expect(page.getByText('1,240', { exact: true })).toBeVisible();
    await page.getByRole('button', { name: 'Compare', exact: true }).click();
    await expect(page.getByRole('table', { name: 'Differences' }).getByText('It never came here', { exact: true })).toBeVisible();
    await expectUsable(page);

    await page.getByRole('button', { name: 'Replace the key' }).click();
    const question = page.getByRole('dialog', { name: 'Replace the key' });
    await expect(question.getByText(/The old key stops at once/)).toBeVisible();
    await expectUsable(page);
    await question.getByRole('button', { name: 'Replace the key' }).click();
    await expect(shown.getByRole('textbox', { name: 'Key' })).toHaveValue(SHOWN_ONCE);
    await shown.getByRole('button', { name: 'I have stored it' }).click();
    await expect(shown).toBeHidden();
    expect(api.sent(`POST ${PURCHASING}/key`)).toEqual([{ version: PURCHASING_LINK.version, validDays: 180 }]);
  });
}
