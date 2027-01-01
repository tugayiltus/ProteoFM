import { expect, test, type Page } from '@playwright/test';
import { COLD_RUN, INSIGHT_START, INSIGHTS, onChangingRun, onNotes, WAITING_RUN } from '../test/insights';
import { FAILED } from '../test/inspections';
import { COLD_STORE } from '../test/measurements';
import { COMPLETED_WORK } from '../test/reportCatalogue';
import { NARROW_SCREEN, expectAccessible, expectNoSidewaysScroll, open, server } from './app';

const ONE = `${INSIGHTS}/${COLD_RUN.id}`;
const METER = `/measurements/${COLD_STORE.measurement.id}`;
const NOTE = 'The door stood open while goods came in on Friday.';

const expectUsable = async (page: Page) => {
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
};

test.beforeEach(async ({ page }) => {
  await page.setViewportSize(NARROW_SCREEN);
});

test('on a phone a planner reads what is sent, starts an explanation, corrects it and keeps it as a note', async ({ page }) => {
  const api = onChangingRun(server(), COLD_RUN).on({ [INSIGHT_START]: () => Response.json({ id: COLD_RUN.id }, { status: 201 }) });
  await open(page, METER, api);
  await page.getByRole('link', { name: 'Look for explanations' }).click();
  await expect(page.getByRole('heading', { level: 1, name: 'What would be sent' })).toBeVisible();
  await expect(page.getByRole('list', { name: 'Facts' })).toBeVisible();
  await expectUsable(page);
  expect(api.sent(INSIGHT_START)).toEqual([]);
  await page.getByRole('button', { name: 'Send and look for explanations' }).click();

  await expect(page).toHaveURL(`/insights/${COLD_RUN.id}`);
  await expect(page.getByText('The door may have stood open.', { exact: true })).toBeVisible();
  await expectUsable(page);

  await page.getByRole('button', { name: 'Edit the text' }).click();
  const editor = page.getByRole('dialog', { name: 'Edit the text' });
  await editor.getByRole('textbox', { name: /^Text of the note/ }).fill(NOTE);
  await expectUsable(page);
  await editor.getByRole('button', { name: 'Save' }).click();
  await expect(editor).toBeHidden();
  await expect(page.getByText(NOTE, { exact: true })).toBeVisible();

  await page.getByRole('button', { name: 'Accept as a note' }).click();
  const question = page.getByRole('dialog', { name: 'Accept as a note' });
  await expect(question.getByText(/^This makes no work order and no task/)).toBeVisible();
  await expectUsable(page);
  await question.getByRole('button', { name: 'Accept as a note' }).click();
  await expect(question).toBeHidden();
  await expect(page.getByText('The text was accepted as a note. It stands beside its source.')).toBeVisible();
  await expectUsable(page);

  await page.getByRole('link', { name: 'Cold store temperature' }).click();
  await expect(page).toHaveURL(new RegExp(`${METER}$`));
  await expect(page.getByRole('heading', { name: 'Accepted notes' })).toBeVisible();
  await expect(page.getByText(NOTE, { exact: true })).toBeVisible();
  await expectUsable(page);
  expect(api.sent(`PUT ${ONE}`)).toEqual([{ version: COLD_RUN.version, text: NOTE }]);
  expect(api.sent(`POST ${ONE}/accept`)).toEqual([{ version: COLD_RUN.version + 1 }]);
});

test('a page that waits shows the explanations as soon as they are there', async ({ page }) => {
  let reads = 0;
  const api = server().on({
    [`GET ${ONE}`]: () => {
      reads += 1;
      return reads === 1 ? { ...WAITING_RUN, id: COLD_RUN.id } : COLD_RUN;
    },
  });
  await open(page, `/insights/${COLD_RUN.id}`, api);
  // The same words stand on the page and in the region that a screen reader reads out.
  await expect(page.getByText(/^The explanation is being written/).first()).toBeVisible();
  await expect(page.getByText('The door may have stood open.', { exact: true })).toBeVisible();
});

for (const [name, path] of [['measurement', METER], ['inspection', `/inspections/${FAILED.id}`], ['report', `/reports/${COMPLETED_WORK.id}`]] as const) {
  test(`on a phone the notes at a ${name} open their facts`, async ({ page }) => {
    await open(page, path, onNotes(server()));
    await page.getByRole('button', { name: /^Facts behind the note of/ }).click();
    await expect(page.getByRole('list', { name: 'Facts' })).toBeVisible();
    await expectUsable(page);
  });
}
