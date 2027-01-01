import { expect, test } from '@playwright/test';
import { problem } from '../test/fakeApi';
import { BY_PHONE, CODE, DENIZ, PHONE } from '../test/invitations';
import { SITE } from '../test/locations';
import { NORTH } from '../test/people';
import { NARROW_SCREEN, expectAccessible, expectNoSidewaysScroll, open, server } from './app';

const ADD = `POST /orgs/${NORTH.id}/invitations`;
const ACCEPT = 'POST /invitations/accept';

test('a person is invited on a phone, and Escape does not lose the choice', async ({ page }) => {
  await page.setViewportSize(NARROW_SCREEN);
  const api = server().on({ [ADD]: () => DENIZ });
  await open(page, '/admin/invitations', api);
  await page.getByRole('button', { name: 'Invite a person' }).click();
  const dialog = page.getByRole('dialog', { name: 'Invite a person' });
  await dialog.getByRole('textbox', { name: /^Email address/ }).fill(DENIZ.email);
  await dialog.getByRole('button', { name: 'Save' }).click();
  await expect(dialog.getByText('Choose at least one role.')).toBeVisible();
  await expectAccessible(page);
  await dialog.getByRole('combobox', { name: /^Planner/ }).click();
  await page.getByRole('option', { name: SITE.name }).click();
  await page.keyboard.press('Escape');
  await page.keyboard.press('Escape');
  await page.getByRole('alertdialog').getByRole('button', { name: 'Keep editing' }).click();
  await expect(dialog).toBeVisible();
  await expectNoSidewaysScroll(page);
  await dialog.getByRole('button', { name: 'Save' }).click();
  await expect(dialog).toBeHidden();
  await expect(page.getByText(`An email with the link is on its way to ${DENIZ.email}.`)).toBeVisible();
  expect(api.sent(ADD)).toEqual([{ email: DENIZ.email, grants: [{ role: 'Planner', facilityId: SITE.id }] }]);
});

test('the code of an invitation is in no address that a server sees', async ({ page }) => {
  const addresses: string[] = [];
  page.on('request', (request) => addresses.push(request.url(), request.headers().referer ?? ''));
  const api = server().on({ 'GET /me': problem(401, 'auth.required'), [ACCEPT]: () => problem(400, 'invitation.invalid') });
  await open(page, `/invitations/accept#code=${CODE}`, api);
  await page.getByRole('textbox', { name: /^Your name/ }).fill('Deniz Ak');
  await page.getByLabel(/^Password/).fill('a new long password');
  await page.keyboard.press('Enter');
  await expect(page.getByText('This invitation is not valid any more. Ask for a new one.')).toBeVisible();
  await page.getByRole('link', { name: 'I already have an account' }).click();
  await expect(page.getByRole('textbox', { name: /Organization/ })).toBeVisible();
  // Chromium leaves the part behind the # out of a request address only on the wire.
  expect(addresses.map((address) => address.split('#')[0]).filter((address) => address?.includes(CODE))).toEqual([]);
  expect(api.sent(ACCEPT)).toEqual([{ code: CODE, displayName: 'Deniz Ak', password: 'a new long password' }]);
});

test('a person is invited by a typed number after the contacts of the phone were refused', async ({ page }) => {
  await page.setViewportSize(NARROW_SCREEN);
  await page.addInitScript(() => {
    const select = () => Promise.reject(new DOMException('Refused', 'NotAllowedError'));
    Object.defineProperty(navigator, 'contacts', { configurable: true, value: { select } });
  });
  const api = server().on({ [ADD]: () => BY_PHONE });
  await open(page, '/admin/invitations', api);
  await page.getByRole('button', { name: 'Invite a person' }).click();
  const dialog = page.getByRole('dialog', { name: 'Invite a person' });
  await dialog.getByRole('radio', { name: 'Text message' }).check();
  await dialog.getByRole('button', { name: 'Choose from my contacts' }).click();
  await expect(dialog.getByText('Your contacts cannot be opened. Type the number.')).toBeVisible();
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
  await dialog.getByRole('textbox', { name: /^Phone number/ }).fill(PHONE);
  await dialog.getByRole('combobox', { name: /^Planner/ }).click();
  await page.getByRole('option', { name: SITE.name }).click();
  await page.keyboard.press('Escape');
  await dialog.getByRole('button', { name: 'Save' }).click();
  await expect(dialog).toBeHidden();
  await expect(page.getByText(`A text message with the link is on its way to ${PHONE}.`)).toBeVisible();
  expect(api.sent(ADD)).toEqual([{ email: '', phone: PHONE, grants: [{ role: 'Planner', facilityId: SITE.id }] }]);
});
