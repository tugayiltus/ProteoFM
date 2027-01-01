import { expect, test, type Page } from '@playwright/test';
import { BY_HAND, CHANNELS, CHOSEN, COUNTING, TAKEN } from '../test/channels';
import { problem } from '../test/fakeApi';
import { CYCLES } from '../test/meters';
import { NARROW_SCREEN, expectAccessible, expectNoSidewaysScroll, open, server } from './app';

/** Both fields search in their list, so each one is a button that opens it. */
const choose = async (page: Page, field: RegExp, option: string) => {
  await page.getByRole('button', { name: field }).click();
  await page.getByRole('option', { name: option, exact: true }).click();
};
const fits = async (page: Page) => {
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
};

test('a machine is connected on a phone: a wrong unit is refused, an example checked and the connection tested', async ({ page }) => {
  await page.setViewportSize(NARROW_SCREEN);
  const create = `POST ${CHANNELS}`;
  const check = `POST ${CHANNELS}/${COUNTING.channel.id}/samples/check`;
  const api = server().on({
    [create]: (body: unknown) => ((body as { unit: string }).unit === 'kWh'
      ? problem(422, 'channel.unit_mismatch', { errors: { unit: ['channel.unit_mismatch'] } })
      : Response.json(COUNTING, { status: 201 })),
    [check]: () => ({ stored: 1, repeated: 0, conflicts: 0, refused: 0, items: [TAKEN] }),
    [`GET ${CHANNELS}/${COUNTING.channel.id}/connection`]: () => ({ state: 'MissingScope', lastSampleAt: null, lastReceivedAt: null }),
  });
  await open(page, '/channels', api);
  await fits(page);
  await page.getByRole('link', { name: 'New channel' }).click();
  await expect(page.getByRole('heading', { level: 1, name: 'New channel' })).toBeVisible();
  await page.getByRole('combobox', { name: /^Meter/ }).click();
  await page.getByRole('option', { name: 'Pump cycles, cycles' }).click();
  await expect(page.getByRole('button', { name: /Pump cycles, cycles/ })).toBeFocused();
  await page.getByRole('textbox', { name: /^Name(?! in)/ }).fill('Pump controller');
  await choose(page, /^What is measured/, 'Energy');
  await choose(page, /^Unit/, 'kWh');
  await page.getByRole('textbox', { name: /^System/ }).fill('plant-control');
  await page.getByRole('textbox', { name: /^Name in the system/ }).fill('pump.cycles');
  await page.getByRole('button', { name: 'Save' }).click();
  await expect(page.getByText('This unit does not fit the quantity and the unit of the meter.').first()).toBeVisible();
  await fits(page);
  await choose(page, /^What is measured/, 'Pieces');
  await choose(page, /^Unit/, 'pcs');
  await page.getByRole('button', { name: 'Save' }).click();
  await expect(page.getByRole('heading', { level: 1, name: 'Pump controller' })).toBeVisible();
  expect(api.sent(create).at(-1)).toMatchObject({ meterId: CYCLES.meter.id, unit: 'pcs', source: 'Machine', expectedSeconds: 900 });

  await page.getByRole('spinbutton', { name: /^Reading/ }).fill('41500');
  await page.getByRole('button', { name: 'Check the value' }).click();
  await expect(page.getByText('The value would be taken', { exact: true })).toBeVisible();
  await expect(page.getByText('This was only a check. Nothing was stored.').first()).toBeVisible();
  await page.getByRole('button', { name: 'Test the connection' }).click();
  await expect(page.getByText('The connection may not send values of sensors').first()).toBeVisible();
  await expect(page.getByText('The connection only reads values. It never sends a command to a machine.')).toBeVisible();
  await fits(page);
});

test('another channel of the meter is chosen with the keyboard and a reason', async ({ page }) => {
  await page.setViewportSize(NARROW_SCREEN);
  const count = `POST ${CHANNELS}/${BY_HAND.channel.id}/count`;
  let details = BY_HAND;
  const api = server().on({
    [`GET ${CHANNELS}/${BY_HAND.channel.id}`]: () => details,
    [count]: () => {
      details = CHOSEN;
      return undefined;
    },
  });
  await open(page, `/channels/${BY_HAND.channel.id}`, api);
  const opener = page.getByRole('button', { name: 'Let this channel count' });
  await opener.focus();
  await page.keyboard.press('Enter');
  const dialog = page.getByRole('dialog', { name: 'Let this channel count' });
  await expect(dialog.getByText(/Two channels of one meter never count twice/)).toBeVisible();
  await dialog.getByRole('textbox', { name: /^Reason/ }).fill('The sensor is broken');
  await fits(page);
  await dialog.getByRole('button', { name: 'Let this channel count' }).click();
  await expect(dialog).toBeHidden();
  await expect(page.getByText('The sensor is broken', { exact: true })).toBeVisible();
  await expect(opener).toBeHidden();
  expect(api.sent(count)).toEqual([{ version: 2, reason: 'The sensor is broken' }]);
  await fits(page);
});
