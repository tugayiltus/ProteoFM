import { expect, test, type Page } from '@playwright/test';
import type { Handler } from '../test/fakeApi';
import { conditionAnswers, DEVICE_PLACE, LIVE_PICTURE, NEAR_SITE, openCondition, placed, PRESSURE, READ_PLAN, SIGN } from '../test/fieldRules';
import { PHOTO } from '../test/files';
import { NORTH } from '../test/people';
import { JOB } from '../test/workOrders';
import { expectAccessible, expectNoSidewaysScroll, open, server } from './app';

const PHONE = { width: 360, height: 740 };
const WORK = `/orgs/${NORTH.id}/work-orders/${JOB.id}`;
const PAGE = `/field/my-jobs/${JOB.id}`;
const FILES = `POST ${WORK}/files`;

type Answer = 'allowed' | 'refused';

/** A camera that shows a drawing, or one that the person refuses. Both browsers get the same, because WebKit has no fake camera. */
const giveCamera = (page: Page, answer: Answer) => page.addInitScript((given) => {
  const getUserMedia = () => {
    if (given === 'refused') {
      return Promise.reject(new DOMException('Refused', 'NotAllowedError'));
    }

    const canvas = document.createElement('canvas');
    canvas.width = 320;
    canvas.height = 240;
    const paper = canvas.getContext('2d');
    // A picture without changes sends no frames, so the camera keeps moving.
    let step = 0;
    setInterval(() => {
      if (paper) {
        step += 1;
        paper.fillStyle = step % 2 === 0 ? 'teal' : 'navy';
        paper.fillRect(0, 0, canvas.width, canvas.height);
      }
    }, 50);
    return Promise.resolve(canvas.captureStream(20));
  };
  Object.defineProperty(navigator, 'mediaDevices', { configurable: true, value: { getUserMedia } });
}, answer);

/** A device that measures the same place each time, and counts how often it was asked. */
const givePlace = (page: Page) => page.addInitScript((coords) => {
  const asked = { count: 0 };
  const getCurrentPosition = (found: (position: object) => void) => {
    asked.count += 1;
    found({ coords, timestamp: Date.now() });
  };
  Object.defineProperty(navigator, 'geolocation', { configurable: true, value: { getCurrentPosition, asked } });
}, DEVICE_PLACE);

const timesAsked = (page: Page) => page.evaluate(() => (navigator.geolocation as unknown as { asked: { count: number } }).asked.count);

const withConditions = (...given: Parameters<typeof conditionAnswers> extends [string, ...infer Rest] ? Rest : never) => (
  server().on({ [FILES]: PHOTO, ...conditionAnswers(WORK, ...given) } satisfies Record<string, Handler | object>)
);

const conditionOf = (page: Page, name: string) => page.getByRole('group', { name, exact: true });

const expectUsable = async (page: Page) => {
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
};

test.beforeEach(async ({ page }) => {
  await page.setViewportSize(PHONE);
});

test('on a phone a refused camera is never a success', async ({ page }) => {
  await giveCamera(page, 'refused');
  const api = withConditions([LIVE_PICTURE]);
  await open(page, PAGE, api);
  const picture = conditionOf(page, 'Picture with the camera');
  await picture.getByRole('button', { name: 'Open the camera' }).click();
  await expect(picture.getByRole('alert')).toContainText('The browser may not use the camera.');
  await expect(picture.getByText('Still open')).toBeVisible();
  await expect(picture.getByText('Fulfilled')).toBeHidden();
  expect(api.sent(FILES)).toEqual([]);
  await expectUsable(page);
});

test('on a phone a picture is taken with the camera', async ({ page }) => {
  await giveCamera(page, 'allowed');
  const api = withConditions([LIVE_PICTURE]);
  await open(page, PAGE, api);
  const picture = conditionOf(page, 'Picture with the camera');
  await picture.getByRole('button', { name: 'Open the camera' }).click();
  await expect(picture.getByRole('button', { name: 'Take the picture' })).toBeEnabled();
  await expectUsable(page);
  await picture.getByRole('button', { name: 'Take the picture' }).click();
  await expect(picture.getByText('Fulfilled')).toBeVisible();
  await expect(picture.getByText(/The app cannot prove where it comes from\.$/)).toBeVisible();
  expect(api.sent(`POST ${WORK}/field-conditions/${LIVE_PICTURE.id}/proof`)).toEqual([{ fileId: PHOTO.id, origin: 'Camera' }]);
  await expectUsable(page);
});

test('on a phone an uncertain place asks for another measurement, and nothing is measured before the press', async ({ page }) => {
  await givePlace(page);
  await open(page, PAGE, withConditions([NEAR_SITE], placed('Uncertain', 295, 20)));
  const place = conditionOf(page, 'Being at the place');
  await expect(place.getByText('Still open')).toBeVisible();
  expect(await timesAsked(page)).toBe(0);
  await place.getByRole('button', { name: 'Confirm my place' }).click();
  await expect(place.getByText('Not certain', { exact: true })).toBeVisible();
  await expect(place.getByText('Your place is not certain. Measure again or ask for a review.')).toBeVisible();
  await expect(place.getByRole('button', { name: 'Measure again' })).toBeVisible();
  expect(await timesAsked(page)).toBe(1);
  await expectUsable(page);
});

test('on a phone the reporting person signs, and the conditions stay readable', async ({ page }) => {
  const api = withConditions([READ_PLAN, SIGN, PRESSURE, openCondition('f409', { stage: 'HandIn', kind: 'Evidence', refusal: 'field_rule.evidence_required' })]);
  await open(page, PAGE, api);
  const signature = conditionOf(page, 'Signature of the reporting person');
  await expect(signature.getByText('Still open')).toBeVisible();
  await expectUsable(page);
  await signature.getByRole('button', { name: 'Get the signature' }).click();
  const dialog = page.getByRole('dialog', { name: 'Get the signature' });
  await dialog.getByRole('button', { name: 'Type the name' }).click();
  await dialog.getByRole('textbox', { name: 'Full name' }).fill('Ece Arslan');
  await expectAccessible(page);
  await dialog.getByRole('button', { name: 'Save' }).click();
  await expect(signature.getByText('Fulfilled')).toBeVisible();
  expect(api.sent(FILES)).toHaveLength(1);
});
