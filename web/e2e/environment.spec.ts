import { expect, test, type Page } from '@playwright/test';
import { DRAFT_LIMIT, EVIDENCE, OBLIGATIONS, WASTE_WATER } from '../test/environment';
import { problem } from '../test/fakeApi';
import { OPEN } from '../test/inspections';
import { SITE } from '../test/locations';
import { expectAccessible, expectNoSidewaysScroll, open, server } from './app';

const PHONE = { width: 320, height: 740 };
const ONE = `${OBLIGATIONS}/${WASTE_WATER.item.id}`;
const PAGE = `/environment/obligations/${WASTE_WATER.item.id}`;
const RECORD = `POST ${ONE}/periods/2027-01-01/record`;

const expectUsable = async (page: Page) => {
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
};
/** Whoever works with the keyboard goes on where the last step ended, not at the top of the browser window. */
const expectSomethingFocused = (page: Page) => (
  expect.poll(() => page.evaluate(() => document.activeElement !== null && document.activeElement !== document.body)).toBe(true)
);

test.beforeEach(async ({ page }) => {
  await page.setViewportSize(PHONE);
});

test('on a narrow phone a limit is refused with a reason, by keyboard only', async ({ page }) => {
  const refuse = `POST ${ONE}/thresholds/${DRAFT_LIMIT.id}/refuse`;
  let now: object = WASTE_WATER;
  const api = server().on({
    [`GET ${ONE}`]: () => now,
    [refuse]: () => {
      now = { ...WASTE_WATER, thresholds: [{ ...DRAFT_LIMIT, state: 'Refused', canDecide: false, refusalReason: 'Too high.' }] };
      return now;
    },
  });
  await open(page, PAGE, api);
  await expect(page.getByRole('heading', { level: 1, name: WASTE_WATER.item.name })).toBeVisible();
  await expectUsable(page);
  await page.getByRole('button', { name: 'Refuse the limit', exact: true }).press('Enter');
  const dialog = page.getByRole('dialog');
  await dialog.getByRole('textbox', { name: /^Reason/ }).focus();
  await page.keyboard.type('Too high.');
  await expectUsable(page);
  await dialog.getByRole('button', { name: 'Refuse the limit' }).press('Enter');
  await expect(dialog).toBeHidden();
  await expect(page.getByRole('button', { name: 'New limit', exact: true })).toBeVisible();
  await expectSomethingFocused(page);
  expect(api.sent(refuse)).toEqual([{ reason: 'Too high.' }]);
});

test('a form that has changed offers the current version, and then the record opens', async ({ page }) => {
  const api = server().on({ [RECORD]: () => problem(409, 'environment.form_changed') });
  await open(page, PAGE, api);
  const enter = page.getByRole('button', { name: /^Enter the record of/ }).first();
  await enter.press('Enter');
  const reload = page.getByRole('button', { name: 'Load the current version', exact: true });
  await expect(reload).toBeVisible();
  await expectUsable(page);
  await reload.press('Enter');
  await expect(reload).toBeHidden();
  await expectSomethingFocused(page);
  api.on({ [RECORD]: () => ({ id: OPEN.id }) });
  await enter.press('Enter');
  await expect(page).toHaveURL(new RegExp(`/inspections/${OPEN.id}$`));
});

test('the evidence of a range of days is downloaded for the site of the page', async ({ page }) => {
  const name = 'environment-2026-10-01-2026-12-31.xlsx';
  const api = server().on({
    [`GET ${EVIDENCE}`]: () => new Response('sample', { headers: { 'Content-Disposition': `attachment; filename=${name}` } }),
  });
  await open(page, PAGE, api);
  for (const [label, day] of [[/^From\b/, '2026-10-01'], [/^To\b/, '2026-12-31']] as const) {
    const field = page.getByRole('combobox', { name: label });
    await field.fill(day);
    await field.press('Enter');
  }

  const download = page.waitForEvent('download');
  await page.getByRole('button', { name: 'Download the evidence', exact: true }).press('Enter');
  expect((await download).suggestedFilename()).toBe(name);
  await expect(page.getByText(`The file ${name} was handed to the browser.`, { exact: true }).first()).toBeVisible();
  await expectUsable(page);
  expect(Object.fromEntries(new URLSearchParams(api.asked(`GET ${EVIDENCE}`).at(-1)))).toMatchObject({ facilityId: SITE.id, from: '2026-10-01', to: '2026-12-31' });
});

test('the list and the form of a new obligation fit on a narrow phone', async ({ page }) => {
  await open(page, '/environment/obligations', server());
  await expect(page.getByRole('heading', { level: 1, name: 'Environmental obligations' })).toBeVisible();
  await expectUsable(page);
  await page.getByRole('link', { name: 'New obligation', exact: true }).press('Enter');
  await expect(page.getByRole('heading', { level: 1, name: 'New obligation' })).toBeVisible();
  await expectUsable(page);
});
