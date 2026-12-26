import { randomBytes } from 'node:crypto';
import { crc32, deflateSync } from 'node:zlib';
import { expect, test as base, type Page } from '@playwright/test';

function setting(name: string) {
  const value = process.env[name];
  if (!value) throw new Error(`${name} is not set. Run tools/test-deployment.sh.`);
  return value;
}

export const password = setting('PROTEOFM_PASSWORD');
export const mailbox = setting('PROTEOFM_MAILBOX');

/** The first administrator of an organization. Every browser has its own, named after the browser. */
export const administrator = (organization: string) => `admin@${organization}.test`;

/** The signed-in browser of one organization, kept so that a later run can continue after a restart. */
export const sessionFile = (organization: string) => `${setting('PROTEOFM_SESSIONS')}/${organization}.json`;

/** Fails a test when the browser reports an error, such as something the content security policy blocked. */
export const test = base.extend<{ quietConsole: undefined }>({
  quietConsole: [async ({ page, browser }, use) => {
    const errors: string[] = [];
    page.on('pageerror', (error) => errors.push(error.message));
    page.on('console', (message) => {
      // Asking who is signed in answers 401 before the sign-in, and the browser reports that as an error.
      if (message.type() === 'error' && !message.text().includes('401')) errors.push(message.text());
    });
    // Some tests open further windows. There an error can be part of the test, but never a blocked script or address.
    const open = browser.newContext.bind(browser);
    browser.newContext = async (options) => {
      const context = await open(options);
      context.on('console', (message) => {
        if (/content security policy/i.test(message.text())) errors.push(message.text());
      });
      return context;
    };
    await use(undefined);
    browser.newContext = open;
    expect(errors).toEqual([]);
  }, { auto: true }],
});

const PICTURE_SIZE = 800;

/** A colourful picture of about 2 MB, which is more than any other request may have. */
export function picture() {
  const chunk = (type: string, data: Buffer) => {
    const body = Buffer.concat([Buffer.from(type), data]);
    const [length, sum] = [Buffer.alloc(4), Buffer.alloc(4)];
    length.writeUInt32BE(data.length);
    sum.writeUInt32BE(crc32(body));
    return Buffer.concat([length, body, sum]);
  };
  const header = Buffer.alloc(13);
  header.writeUInt32BE(PICTURE_SIZE, 0);
  header.writeUInt32BE(PICTURE_SIZE, 4);
  // Eight bits for each of red, green and blue.
  header.set([8, 2], 8);
  // Every row starts with a zero: its values are written without a filter.
  const rows = Array.from({ length: PICTURE_SIZE }, () => Buffer.concat([Buffer.alloc(1), randomBytes(PICTURE_SIZE * 3)]));
  return Buffer.concat([
    Buffer.from([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]),
    chunk('IHDR', header), chunk('IDAT', deflateSync(Buffer.concat(rows))), chunk('IEND', Buffer.alloc(0)),
  ]);
}

/** A new file opens only after its check, and the page looks for that every few seconds. In milliseconds. */
export const CHECKED = { timeout: 30_000 };

/** The logo in the frame has arrived and the browser can draw it. */
export async function expectLogo(page: Page) {
  const logo = page.getByRole('navigation').first().locator('img');
  await expect(logo).toBeVisible(CHECKED);
  await expect.poll(() => logo.evaluate((image: HTMLImageElement) => image.naturalWidth)).toBeGreaterThan(0);
}

export async function signIn(page: Page, organization: string, secret: string) {
  await page.goto('/profile');
  await page.getByRole('textbox', { name: 'Organization' }).fill(organization);
  await page.getByRole('textbox', { name: 'Email address' }).fill(administrator(organization));
  await page.getByRole('button', { name: 'Continue' }).click();
  await page.getByLabel(/^Password/).fill(secret);
  await page.getByRole('button', { name: 'Sign in' }).click();
  await expect(page).toHaveURL(/\/profile$/);
}
