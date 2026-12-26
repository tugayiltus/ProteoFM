import { expect, test, type Page } from '@playwright/test';
import { problem } from '../test/fakeApi';
import { CREATED_GUEST_LINK, GUEST_CODE, GUEST_POS, GUEST_RECEIPT, OFFERED, TRACKING_KEY } from '../test/guests';
import { SITE } from '../test/locations';
import { NORTH } from '../test/people';
import { DEVICE, FAULT_TYPE, NO_POWER } from '../test/requestCatalog';
import { expectAccessible, expectNoSidewaysScroll, open, server } from './app';

/** The width at which a page still has to work without scrolling sideways. */
const SMALLEST = { width: 320, height: 640 };
const CREATE = 'POST /guest/requests';
const NOBODY = { 'GET /me': problem(401, 'auth.required') };
/** More steps than the page has places that take the focus. */
const MOST_TABS = 60;

/** Goes on with the key that people without a mouse use, until this element has the focus. */
async function tabTo(page: Page, role: 'button' | 'link' | 'radio' | 'textbox', name: RegExp) {
  const target = page.getByRole(role, { name });
  await expect(target).toBeVisible();
  for (let count = 0; count < MOST_TABS; count++) {
    if (await target.evaluate((element) => element === document.activeElement)) {
      return;
    }

    await page.keyboard.press('Tab');
  }

  throw new Error(`The keyboard does not reach ${String(name)}`);
}

test('a guest sends a request on the smallest phone with the keyboard only, and no address holds the code', async ({ page }) => {
  await page.setViewportSize(SMALLEST);
  const addresses: string[] = [];
  page.on('request', (request) => addresses.push(request.url(), request.headers().referer ?? ''));
  const api = server().on({ ...NOBODY, [CREATE]: () => Response.json(GUEST_RECEIPT, { status: 201 }) });
  await open(page, `/guest/requests/new#code=${GUEST_CODE}`, api);
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);

  await tabTo(page, 'button', new RegExp(GUEST_POS.title));
  await page.keyboard.press('Enter');
  await expect(page.getByRole('heading', { name: GUEST_POS.title })).toBeFocused();
  await tabTo(page, 'textbox', /^Description/);
  await page.keyboard.type('It stays dark.');
  await tabTo(page, 'textbox', /^Device number/);
  await page.keyboard.type('POS-17');
  await tabTo(page, 'radio', new RegExp(NO_POWER.label));
  await page.keyboard.press('Space');
  await expect(page.getByRole('radio', { name: NO_POWER.label })).toBeChecked();
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
  await tabTo(page, 'button', /^Continue/);
  await page.keyboard.press('Enter');

  await expect(page.getByRole('heading', { name: 'Check your request' })).toBeFocused();
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
  await tabTo(page, 'button', /^Send the request/);
  await page.keyboard.press('Enter');

  await expect(page.getByRole('heading', { name: 'Your request has arrived' })).toBeFocused();
  await expect(page.getByRole('textbox', { name: 'Address of your request' })).toHaveValue(new RegExp(`/guest/requests/status#key=${TRACKING_KEY}$`));
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
  await tabTo(page, 'link', /^See the state/);
  await page.keyboard.press('Enter');
  await expect(page.getByText('In progress')).toBeVisible();
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);

  expect(api.sent(CREATE)).toHaveLength(1);
  expect(api.sent(CREATE)[0]).toMatchObject({
    code: GUEST_CODE, definitionVersionId: GUEST_POS.versionId, description: 'It stays dark.',
    answers: [{ fieldId: DEVICE.id, text: 'POS-17' }, { fieldId: FAULT_TYPE.id, optionIds: [NO_POWER.id] }],
  });
  // Chromium leaves the part behind the # out of a request address only on the wire.
  expect(addresses.map((address) => address.split('#')[0]).filter((address) => /3C3C|4D4D/.test(address ?? ''))).toEqual([]);
});

test('a guest chooses the language without an account, and it stays for the state of the request', async ({ page }) => {
  await page.setViewportSize(SMALLEST);
  const api = server().on(NOBODY);
  await open(page, `/guest/requests/new#code=${GUEST_CODE}`, api);
  await page.getByRole('combobox', { name: 'Language' }).click();
  await page.getByRole('option', { name: 'Türkçe' }).click();
  await expect(page.getByRole('heading', { level: 1, name: 'Talep gönder' })).toBeVisible();
  await expect(page.locator('html')).toHaveAttribute('lang', 'tr');
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);

  await page.goto('about:blank');
  await page.goto(`/guest/requests/status#key=${TRACKING_KEY}`);
  await expect(page.getByRole('heading', { level: 1, name: 'Talebiniz' })).toBeVisible();
  // Nobody is signed in, so nothing is saved for a person.
  expect(api.sent('PUT /profile/language')).toEqual([]);
});

test('a link for guests is made on a phone and its QR code is drawn', async ({ page }) => {
  await page.setViewportSize(SMALLEST);
  const add = `POST /orgs/${NORTH.id}/guest-links`;
  const api = server().on({ [add]: () => CREATED_GUEST_LINK, [`GET /orgs/${NORTH.id}/guest-links/services`]: () => OFFERED });
  await open(page, '/admin/guest-links', api);
  await page.getByRole('button', { name: 'Create a link' }).click();
  const dialog = page.getByRole('dialog', { name: 'Create a link' });
  await dialog.getByRole('button', { name: /^Site/ }).click();
  await page.getByRole('option', { name: SITE.name }).click();
  await dialog.getByRole('checkbox', { name: 'POS fault' }).click();
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
  await dialog.getByRole('button', { name: 'Save' }).click();
  await expect(dialog).toBeHidden();
  const image = page.getByRole('img', { name: 'QR code of the link' });
  await expect(image).toBeVisible();
  expect(await image.evaluate((element: HTMLImageElement) => element.decode().then(() => element.naturalWidth))).toBeGreaterThan(0);
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
  expect(api.sent(add)).toEqual([{ facilityId: SITE.id, locationId: null, definitionIds: [OFFERED[0]?.id], validDays: null }]);
});
