import { expect, test, type Page } from '@playwright/test';
import { MOTOR } from '../test/assets';
import { CHANNELS, SILENT, TAKEN_OFF } from '../test/channels';
import { HEAT } from '../test/meters';
import { PILOTS, WARNED } from '../test/pilots';
import { NARROW_SCREEN, expectAccessible, expectNoSidewaysScroll, open, server } from './app';

const fits = async (page: Page) => {
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
};
const title = (page: Page, name: string) => expect(page.getByRole('heading', { level: 1, name, exact: true })).toBeVisible();

/** The sensor of the cold store after it was put at the motor. */
const AT_MOTOR: typeof SILENT = {
  ...SILENT,
  channel: { ...SILENT.channel, id: '0199b3a0-0000-7000-8000-00000000e417', name: 'Motor sensor', meter: TAKEN_OFF.channel.meter, isSilent: false },
  placements: SILENT.placements.map((one) => (
    { ...one, channelId: '0199b3a0-0000-7000-8000-00000000e417', meter: TAKEN_OFF.channel.meter, installedAt: '2026-12-30T09:00:00Z' }
  )),
};
const RUN: typeof WARNED = { ...WARNED, channel: { ...WARNED.channel, id: AT_MOTOR.channel.id, name: AT_MOTOR.channel.name } };

test('a sensor is taken off, put at the next machine and looked back at in a pilot run, on a phone', async ({ page }) => {
  await page.setViewportSize(NARROW_SCREEN);
  const last = `${CHANNELS}/${SILENT.channel.id}`;
  const next = `${CHANNELS}/${AT_MOTOR.channel.id}`;
  let details = SILENT;
  const api = server().on({
    [`GET ${last}`]: () => details,
    [`POST ${last}/remove`]: (body: unknown) => {
      const { removedAt, reason } = body as { removedAt: string; reason: string };
      details = {
        ...SILENT, version: 2, channel: { ...SILENT.channel, isActive: false },
        placements: SILENT.placements.map((one) => ({ ...one, removedAt, reason })),
      };
      return undefined;
    },
    [`POST ${CHANNELS}`]: () => Response.json(AT_MOTOR, { status: 201 }),
    [`GET ${next}`]: () => AT_MOTOR,
    [`GET ${next}/samples`]: () => ({ items: [], total: 0 }),
    [`GET ${next}/connection-events`]: () => ({ items: [], total: 0 }),
    [`GET ${CHANNELS}`]: () => ({ items: [AT_MOTOR.channel], total: 1 }),
    [`POST ${PILOTS}`]: () => Response.json(RUN, { status: 201 }),
    [`GET ${PILOTS}/${RUN.id}`]: () => RUN,
  });

  await open(page, `/channels/${SILENT.channel.id}`, api);
  await page.getByRole('button', { name: 'Remove the sensor' }).click();
  const dialog = page.getByRole('dialog', { name: 'Remove the sensor' });
  await dialog.getByRole('textbox', { name: /^Reason/ }).fill('Needed at the motor');
  await fits(page);
  await dialog.getByRole('button', { name: 'Remove the sensor' }).click();
  await expect(dialog).toBeHidden();
  await expect(page.getByText(/^The sensor left this place on /).first()).toBeVisible();
  await expect(page.getByText('Needed at the motor', { exact: true })).toBeVisible();
  await fits(page);

  await page.getByRole('link', { name: 'Put the sensor at another machine' }).click();
  await title(page, 'Put the sensor at another machine');
  await page.getByRole('combobox', { name: /^Meter/ }).click();
  await page.getByRole('option', { name: 'Motor temperature, °C' }).click();
  await expect(page.getByRole('button', { name: /Motor temperature, °C/ })).toBeFocused();
  await page.getByRole('textbox', { name: /^Name(?! in)/ }).fill('Motor sensor');
  await fits(page);
  await page.getByRole('button', { name: 'Save' }).click();
  await title(page, 'Motor sensor');
  expect(api.sent(`POST ${CHANNELS}`)).toEqual([expect.objectContaining({ meterId: HEAT.meter.id, sourceSystem: 'gateway-1', key: 'cold.temperature' })]);

  const main = page.getByRole('main');
  await main.getByRole('link', { name: MOTOR.name }).first().click();
  await title(page, MOTOR.name);
  await main.getByRole('button', { name: `Actions for ${MOTOR.name}` }).click();
  await page.getByRole('menuitem', { name: 'Health', exact: true }).click();
  await title(page, `Health: ${MOTOR.name}`);
  await main.getByRole('link', { name: 'Pilot runs of the asset' }).click();
  await title(page, `Pilot runs: ${MOTOR.name}`);
  await fits(page);

  await main.getByRole('link', { name: 'New pilot run' }).click();
  await title(page, 'New pilot run');
  await page.getByRole('button', { name: /^Sensor/ }).click();
  await page.getByRole('option', { name: 'Motor sensor, Motor temperature', exact: true }).click();
  for (const [day, value] of [[/^First day/, '2026-01-01'], [/^Last day/, '2026-11-30']] as const) {
    await page.getByLabel(day).first().fill(value);
    await page.keyboard.press('Enter');
  }
  await fits(page);
  await page.getByRole('button', { name: 'Start the pilot run' }).click();
  await title(page, 'Pilot run: Motor sensor');
  expect(api.sent(`POST ${PILOTS}`)).toEqual([{ channelId: AT_MOTOR.channel.id, from: '2026-01-01', to: '2026-11-30' }]);
  await expect(page.getByRole('table', { name: 'Figures of the test part' }).getByRole('row', { name: /^False alarms 6/ })).toBeVisible();
  await expect(page.getByText(/^This is a pilot\. It is no forecast of the remaining life/)).toBeVisible();
  await expect(main.getByRole('link', { name: 'Interval proposals of this asset' })).toBeVisible();
  await fits(page);
});
