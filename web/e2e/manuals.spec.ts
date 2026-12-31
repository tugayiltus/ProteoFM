import { expect, test, type Page } from '@playwright/test';
import { BOOSTER } from '../test/assets';
import {
  COPIED_ANSWER, DRAFT_SOURCES, FITTING_MANUALS, OIL_STEP, READ_MANUAL, REVIEWED_SOURCES, SEAL_STEP, SUGGESTIONS, THIRD_EDITION,
} from '../test/manuals';
import { PROCEDURES, PUMP_ROUND } from '../test/procedures';
import { NARROW_SCREEN, expectAccessible, expectNoSidewaysScroll, open, server } from './app';

const WIDE_SCREEN = { width: 1280, height: 800 };
const ASK = `POST ${SUGGESTIONS}`;
const COPY = `POST ${SUGGESTIONS}/${READ_MANUAL.id}/copy`;
const ONE = `${PROCEDURES}/${PUMP_ROUND.id}`;
const SOURCES = `GET ${ONE}/manual-sources`;
const REVIEW = `POST ${ONE}/manual-review`;

const expectUsable = async (page: Page) => {
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
};

for (const [name, size] of [['narrow', NARROW_SCREEN], ['wide', WIDE_SCREEN]] as const) {
  test(`on a ${name} screen a planner goes from a manual to a draft with a chosen step`, async ({ page }) => {
    await page.setViewportSize(size);
    let isCopied = false;
    const api = server().on({
      [ASK]: () => READ_MANUAL,
      [`GET ${SUGGESTIONS}/${READ_MANUAL.id}`]: () => (isCopied ? { ...COPIED_ANSWER, id: READ_MANUAL.id } : READ_MANUAL),
      [COPY]: () => {
        isCopied = true;
        return { procedureId: PUMP_ROUND.id, procedureVersion: PUMP_ROUND.version, fieldIds: [SEAL_STEP.id] };
      },
    });
    await open(page, `/manuals/${THIRD_EDITION.id}`, api);
    await expect(page.getByRole('heading', { level: 1 })).toContainText(THIRD_EDITION.title);

    await page.goto(`/assets/${BOOSTER.id}?tab=files`);
    await expect(page.getByRole('table', { name: 'Manuals' })).toContainText(FITTING_MANUALS.manuals[0]?.title ?? '');
    await expectUsable(page);
    await page.getByRole('button', { name: 'Suggest steps' }).click();

    await expect(page).toHaveURL(`/manual-suggestions/${READ_MANUAL.id}`);
    const seal = page.getByRole('checkbox', { name: SEAL_STEP.label });
    await expect(seal).not.toBeChecked();
    await expect(page.getByRole('checkbox', { name: OIL_STEP.label })).not.toBeChecked();
    await expect(page.getByText(SEAL_STEP.quote, { exact: true })).toBeVisible();
    await expectUsable(page);
    await seal.press('Space');
    await page.getByRole('textbox', { name: /^Title/ }).fill('NW 40 yearly');
    await page.getByRole('textbox', { name: /^Code/ }).fill('NW-1');
    await page.getByRole('button', { name: 'Copy into the draft' }).click();

    await expect(page.getByText('Nothing is published. Read the draft before you publish it. More steps need a new suggestion.', { exact: true })).toBeVisible();
    await expectUsable(page);
    await page.getByRole('link', { name: 'Open the draft' }).click();
    await expect(page).toHaveURL(`/procedures/${PUMP_ROUND.id}/edit`);
    expect(api.sent(ASK)).toEqual([{ assetId: BOOSTER.id, manualId: THIRD_EDITION.id, language: 'en' }]);
    expect(api.sent(COPY)).toEqual([{ version: READ_MANUAL.version, stepIds: [SEAL_STEP.id], code: 'NW-1', title: 'NW 40 yearly' }]);
  });
}

test('on a narrow screen a planner reviews the steps of a manual that ended', async ({ page }) => {
  await page.setViewportSize(NARROW_SCREEN);
  let sources = DRAFT_SOURCES;
  const api = server().on({
    [SOURCES]: () => sources,
    [REVIEW]: () => {
      sources = REVIEWED_SOURCES;
      return sources;
    },
  });
  await open(page, `/procedures/${PUMP_ROUND.id}/edit`, api);
  const heading = page.getByRole('heading', { level: 2, name: 'Steps of a manual that ended' });
  await expect(heading).toBeVisible();
  await expectUsable(page);

  await page.getByRole('button', { name: 'Go to the step: Pressure' }).click();
  await expect(page.getByRole('heading', { level: 2, name: /Pressure/ })).toBeFocused();
  await expect(page.getByText('This step comes from a manual.', { exact: true })).toBeVisible();
  await expectUsable(page);

  await page.getByRole('button', { name: 'Confirm the review' }).click();
  await expect(heading).toBeHidden();
  await expect(page.getByRole('heading', { level: 1 })).toBeFocused();
  expect(api.sent(REVIEW)).toEqual([{ version: PUMP_ROUND.version, manuals: DRAFT_SOURCES.manuals.map(({ id, version }) => ({ id, version })) }]);
});
