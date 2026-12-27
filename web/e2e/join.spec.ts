import { expect, test } from '@playwright/test';
import { problem } from '../test/fakeApi';
import { CREATED, LINK_CODE, PROOF_CODE } from '../test/joining';
import { SITE } from '../test/locations';
import { NORTH } from '../test/people';
import { NARROW_SCREEN, expectAccessible, expectNoSidewaysScroll, open, server } from './app';

const ADD_LINK = `POST /orgs/${NORTH.id}/join-links`;

test('a link is made on a phone and its QR code is drawn', async ({ page }) => {
  await page.setViewportSize(NARROW_SCREEN);
  const api = server().on({ [ADD_LINK]: () => CREATED });
  await open(page, '/admin/join-requests', api);
  await page.getByRole('button', { name: 'Create a link' }).click();
  const dialog = page.getByRole('dialog', { name: 'Create a link' });
  await dialog.getByRole('button', { name: /^Site/ }).click();
  await page.getByRole('option', { name: SITE.name }).click();
  await dialog.getByRole('combobox', { name: /^Role/ }).click();
  await page.getByRole('option', { name: 'Requester' }).click();
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
  await dialog.getByRole('button', { name: 'Save' }).click();
  await expect(dialog).toBeHidden();
  const image = page.getByRole('img', { name: 'QR code of the link' });
  await expect(image).toBeVisible();
  expect(await image.evaluate((element: HTMLImageElement) => element.decode().then(() => element.naturalWidth))).toBeGreaterThan(0);
  await expect(page.getByRole('textbox', { name: 'Link' })).toHaveValue(CREATED.address);
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
  expect(api.sent(ADD_LINK)).toEqual([{ facilityId: SITE.id, role: 'Requester', validDays: 7, maxUses: 20 }]);
});

test('a guest joins in two steps, and the codes are in no address that a server sees', async ({ page }) => {
  const addresses: string[] = [];
  page.on('request', (request) => addresses.push(request.url(), request.headers().referer ?? ''));
  const api = server().on({
    'GET /me': problem(401, 'auth.required'), 'POST /join/account': () => undefined, 'POST /join/request': () => undefined,
  });
  await open(page, `/join#code=${LINK_CODE}`, api);
  await page.getByRole('textbox', { name: /^Email address/ }).fill('gul@mail.test');
  await page.keyboard.press('Enter');
  await expect(page.getByText('If this address can be used, an email with a link is on its way to it.')).toBeVisible();
  // The link of the email.
  await page.goto('about:blank');
  await page.goto(`/join/request#code=${PROOF_CODE}`);
  await page.getByRole('textbox', { name: /^Your name/ }).fill('Gül Kaya');
  await page.getByLabel(/^Password/).fill('a new long password');
  await page.keyboard.press('Enter');
  await expect(page.getByText('Your request was sent. You get an email when an administrator approves it.')).toBeVisible();
  await expectAccessible(page);
  // Chromium leaves the part behind the # out of a request address only on the wire.
  expect(addresses.map((address) => address.split('#')[0]).filter((address) => /1A1A|2B2B/.test(address ?? ''))).toEqual([]);
  expect(api.sent('POST /join/request')).toEqual([{ code: PROOF_CODE, displayName: 'Gül Kaya', password: 'a new long password' }]);
});
