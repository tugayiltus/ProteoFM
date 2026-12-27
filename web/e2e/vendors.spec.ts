import { expect, test, type Page } from '@playwright/test';
import { problem } from '../test/fakeApi';
import { FLOW_WORKS, OFFERED, onPortal, OTHER_OFFER, PORTAL, PUMP_CARE, VENDORS } from '../test/vendors';
import { expectAccessible, expectNoSidewaysScroll, open, server } from './app';

/** The narrowest screen that every page must fit. */
const NARROW = { width: 320, height: 640 };
const PAGE = `/vendor/jobs/${OFFERED.id}`;
const STEP = `POST ${PORTAL}/${OFFERED.id}/updates`;
const FIRST = [OFFERED];
const SECOND = [OTHER_OFFER];

const expectUsable = async (page: Page) => {
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
};
const press = async (page: Page, target: ReturnType<Page['getByRole']>) => {
  await target.focus();
  await page.keyboard.press('Enter');
};
const button = (page: Page, name: string) => page.getByRole('button', { name, exact: true });

test.beforeEach(async ({ page }) => {
  await page.setViewportSize(NARROW);
});

for (const { vendor, own, other } of [
  { vendor: PUMP_CARE, own: FIRST, other: OTHER_OFFER }, { vendor: FLOW_WORKS, own: SECOND, other: OFFERED },
]) {
  test(`${vendor.name} sees its own job at the site and nothing of the other vendor`, async ({ page }) => {
    const api = onPortal(server(), vendor, own);
    await open(page, '/vendor/jobs', api);
    await expect(page.getByRole('link', { name: own[0]?.title ?? '', exact: true })).toBeVisible();
    await expect(page.getByText(other.title, { exact: true })).toHaveCount(0);
    await expectUsable(page);

    // The address of the other job, for example out of a forwarded message.
    await page.goto(`/vendor/jobs/${other.id}`);
    await expect(page.getByText('This job is no longer open to you', { exact: true })).toBeVisible();
    for (const text of [other.title, other.instructions, other.number]) {
      await expect(page.getByText(text)).toHaveCount(0);
    }
    await expectUsable(page);

    // Pages from inside lead back to the own jobs, and nothing from inside was asked for.
    await page.goto(`/vendors/${PUMP_CARE.id}`);
    await expect(page).toHaveURL(/\/vendor\/jobs$/);
    await expect(page.getByRole('heading', { level: 1, name: 'Your jobs' })).toBeVisible();
    expect(api.calls.filter(({ route }) => route.startsWith(`GET ${VENDORS}`) || route.includes('/work-orders'))).toEqual([]);
  });
}

test('an ended contract cannot be written to from an old page', async ({ page }) => {
  let hasEnded = false;
  const written: unknown[] = [];
  const api = onPortal(server(), PUMP_CARE, FIRST).on({
    [`GET ${PORTAL}`]: () => (hasEnded ? { items: [], total: 0 } : { items: FIRST, total: 1 }),
    [`GET ${PORTAL}/${OFFERED.id}`]: () => (hasEnded ? problem(404, 'not_found') : { ...OFFERED, status: 'Accepted' }),
    [STEP]: (body: unknown) => {
      if (hasEnded) {
        return problem(404, 'not_found');
      }

      written.push(body);
      return undefined;
    },
  });
  await open(page, PAGE, api);
  await press(page, button(page, 'Report progress'));
  const dialog = page.getByRole('dialog');
  await dialog.getByRole('textbox', { name: /^Message/ }).fill('Half done');

  hasEnded = true;
  await press(page, dialog.getByRole('button', { name: 'Report progress', exact: true }));
  await expect(page.getByText('This job is no longer open to you', { exact: true })).toBeVisible();
  await expect(dialog).toBeHidden();
  await expect(page.getByText(OFFERED.title, { exact: true })).toHaveCount(0);
  await expect(page.getByText(OFFERED.instructions, { exact: true })).toHaveCount(0);
  expect(written).toEqual([]);
  await expectUsable(page);

  await page.getByRole('link', { name: 'All your jobs', exact: true }).click();
  await expect(page.getByText('No open jobs', { exact: true })).toBeVisible();
});

test('a person of a vendor takes a job to the review on a phone with the keyboard only', async ({ page }) => {
  let job = OFFERED;
  const texts: unknown[] = [];
  const api = onPortal(server(), PUMP_CARE, FIRST).on({
    [`GET ${PORTAL}/${OFFERED.id}`]: () => job,
    [STEP]: (body: unknown) => {
      const { step, text } = body as { step: string; text: string | null };
      texts.push(text);
      job = { ...job, status: step === 'Accept' ? 'Accepted' : 'Submitted', version: job.version + 1 };
      return undefined;
    },
  });
  await open(page, PAGE, api);
  await expectUsable(page);
  await press(page, button(page, 'Accept the job'));
  await expect(button(page, 'Hand in for review')).toBeVisible();
  await press(page, button(page, 'Hand in for review'));
  const dialog = page.getByRole('dialog');
  await dialog.getByRole('textbox', { name: /^Message/ }).fill('The seal is new.');
  await expectUsable(page);
  await press(page, dialog.getByRole('button', { name: 'Hand in for review', exact: true }));
  await expect(dialog).toBeHidden();
  await expect(page.getByText(/The organization now checks your work/)).toBeVisible();
  await expect(button(page, 'Hand in for review')).toHaveCount(0);
  expect(texts).toEqual([null, 'The seal is new.']);
  await expectUsable(page);
});
