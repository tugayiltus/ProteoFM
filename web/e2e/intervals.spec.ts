import { expect, test } from '@playwright/test';
import { ACCEPTED, PRODUCTION, PROPOSALS, PROPOSED, WARM } from '../test/risks';
import { NARROW_SCREEN, expectAccessible, expectNoSidewaysScroll, open, server } from './app';

const LIST = `GET ${PROPOSALS}`;
const ONE = `GET ${PROPOSALS}/${PROPOSED.id}`;
const ACCEPT = `POST ${PROPOSALS}/${PROPOSED.id}/accept`;
const REASON = 'The weekly check finds nothing';
const WIDE = { width: 1280, height: 800 };

for (const [name, size] of [['a phone', NARROW_SCREEN], ['a wide screen', WIDE]] as const) {
  test(`a risk leads to a proposal that a person accepts on ${name}`, async ({ page }) => {
    await page.setViewportSize(size);
    let present = PROPOSED;
    const api = server().on({
      [ONE]: () => present,
      [ACCEPT]: () => {
        present = ACCEPTED;
        return present;
      },
    });
    await open(page, '/reliability', api);
    // The same asset can have more than one risk, so the link is found by its address.
    await page.locator(`a[href="/reliability/risks/${WARM.id}"]`).click();
    await expect(page.getByRole('heading', { level: 1, name: /Booster pump$/ })).toBeVisible();
    await expectAccessible(page);
    await expectNoSidewaysScroll(page);

    await page.getByRole('link', { name: 'Interval proposals for the asset', exact: true }).click();
    await expect(page.getByRole('heading', { level: 1, name: 'Interval proposals' })).toBeVisible();
    await expect.poll(() => api.asked(LIST).at(-1)).toContain(`assetId=${WARM.asset.id}`);
    await page.locator(`a[href="/reliability/intervals/${PROPOSED.id}"]`).click();
    await expect(page.getByRole('table', { name: 'Present and proposed plan' })).toContainText('2 weeks');
    await expectAccessible(page);
    await expectNoSidewaysScroll(page);

    await page.getByRole('button', { name: 'Accept', exact: true }).click();
    const dialog = page.getByRole('dialog', { name: 'Accept the proposal' });
    await expect(dialog.getByText('Nothing in the plan has changed yet.')).toBeVisible();
    await expectAccessible(page);
    expect(api.sent(ACCEPT)).toEqual([]);
    await dialog.getByRole('textbox', { name: /^Reason/ }).fill(REASON);
    await dialog.getByRole('button', { name: 'Accept', exact: true }).click();
    await expect(dialog).toBeHidden();
    expect(api.sent(ACCEPT)).toEqual([{ version: PROPOSED.version, reason: REASON }]);
    await expect(page.getByText('Accepted', { exact: true })).toBeVisible();
    await expect(page.getByText(REASON, { exact: true })).toBeVisible();
    await expect(page.getByRole('heading', { level: 1 })).toBeFocused();
    await expect(page.getByRole('button', { name: 'Accept', exact: true })).toHaveCount(0);
  });

  test(`production is recorded in a dialog that fits ${name}`, async ({ page }) => {
    await page.setViewportSize(size);
    const api = server();
    await open(page, `/assets/${WARM.asset.id}/production`, api);
    await expect(page.getByText('Overall (OEE)', { exact: true })).toBeVisible();
    await page.getByRole('button', { name: 'Record production', exact: true }).click();
    const dialog = page.getByRole('dialog', { name: 'Record production' });
    await expect(dialog.getByRole('spinbutton', { name: /^Ideal rate per hour/ })).toBeVisible();
    await expectAccessible(page);
    await expectNoSidewaysScroll(page);
    await dialog.getByRole('button', { name: 'Save', exact: true }).click();
    // Without a unit nothing is sent.
    await expect(dialog).toBeVisible();
    expect(api.sent(`POST ${PRODUCTION}`)).toEqual([]);
  });
}
