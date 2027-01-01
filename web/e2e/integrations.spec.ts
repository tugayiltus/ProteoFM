import { expect, test, type Page } from '@playwright/test';
import { problem } from '../test/fakeApi';
import { CONNECTIONS, OPEN_REVIEW, PURCHASING, PURCHASING_LINK, REVIEWS, SHOWN_ONCE } from '../test/integrations';
import { SITE } from '../test/locations';
import { PARTS, SMALL_SEAL } from '../test/parts';
import { NARROW_SCREEN, expectAccessible, expectNoSidewaysScroll, open, searchFor, server } from './app';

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

  test(`on ${size} a number of the other system is linked to a part after somebody else changed it`, async ({ page }) => {
    await page.setViewportSize(screen);
    const map = `POST ${REVIEWS}/${OPEN_REVIEW.id}/map`;
    const one = `GET ${REVIEWS}/${OPEN_REVIEW.id}`;
    let version = OPEN_REVIEW.version;
    const api = server().on({
      [`GET ${REVIEWS}`]: () => ({ items: [OPEN_REVIEW], total: 1 }),
      [one]: () => ({ ...OPEN_REVIEW, version, reason: 'WrongPrice' }),
      [map]: (body) => {
        if ((body as { version: number }).version !== 2) {
          version = 2;
          return problem(409, 'version.conflict');
        }

        return { ...OPEN_REVIEW, state: 'Mapped', partId: SMALL_SEAL.id, partSku: SMALL_SEAL.sku, partName: SMALL_SEAL.name, version: 3 };
      },
    });
    await open(page, '/integrations', api);
    await page.getByRole('navigation', { name: 'Sections' }).getByRole('link', { name: 'Part numbers' }).click();
    await expect(page.getByRole('heading', { level: 1, name: 'Part numbers' })).toBeVisible();
    await expect(page.getByRole('button', { name: `Show ${OPEN_REVIEW.outsideCode}` })).toBeVisible();
    await expectUsable(page);
    await page.getByRole('button', { name: `Show ${OPEN_REVIEW.outsideCode}` }).click();
    const dialog = page.getByRole('dialog', { name: /^Number of an outside system/ });
    const choosePart = async () => {
      const before = api.asked(`GET ${PARTS}`).filter((query) => query.includes('search=SEAL-25')).length;
      await dialog.getByRole('combobox', { name: /^Part/ }).focus();
      await searchFor(page, 'SEAL-25');
      await expect.poll(() => api.asked(`GET ${PARTS}`).filter((query) => query.includes('search=SEAL-25')).length).toBeGreaterThan(before);
      await page.getByRole('option', { name: /^SEAL-25/ }).click();
      // The field gives the focus to the chosen entry one frame later.
      await expect(dialog.getByRole('button', { name: /^Part.*SEAL-25/ })).toBeFocused();
    };
    await choosePart();
    await expectUsable(page);
    await dialog.getByRole('button', { name: 'Link to this part' }).click();
    await expect(dialog.getByText(/^This number changed after you opened it/)).toBeVisible();
    await expect(dialog.getByText('The price or the pack does not fit the part.', { exact: true })).toBeVisible();
    await expect(dialog.getByRole('button', { name: /^SEAL-25/ })).toBeHidden();
    expect(api.sent(map)).toHaveLength(1);
    expect(api.asked(one)).toHaveLength(1);
    await expectUsable(page);

    await choosePart();
    await dialog.getByRole('button', { name: 'Link to this part' }).click();
    await expect(dialog.getByText('Linked to a part', { exact: true })).toBeVisible();
    await expectUsable(page);
    expect(api.sent(map).at(-1)).toEqual({ version: 2, partId: SMALL_SEAL.id });
    await dialog.getByRole('button', { name: 'Close' }).last().click();
    await expect(dialog).toBeHidden();
  });
}
