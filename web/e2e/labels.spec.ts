import { readFileSync } from 'node:fs';
import { expect, test, type Page } from '@playwright/test';
import { BOOSTER } from '../test/assets';
import { problem } from '../test/fakeApi';
import { LABEL_CODE } from '../test/labels';
import { BUILDING, SITE } from '../test/locations';
import { account, NORTH, WHOLE_ORGANIZATION } from '../test/people';
import { LEAK } from '../test/requests';
import { WATER } from '../test/workCatalog';
import { NARROW_SCREEN, expectAccessible, expectNoSidewaysScroll, open, server } from './app';

// Leads to https://fm.example.test/q/K7M2P9XQ4T.
const QR_CODE = `data:image/svg+xml;base64,${readFileSync(new URL('label-qr.svg', import.meta.url)).toString('base64')}`;
const CADDYFILE = readFileSync(new URL('../../deploy/Caddyfile', import.meta.url), 'utf8');
const ASSET_PAGE = `/assets/${BOOSTER.id}`;

/** A camera that sees the label. */
const showToCamera = (page: Page, picture: string) => page.addInitScript((source) => {
  const canvas = Object.assign(document.createElement('canvas'), { width: 640, height: 480 });
  const image = Object.assign(new Image(), { src: source });
  const draw = () => {
    const paper = canvas.getContext('2d');
    if (paper) {
      paper.fillStyle = 'white';
      paper.fillRect(0, 0, 640, 480);
      paper.drawImage(image, 160, 80, 320, 320);
    }
    requestAnimationFrame(draw);
  };
  Object.defineProperty(navigator, 'mediaDevices', {
    value: {
      getUserMedia: () => {
        draw();
        return Promise.resolve(canvas.captureStream());
      },
      enumerateDevices: () => Promise.resolve([]),
    },
  });
}, picture);

const headerOf = (name: string) => new RegExp(`${name} "([^"]+)"`).exec(CADDYFILE)?.[1] ?? '';

/** Sends the page with the rules of the gateway, which decide about the camera and the worker that reads the pictures. */
const applyGatewayRules = (page: Page) => page.route('**/scan', async (route) => {
  const response = await route.fetch();
  const rules = Object.fromEntries(['Content-Security-Policy', 'Permissions-Policy'].map((name) => [name, headerOf(name)]));
  await route.fulfill({ response, headers: { ...response.headers(), ...rules } });
});

const refuseCamera = (page: Page) => page.addInitScript(() => {
  Object.defineProperty(navigator, 'mediaDevices', {
    value: {
      getUserMedia: () => Promise.reject(new DOMException('Permission denied', 'NotAllowedError')),
      enumerateDevices: () => Promise.resolve([]),
    },
  });
});

test('the camera reads a label and opens its asset', async ({ page }) => {
  await showToCamera(page, QR_CODE);
  await applyGatewayRules(page);
  await open(page, '/scan', server());
  // Only Chromium tells whether the page may use the camera.
  const isAllowed = await page.evaluate(() => (document as { featurePolicy?: { allowsFeature: (name: string) => boolean } }).featurePolicy?.allowsFeature('camera'));
  expect(isAllowed).not.toBe(false);

  await page.getByRole('button', { name: 'Start the camera' }).click();

  await expect(page).toHaveURL(ASSET_PAGE);
});

test('without permission for the camera the code is typed with the keyboard', async ({ page }) => {
  await refuseCamera(page);
  await open(page, '/scan', server());

  await page.getByRole('button', { name: 'Start the camera' }).click();
  await expect(page.getByText(/^The camera cannot be used/)).toBeVisible();
  await expectAccessible(page);
  await page.getByLabel(/^Code of the label/).fill('k7m2p 9xq4t');
  await page.keyboard.press('Enter');

  await expect(page).toHaveURL(ASSET_PAGE);
});

test('a person who scans a label signs in first and then sees the asset', async ({ page }) => {
  let isSignedIn = false;
  const person = account({ permissions: WHOLE_ORGANIZATION });
  const api = server().on({
    'GET /me': () => (isSignedIn ? person : problem(401, 'auth.required')),
    'POST /auth/local/sign-in': () => {
      isSignedIn = true;
      return undefined;
    },
  });
  await open(page, `/q/${LABEL_CODE}`, api);

  await page.getByRole('textbox', { name: /organization/i }).fill('north');
  await page.getByRole('textbox', { name: /email/i }).fill('ada@north.test');
  await page.keyboard.press('Enter');
  await page.getByLabel(/^Password/).fill('a long enough password');
  await page.keyboard.press('Enter');

  await expect(page).toHaveURL(ASSET_PAGE);
});

test('only the label is printed', async ({ page }) => {
  await open(page, `${ASSET_PAGE}/label`, server());
  const printed = page.getByTestId('printed-label');
  await expect(page.getByRole('button', { name: 'Print' })).toBeVisible();
  await expect(printed).toBeHidden();

  await page.emulateMedia({ media: 'print' });

  await expect(printed).toBeVisible();
  await expect(page.getByRole('button', { name: 'Print' })).toBeHidden();
});

test('the label of a building is printed, and its address leads on a phone to a report without an asset', async ({ page }) => {
  const send = `POST /orgs/${NORTH.id}/requests`;
  const api = server().on({
    [`GET /labels/${LABEL_CODE}/target`]: () => ({ kind: 'Location', id: BUILDING.id, isActive: true, facilityId: SITE.id }),
    [send]: () => Response.json(LEAK, { status: 201 }),
  });
  await page.setViewportSize(NARROW_SCREEN);
  await open(page, `/locations/${BUILDING.id}/label`, api);
  await expect(page.getByRole('img', { name: `Label of ${BUILDING.name}` })).toBeVisible();
  await page.emulateMedia({ media: 'print' });
  await expect(page.getByTestId('printed-label')).toBeVisible();
  await expect(page.getByRole('button', { name: 'Print' })).toBeHidden();
  await page.emulateMedia({ media: 'screen' });

  await page.goto(`/q/${LABEL_CODE}`);
  await expect(page).toHaveURL(`/locations/${BUILDING.id}`);
  await page.getByRole('button', { name: `Actions for ${BUILDING.name}` }).click();
  await page.getByRole('menuitem', { name: 'Report a problem' }).click();
  await expect(page.getByRole('button', { name: new RegExp(`${SITE.name} › ${BUILDING.name}`) })).toBeVisible();
  await page.getByRole('combobox', { name: /^Category/ }).click();
  await page.getByRole('option', { name: WATER.name }).click();
  await page.getByRole('textbox', { name: /^Subject/ }).fill(LEAK.title);
  await page.getByRole('textbox', { name: /^Description/ }).fill(LEAK.description);
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
  await page.getByRole('button', { name: 'Send the request' }).click();

  await expect(page).toHaveURL(`/portal/requests/${LEAK.id}`);
  expect(api.sent(send)).toEqual([{
    facilityId: SITE.id, locationId: BUILDING.id, assetId: null, categoryId: WATER.id, title: LEAK.title, description: LEAK.description,
  }]);
});
