import { readFileSync } from 'node:fs';
import { expect, test, type Locator, type Page } from '@playwright/test';
import { expectAccessible, expectNoSidewaysScroll, open, server } from './app';

const PAGE = '/trial/evidence';
const NARROW = { width: 360, height: 740 };
const CAMERA = 'SecretCamera';
/** EXIF: turn the picture a quarter to the right to see it upright. */
const TURNED = 6;
const RAW = { width: 1200, height: 800 };
const POLICY = /Content-Security-Policy "([^"]+)"/.exec(readFileSync(new URL('../../deploy/Caddyfile', import.meta.url), 'utf8'))?.[1] ?? '';

test.use({ viewport: NARROW, hasTouch: true });

/** The part of a JPEG that tells the turn of the picture and the camera. */
function cameraData() {
  const make = Buffer.from(`${CAMERA}\0`);
  const fields = Buffer.alloc(38);
  fields.write('II*\0', 0, 'latin1');
  fields.writeUInt32LE(8, 4);
  fields.writeUInt16LE(2, 8);
  // The maker of the camera: a text that lies behind the fields.
  fields.writeUInt16LE(0x010f, 10);
  fields.writeUInt16LE(2, 12);
  fields.writeUInt32LE(make.length, 14);
  fields.writeUInt32LE(fields.length, 18);
  // The turn of the picture: a number.
  fields.writeUInt16LE(0x0112, 22);
  fields.writeUInt16LE(3, 24);
  fields.writeUInt32LE(1, 26);
  fields.writeUInt16LE(TURNED, 30);
  const body = Buffer.concat([Buffer.from('Exif\0\0', 'latin1'), fields, make]);
  const head = Buffer.from([0xff, 0xe1, 0, 0]);
  head.writeUInt16BE(body.length + 2, 2);
  return Buffer.concat([head, body]);
}

/** A photo of a phone that was held upright: its points lie on the side, green at the top and white at the bottom. */
async function turnedPhoto(page: Page) {
  const address = await page.evaluate(({ width, height }) => {
    const canvas = Object.assign(document.createElement('canvas'), { width, height });
    const paper = canvas.getContext('2d');
    if (paper) {
      paper.fillStyle = 'white';
      paper.fillRect(0, 0, width, height);
      paper.fillStyle = 'green';
      paper.fillRect(0, 0, width / 2, height);
    }

    return canvas.toDataURL('image/jpeg');
  }, RAW);
  const plain = Buffer.from(address.split(',')[1] ?? '', 'base64');
  return Buffer.concat([plain.subarray(0, 2), cameraData(), plain.subarray(2)]);
}

/** The size of a picture and the colors at the given places of it. */
const look = (page: Page, file: Buffer, type: string, places: [number, number][]) => page.evaluate(async ({ address, spots }) => {
  const picture = Object.assign(new Image(), { src: address });
  await picture.decode();
  const { naturalWidth: width, naturalHeight: height } = picture;
  const paper = Object.assign(document.createElement('canvas'), { width, height }).getContext('2d');
  paper?.drawImage(picture, 0, 0);
  const colors = spots.map(([x, y]) => [...paper?.getImageData(Math.round(x * width), Math.round(y * height), 1, 1).data ?? []].slice(0, 3));
  return { width, height, colors };
}, { address: `data:${type};base64,${file.toString('base64')}`, spots: places });

/** Draws with a finger. Only Chromium lets a test move one, so WebKit draws with the mouse. */
async function draw(page: Page, field: Locator, from: [number, number], to: [number, number]) {
  await field.scrollIntoViewIfNeeded();
  const box = await field.boundingBox();
  if (!box) {
    throw new Error('The field is not on the page.');
  }

  const at = ([x, y]: [number, number]) => ({ x: box.x + x * box.width, y: box.y + y * box.height });
  const [start, middle, end] = [at(from), at([(from[0] + to[0]) / 2, (from[1] + to[1]) / 2]), at(to)];
  if (page.context().browser()?.browserType().name() === 'chromium') {
    const session = await page.context().newCDPSession(page);
    await session.send('Input.dispatchTouchEvent', { type: 'touchStart', touchPoints: [start] });
    await session.send('Input.dispatchTouchEvent', { type: 'touchMove', touchPoints: [middle] });
    await session.send('Input.dispatchTouchEvent', { type: 'touchMove', touchPoints: [end] });
    await session.send('Input.dispatchTouchEvent', { type: 'touchEnd', touchPoints: [] });
    await session.detach();
  } else {
    await page.mouse.move(start.x, start.y);
    await page.mouse.down();
    await page.mouse.move(middle.x, middle.y);
    await page.mouse.move(end.x, end.y);
    await page.mouse.up();
  }
}

async function saved(page: Page, button: string) {
  const [download] = await Promise.all([page.waitForEvent('download'), page.getByRole('button', { name: button }).click()]);
  return { name: download.suggestedFilename(), file: readFileSync(await download.path()) };
}

/** The page with the rules of the gateway, which decide what a picture may be loaded from. */
async function openPage(page: Page) {
  expect(POLICY).toContain('img-src');
  await page.route(`**${PAGE}`, async (route) => {
    const response = await route.fetch();
    await route.fulfill({ response, headers: { ...response.headers(), 'Content-Security-Policy': POLICY } });
  });
  await open(page, PAGE, server());
}

async function expectFits(page: Page) {
  for (const colorScheme of ['light', 'dark'] as const) {
    await page.emulateMedia({ colorScheme, reducedMotion: 'reduce' });
    await expectAccessible(page);
  }

  await expectNoSidewaysScroll(page);
}

/** The same as 200% text in the settings of the browser, and a page that is read from the right. */
async function expectFitsLargeAndMirrored(page: Page) {
  await page.evaluate(() => {
    document.documentElement.style.fontSize = '200%';
    document.documentElement.dir = 'rtl';
  });
  await expectNoSidewaysScroll(page);
}

test('a turned photo stands upright, takes marks from a finger and from the keyboard, and the new file keeps no camera data', async ({ page }) => {
  await openPage(page);
  const original = await turnedPhoto(page);
  expect(original.includes(CAMERA)).toBe(true);
  await page.locator('input[type=file]').setInputFiles({ name: 'pump.jpg', mimeType: 'image/jpeg', buffer: original });
  const photo = page.getByRole('img', { name: 'Photo pump.jpg' });
  await expect(photo).toBeVisible();
  const box = await photo.boundingBox();
  expect((box?.height ?? 0) / (box?.width ?? 1)).toBeCloseTo(RAW.width / RAW.height, 1);

  await page.getByRole('button', { name: 'Arrow', exact: true }).click();
  await draw(page, page.getByTestId('photo-surface'), [0.2, 0.2], [0.8, 0.2]);
  await expect(page.getByText('Red, from top left to top right')).toBeVisible();

  await page.getByRole('button', { name: 'Line', exact: true }).focus();
  await page.keyboard.press('Enter');
  await page.getByRole('button', { name: 'Blue' }).focus();
  await page.keyboard.press('Enter');
  await page.getByRole('button', { name: 'Place in the middle' }).focus();
  await page.keyboard.press('Enter');
  const move = page.getByRole('button', { name: 'Move: Line 2' });
  await expect(move).toBeFocused();
  for (let step = 0; step < 10; step++) {
    await page.keyboard.press('ArrowDown');
  }
  await expect(page.getByText('Blue, from bottom left to bottom right')).toBeVisible();
  await expectFits(page);

  const { name, file } = await saved(page, 'Save the photo');
  expect(name).toBe('pump-marked.jpg');
  expect(file.includes(CAMERA)).toBe(false);
  expect(file.includes('Exif')).toBe(false);
  const { width, height, colors } = await look(page, file, 'image/jpeg', [[0.5, 0.05], [0.4, 0.2], [0.5, 0.7], [0.5, 0.95]]);
  expect({ width, height }).toEqual({ width: RAW.height, height: RAW.width });
  const [top, arrow, line, bottom] = colors.map(([red = 0, green = 0, blue = 0]) => ({ red, green, blue }));
  expect(top?.green).toBeGreaterThan(100);
  expect(top?.red).toBeLessThan(40);
  expect(arrow?.red).toBeGreaterThan(150);
  expect(arrow?.green).toBeLessThan(100);
  expect(line?.blue).toBeGreaterThan(150);
  expect(line?.red).toBeLessThan(100);
  expect(Math.min(bottom?.red ?? 0, bottom?.green ?? 0, bottom?.blue ?? 0)).toBeGreaterThan(240);

  await page.getByRole('button', { name: 'Delete: Line 2' }).focus();
  await page.keyboard.press('Enter');
  await expect(move).toHaveCount(0);
  await expect(page.getByRole('button', { name: 'Undo' }).first()).toBeFocused();
  await expectFitsLargeAndMirrored(page);
});

test('a signature is drawn or typed, and only one that counts is given back', async ({ page }) => {
  await openPage(page);
  const field = page.getByRole('img', { name: /^Signature field/ });
  await field.click();
  await expect(page.getByText('This is too short for a signature.')).toBeVisible();
  await expect(page.getByText('Not signed')).toBeVisible();
  await draw(page, field, [0.1, 0.25], [0.9, 0.75]);
  await expect(page.getByText('Signed with a drawing')).toBeVisible();
  await expectFits(page);

  // The page is dark now. The picture stays black on white.
  const { name, file } = await saved(page, 'Save the signature');
  expect(name).toBe('signature.png');
  expect(await look(page, file, 'image/png', [[0.02, 0.02], [0.3, 0.375]])).toEqual({
    width: 1000, height: 400, colors: [[255, 255, 255], [0, 0, 0]],
  });

  await page.getByRole('button', { name: 'Clear' }).focus();
  await page.keyboard.press('Enter');
  await expect(page.getByText('Not signed')).toBeVisible();
  await page.getByRole('button', { name: 'Type the name' }).focus();
  await page.keyboard.press('Enter');
  await page.getByRole('textbox', { name: 'Full name' }).focus();
  await page.keyboard.type('Ece Kaya');
  await expect(page.getByText('Signed by Ece Kaya')).toBeVisible();
  const typed = await saved(page, 'Save the signature');
  expect(typed.name).toBe('signature-typed.png');
  const along = Array.from({ length: 200 }, (_, index): [number, number] => [0.3 + index * 0.002, 0.5]);
  const { width, height, colors } = await look(page, typed.file, 'image/png', [[0.02, 0.02], ...along]);
  expect([width, height]).toEqual([1000, 400]);
  expect(colors[0]).toEqual([255, 255, 255]);
  expect(colors).toContainEqual([0, 0, 0]);
  await expectFits(page);
  await expectFitsLargeAndMirrored(page);
});
