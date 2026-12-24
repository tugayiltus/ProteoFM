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
  quietConsole: [async ({ page }, use) => {
    const errors: string[] = [];
    page.on('pageerror', (error) => errors.push(error.message));
    page.on('console', (message) => {
      // Asking who is signed in answers 401 before the sign-in, and the browser reports that as an error.
      if (message.type() === 'error' && !message.text().includes('401')) errors.push(message.text());
    });
    await use(undefined);
    expect(errors).toEqual([]);
  }, { auto: true }],
});

export async function signIn(page: Page, organization: string, secret: string) {
  await page.goto('/profile');
  await page.getByRole('textbox', { name: 'Organization' }).fill(organization);
  await page.getByRole('textbox', { name: 'Email address' }).fill(administrator(organization));
  await page.getByRole('button', { name: 'Continue' }).click();
  await page.getByLabel(/^Password/).fill(secret);
  await page.getByRole('button', { name: 'Sign in' }).click();
  await expect(page).toHaveURL(/\/profile$/);
}
