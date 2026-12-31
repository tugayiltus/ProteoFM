import { expect, test } from '@playwright/test';
import { CYCLES_SERIES } from '../test/channels';
import { CYCLES, METERS } from '../test/meters';
import { NORTH } from '../test/people';
import { NARROW_SCREEN, expectAccessible, expectNoSidewaysScroll, open, server } from './app';

const SERIES = `GET ${METERS}/${CYCLES.meter.id}/series`;
const ENERGY = `GET /orgs/${NORTH.id}/energy`;
const WIDE = { width: 1280, height: 800 };

for (const [name, size] of [['a phone', NARROW_SCREEN], ['a wide screen', WIDE]] as const) {
  test(`the course of a meter and the energy of the sites are read on ${name}`, async ({ page }) => {
    await page.setViewportSize(size);
    const api = server().on({ [SERIES]: () => CYCLES_SERIES });
    await open(page, `/meters/${CYCLES.meter.id}?from=2026-12-11&to=2026-12-13`, api);
    await expect(page.getByRole('img', { name: /^Chart of Pump cycles\. The table below/ })).toBeVisible();
    await expect(page.getByText('Gap of 1 day', { exact: true })).toBeVisible();
    await expect(page.getByText('Used inside gaps, in no hour or day: 80 cycles')).toBeVisible();
    await expectAccessible(page);
    await expectNoSidewaysScroll(page);
    await page.getByRole('combobox', { name: /^For each/ }).click();
    await page.getByRole('option', { name: 'Hour', exact: true }).click();
    await expect.poll(() => api.asked(SERIES).at(-1)).toContain('step=Hour');
    await expect(page).toHaveURL(/from=2026-12-11&to=2026-12-13&step=Hour/);

    await open(page, '/energy?from=2026-12-01&to=2026-12-07', api);
    await expect(page.getByRole('table', { name: 'By site' })).toContainText('1,200 kWh');
    await expect(page.getByRole('table', { name: 'By asset' })).toContainText('Submeter, not in the total of the site');
    await expect(page.getByText('Incomplete', { exact: true }).first()).toBeVisible();
    expect(api.asked(ENERGY).at(-1)).toContain('from=2026-12-01&to=2026-12-07');
    await expectAccessible(page);
    await expectNoSidewaysScroll(page);
  });
}
