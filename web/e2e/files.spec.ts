import { expect, test } from '@playwright/test';
import { BOOSTER } from '../test/assets';
import { PHOTO, SETTINGS } from '../test/files';
import { administrator, NORTH, WHOLE_ORGANIZATION } from '../test/people';
import { expectAccessible, expectNoSidewaysScroll, open, server } from './app';

const FILES = `/orgs/${NORTH.id}/assets/${BOOSTER.id}/files`;
const SETTINGS_ROUTE = `/orgs/${NORTH.id}/settings`;
const NARROW = { width: 320, height: 700 };
const chosen = (name: string, mimeType: string) => ({ name, mimeType, buffer: Buffer.from('pixels') });

test('a photo is chosen and sent as it is', async ({ page }) => {
  const api = server().on({ [`POST ${FILES}`]: () => PHOTO });
  await open(page, `/assets/${BOOSTER.id}?tab=files`, api);

  await page.locator('input[type=file]').setInputFiles(chosen('boiler room.jpg', 'image/jpeg'));
  await page.getByRole('button', { name: 'Upload' }).focus();
  await page.keyboard.press('Enter');

  await expect(page.getByText('The file is saved.')).toBeVisible();
  // WebKit does not show the test the content of a file. The installation test proves that it arrives.
  const [sent] = api.calls.filter(({ route }) => route === `POST ${FILES}`);
  expect(sent?.query).toBe('name=boiler%20room.jpg');
  expect(sent?.headers.get('Content-Type')).toBe('image/jpeg');
  await expectAccessible(page);
});

test('files before and after a failed check are readable for everybody and fit a phone', async ({ page }) => {
  await page.setViewportSize(NARROW);
  const states = ['Waiting', 'Refused', 'Failed', 'Uncheckable'] as const;
  const items = states.map((scanState, index) => ({ ...PHOTO, id: `${PHOTO.id.slice(0, -1)}${index + 1}`, scanState }));
  await open(page, `/assets/${BOOSTER.id}?tab=files`, server().on({ [`GET ${FILES}`]: () => ({ items, total: items.length }) }));

  await expect(page.getByText(/^Being checked/)).toBeVisible();
  await expect(page.getByRole('link', { name: PHOTO.name })).toHaveCount(0);
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
});

test('a file of another kind is refused before it is sent', async ({ page }) => {
  const api = server();
  await open(page, `/assets/${BOOSTER.id}?tab=files`, api);

  await page.locator('input[type=file]').setInputFiles(chosen('notes.txt', 'text/plain'));

  await expect(page.getByRole('alert').filter({ hasText: 'notes.txt' })).toBeVisible();
  await expect(page.getByRole('button', { name: 'Upload' })).toBeDisabled();
  await expectAccessible(page);
});

test('the logo is drawn in the frame and on the page of the organization', async ({ page }) => {
  const api = server().on({
    'GET /me': administrator({ permissions: WHOLE_ORGANIZATION, logoId: PHOTO.id }),
    [`GET ${SETTINGS_ROUTE}`]: () => ({ ...SETTINGS, logoId: PHOTO.id }),
  });
  await open(page, '/admin/organization', api);

  await expect(page.getByRole('img', { name: 'Current logo' })).toBeVisible();
  const drawn = () => page.locator('img').evaluateAll((all: HTMLImageElement[]) => all.map(({ naturalWidth }) => naturalWidth > 0));
  await expect.poll(drawn).toEqual([true, true]);
  await expectAccessible(page);
  await page.setViewportSize(NARROW);
  await expectNoSidewaysScroll(page);
});
