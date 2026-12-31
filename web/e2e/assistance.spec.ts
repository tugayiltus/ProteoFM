import { expect, test, type Page } from '@playwright/test';
import { BOOSTER } from '../test/assets';
import { CHOSEN, HEARD, LEAK_DRAFT, onRecording, PREVIEW, SUGGESTIONS, TRANSCRIPTS, TWIN } from '../test/assistance';
import { SITE } from '../test/locations';
import { LEAK } from '../test/requests';
import { WATER } from '../test/workCatalog';
import { PUMP_CHECK } from '../test/workOrders';
import { NARROW_SCREEN, expectAccessible, expectNoSidewaysScroll, open, server } from './app';

const CONFIRM = `POST ${TRANSCRIPTS}/${HEARD.id}/confirm`;

const expectUsable = async (page: Page) => {
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
};

test.beforeEach(async ({ page }) => {
  await page.setViewportSize(NARROW_SCREEN);
});

test('on a phone a request is spoken, corrected and sent', async ({ page }) => {
  const api = onRecording(server()).on({ [CONFIRM]: () => Response.json(LEAK, { status: 201 }) });
  await open(page, `/portal/requests/new?asset=${BOOSTER.id}`, api);
  await page.getByRole('combobox', { name: /^Category/ }).click();
  await page.getByRole('option', { name: WATER.name }).click();
  await page.locator('input[type=file]').setInputFiles({ name: 'leak.ogg', mimeType: 'audio/ogg', buffer: Buffer.from('hum') });
  await expect(page.getByRole('button', { name: 'Listen to leak.ogg' })).toBeVisible();
  await expectUsable(page);
  await page.getByRole('button', { name: 'Write the words down' }).click();
  await expect(page.getByText('A machine wrote these words from your recording.')).toBeVisible();
  const description = page.getByRole('textbox', { name: /^Description/ });
  await expect(description).toHaveValue(HEARD.text ?? '');
  await expectUsable(page);
  await description.fill(LEAK.description);
  await page.getByRole('textbox', { name: /^Subject/ }).fill(LEAK.title);
  await page.getByRole('button', { name: 'Send the request' }).click();
  await expect(page).toHaveURL(`/portal/requests/${LEAK.id}`);
  expect(api.sent(CONFIRM)).toMatchObject([{ version: HEARD.version, request: { title: LEAK.title, description: LEAK.description } }]);
});

test('on a phone a planner starts a suggestion, chooses the asset, corrects a field and makes the work', async ({ page }) => {
  let current = LEAK_DRAFT;
  const change = `PUT ${SUGGESTIONS}/${LEAK_DRAFT.id}`;
  const approve = `POST ${SUGGESTIONS}/${LEAK_DRAFT.id}/approve`;
  const api = server().on({
    [`GET ${SUGGESTIONS}/${LEAK_DRAFT.id}`]: () => current,
    [`GET ${SUGGESTIONS}/${LEAK_DRAFT.id}/preview`]: () => ({ ...PREVIEW, needsChoice: current.needsChoice }),
    [change]: () => {
      current = CHOSEN;
      return current;
    },
    [approve]: () => ({
      ...CHOSEN, state: 'Approved',
      decision: {
        isApproved: true, workOrder: { id: PUMP_CHECK.id, number: PUMP_CHECK.number }, isExistingWork: false, reason: null, changes: ['title'],
        decidedByName: 'Bora Kaya', decidedAt: '2026-12-30T10:00:00Z',
      },
    }),
  });
  await open(page, '/suggestions/new', api);
  await page.getByRole('combobox', { name: /^Site/ }).click();
  await page.getByRole('option', { name: SITE.name }).click();
  await page.getByRole('textbox', { name: /^What has to be done/ }).fill(LEAK_DRAFT.source.text);
  await expectUsable(page);
  await page.getByRole('button', { name: 'Suggest work' }).click();

  await expect(page).toHaveURL(`/suggestions/${LEAK_DRAFT.id}`);
  await expect(page.getByText('A machine drafted this')).toBeVisible();
  await expect(page.getByRole('button', { name: 'Approve and make the work' })).toBeDisabled();
  await expectUsable(page);
  await page.getByRole('radio', { name: new RegExp(`^${TWIN.code} `) }).press('Space');
  await page.getByRole('button', { name: 'Save this choice' }).click();
  await expect(page.getByRole('button', { name: 'Approve and make the work' })).toBeEnabled();

  await page.getByRole('link', { name: 'Correct the fields' }).click();
  await page.getByRole('textbox', { name: /^Subject/ }).fill('Replace the seal');
  await expectUsable(page);
  await page.getByRole('button', { name: 'Save' }).click();
  await expect(page).toHaveURL(`/suggestions/${LEAK_DRAFT.id}`);

  await page.getByRole('button', { name: 'Approve and make the work' }).click();
  const dialog = page.getByRole('dialog');
  await expect(dialog.getByText('Nobody is assigned unless you choose a person here.')).toBeVisible();
  await expectUsable(page);
  await dialog.getByRole('button', { name: 'Approve and make the work' }).click();
  await expect(page).toHaveURL(`/work-orders/${PUMP_CHECK.id}`);
  expect(api.sent(change)).toMatchObject([{ version: LEAK_DRAFT.version, assetId: TWIN.id, isAssetDecided: true }, { title: 'Replace the seal' }]);
  expect(api.sent(approve)).toEqual([{ version: CHOSEN.version }]);
});
