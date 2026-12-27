import { expect, test, type Page } from '@playwright/test';
import { BY_USE, CYCLES, LINES, METERS, REACHED } from '../test/meters';
import { expectAccessible, expectNoSidewaysScroll, open, server } from './app';

const ONE = `${METERS}/${CYCLES.meter.id}`;
/** The narrowest screen that every page must fit. */
const NARROW = { width: 320, height: 640 };

const expectUsable = async (page: Page) => {
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
};

const press = async (page: Page, target: ReturnType<Page['getByRole']>) => {
  await target.focus();
  await page.keyboard.press('Enter');
};

test.beforeEach(async ({ page }) => {
  await page.setViewportSize(NARROW);
});

test('a reading is entered on a phone, and the page shows the new value and what is left', async ({ page }) => {
  const record = `POST ${ONE}/readings`;
  let meter = CYCLES;
  let lines = LINES;
  const api = server().on({
    [`GET ${ONE}`]: () => meter,
    [`GET ${ONE}/history`]: () => ({ items: lines, total: lines.length }),
    [record]: () => {
      const present = { value: 42_501, observedAt: '2026-12-26T08:00:00Z' };
      meter = {
        ...CYCLES, meter: { ...CYCLES.meter, present },
        rules: [{ ...BY_USE, use: BY_USE.use && { ...BY_USE.use, remaining: -1 }, openWork: REACHED.openWork }],
      };
      lines = LINES.slice(0, 1).map((line) => ({ ...line, ...present, id: ONE })).concat(LINES);
      return meter;
    },
  });
  await open(page, `/meters/${CYCLES.meter.id}`, api);
  await expect(page.getByText('1,500 cycles')).toBeVisible();
  await expectUsable(page);

  const opener = page.getByRole('button', { name: 'Enter a reading' });
  await press(page, opener);
  const dialog = page.getByRole('dialog', { name: 'Enter a reading' });
  await dialog.getByRole('spinbutton', { name: /^Reading/ }).fill('42501');
  await expectUsable(page);
  await press(page, dialog.getByRole('button', { name: 'Save' }));
  await expect(dialog).toBeHidden();
  expect(api.sent(record)).toEqual([{ value: 42501, unit: 'cycles', observedAt: null, workOrderId: null }]);
  await expect(page.getByText('Reached, 1 cycles above')).toBeVisible();
  await expect(page.getByRole('link', { name: '2026-00071' })).toBeVisible();
  await expect(page.getByRole('img', { name: /with 4 readings .* last 42,501 cycles/ })).toBeVisible();
  await expect(opener).toBeFocused();
  await expectUsable(page);
});

test('a wrong reading is corrected with the keyboard only and with a reason', async ({ page }) => {
  const correct = `POST ${ONE}/readings/${LINES[0]?.id}/correct`;
  const api = server().on({ [correct]: () => CYCLES });
  await open(page, `/meters/${CYCLES.meter.id}`, api);
  await press(page, page.getByRole('button', { name: /^Correct 41,000 cycles/ }));
  const dialog = page.getByRole('dialog', { name: 'Correct a reading' });
  await dialog.getByRole('spinbutton', { name: /^Right value/ }).fill('40100');
  await dialog.getByRole('textbox', { name: /^Reason/ }).fill('Read the wrong line.');
  await expectUsable(page);
  await press(page, dialog.getByRole('button', { name: 'Save' }));
  await expect(dialog).toBeHidden();
  expect(api.sent(correct)).toEqual([{ value: 40100, reason: 'Read the wrong line.' }]);
});

test('the form of a rule fits a narrow screen and asks for the start only when use is counted', async ({ page }) => {
  await open(page, `/meters/${CYCLES.meter.id}`, server());
  await press(page, page.getByRole('button', { name: 'Add a rule' }));
  const dialog = page.getByRole('dialog', { name: 'Add a rule' });
  await expect(dialog.getByRole('spinbutton', { name: /^Counted from/ })).toBeVisible();
  await expectUsable(page);
  await press(page, dialog.getByRole('combobox', { name: /^Makes work when/ }));
  await page.getByRole('option', { name: 'Above' }).click();
  await expect(dialog.getByRole('spinbutton', { name: /^Counted from/ })).toHaveCount(0);
  await expect(dialog.getByRole('spinbutton', { name: /^Limit/ })).toBeVisible();
});
