import { expect, test, type Page } from '@playwright/test';
import { BOOSTER } from '../test/assets';
import { HEARD, onRecording, TRANSCRIPTS } from '../test/assistance';
import { LEAK } from '../test/requests';
import { WATER } from '../test/workCatalog';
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
