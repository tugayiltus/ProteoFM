import { expect, test } from '@playwright/test';
import { problem } from '../test/fakeApi';
import { founder, INVITED, OPENED, REGISTRATION_CODE } from '../test/onboarding';
import { NARROW_SCREEN, expectAccessible, expectNoSidewaysScroll, open, server } from './app';

const WIDTHS = [{ name: 'a phone', ...NARROW_SCREEN }, { name: 'a desktop', width: 1280, height: 800 }];

for (const { name, ...size } of WIDTHS) {
  test(`a founder registers, opens one organization and loads the page again on ${name}`, async ({ page }) => {
    await page.setViewportSize(size);
    const attempts = new Set<string | null>();
    const api = server().on({
      'GET /me': problem(401, 'auth.required'),
      'GET /registration': () => ({ isOpen: true }),
      'POST /registration': () => undefined,
      'POST /registration/preview': () => ({ email: 'gul@mail.test', hasAccount: false }),
      'POST /registration/confirm': () => undefined,
      'GET /onboarding': () => founder({ invitations: [INVITED], opened: attempts.size > 0 ? OPENED : null }),
      'POST /onboarding/organizations': () => {
        attempts.add(api.calls.at(-1)?.headers.get('Idempotency-Key') ?? null);
        return Response.json(OPENED, { status: 201 });
      },
    });
    await open(page, '/register', api);
    await page.getByRole('textbox', { name: /^Email address/ }).fill('gul@mail.test');
    await expectAccessible(page);
    await expectNoSidewaysScroll(page);
    await page.keyboard.press('Enter');
    await expect(page.getByText('If this address can be used, an email with a link is on its way to it.')).toBeVisible();
    // The link of the email.
    await page.goto('about:blank');
    await page.goto(`/register/confirm#code=${REGISTRATION_CODE}`);
    await page.getByRole('textbox', { name: /^Your name/ }).fill('Gül Kaya');
    await page.getByLabel(/^Password/).fill('a new long password');
    await expectAccessible(page);
    await expectNoSidewaysScroll(page);
    await page.keyboard.press('Enter');
    const join = page.getByRole('button', { name: 'Join East Hotel' });
    await join.scrollIntoViewIfNeeded();
    await expect(join).toBeInViewport({ ratio: 1 });
    await page.getByRole('textbox', { name: /^Name of the organization/ }).fill('West Clinic');
    await page.getByRole('combobox', { name: /^Field of work/ }).click();
    await page.getByRole('option', { name: 'Healthcare' }).click();
    await page.getByRole('textbox', { name: /^First site/ }).fill('Main building');
    await expectAccessible(page);
    await expectNoSidewaysScroll(page);
    await page.getByRole('button', { name: 'Open the organization' }).click();
    const ready = page.getByText('West Clinic is ready, and you are its administrator.');
    await expect(ready).toBeVisible();
    await page.reload();
    await expect(ready).toBeVisible();
    await expect(page.getByRole('button', { name: 'Open the organization' })).toHaveCount(0);
    await expectAccessible(page);
    await expectNoSidewaysScroll(page);
    expect(attempts.size).toBe(1);
    expect(api.sent('POST /onboarding/organizations')).toHaveLength(1);
    expect(new URL(page.url()).searchParams.get('attempt')).toBe([...attempts][0]);
  });
}
