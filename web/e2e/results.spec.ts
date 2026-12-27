import { expect, test, type Page } from '@playwright/test';
import { problem } from '../test/fakeApi';
import { FAILED } from '../test/inspections';
import { HELD, holdDetails, HOLDS, ISOLATED } from '../test/quality';
import { RESULT_ADDRESS, RESULT_CODE, RESULT_LINK, RESULT_LINKS } from '../test/results';
import { expectAccessible, expectNoSidewaysScroll, open, server } from './app';

/** The width at which a page still has to work without scrolling sideways. */
const SMALLEST = { width: 320, height: 640 };
const NOBODY = { 'GET /me': problem(401, 'auth.required') };
const SHARED = `/guest/results#code=${RESULT_CODE}`;

const expectUsable = async (page: Page) => {
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
};

test.beforeEach(async ({ page }) => {
  await page.setViewportSize(SMALLEST);
});

test('a recipient reads the result on the smallest phone and takes the PDF, and no address holds the code', async ({ page }) => {
  const addresses: string[] = [];
  page.on('request', (request) => addresses.push(request.url(), request.headers().referer ?? ''));
  const print = 'POST /guest/results/print';
  const api = server().on({ ...NOBODY, [print]: () => new Response('%PDF-1.7', {
    headers: { 'Content-Type': 'application/pdf', 'Content-Disposition': 'attachment; filename=result.pdf' },
  }) });
  await open(page, SHARED, api);
  await expect(page.getByRole('heading', { level: 1, name: 'Result: Pump round' })).toBeVisible();
  await expect(page.getByText('86% · 12 of 14 questions')).toBeVisible();
  await expect(page.getByText('A critical item failed')).toBeVisible();
  await expectUsable(page);

  const download = page.waitForEvent('download');
  await page.getByRole('button', { name: 'Download the PDF' }).focus();
  await page.keyboard.press('Enter');
  expect((await download).suggestedFilename()).toBe('result.pdf');
  expect(api.sent(print)).toEqual([{ code: RESULT_CODE, language: 'en' }]);
  // Chromium leaves the part behind the # out of a request address only on the wire.
  expect(addresses.map((address) => address.split('#')[0]).filter((address) => (address ?? '').includes('5E5E'))).toEqual([]);
});

test('a withdrawn link opens nothing', async ({ page }) => {
  await open(page, SHARED, server().on({ ...NOBODY, 'POST /guest/results/open': () => problem(400, 'result_link.invalid') }));
  await expect(page.getByRole('alert').filter({ hasText: 'This link is not valid.' })).toBeVisible();
  await expect(page.getByText('12 of 14')).toBeHidden();
  await expectUsable(page);
});

test('a link for a recipient is made on a phone', async ({ page }) => {
  const add = `POST ${RESULT_LINKS}`;
  const api = server().on({ [add]: () => Response.json({ link: RESULT_LINK, address: RESULT_ADDRESS }, { status: 201 }) });
  await open(page, `/inspections/${FAILED.id}/result`, api);
  await page.getByRole('button', { name: 'Create a link' }).click();
  const dialog = page.getByRole('dialog', { name: 'Create a link' });
  await dialog.getByRole('textbox', { name: 'Recipient' }).fill('Lena Brandt');
  await dialog.getByRole('textbox', { name: 'Email address' }).fill('lena@customer.test');
  await expectUsable(page);
  await dialog.getByRole('button', { name: 'Create' }).click();
  await expect(dialog).toBeHidden();
  await expect(page.getByRole('textbox', { name: 'Link', exact: true })).toHaveValue(RESULT_ADDRESS);
  await expectUsable(page);
  expect(api.sent(add)).toEqual([{ recipientName: 'Lena Brandt', recipientEmail: 'lena@customer.test', validDays: 7 }]);
});

test('a batch is set apart and rejected on a phone with the keyboard only', async ({ page }) => {
  let hold = HELD;
  const one = `${HOLDS}/${HELD.id}`;
  const api = server().on({
    [`GET ${one}`]: () => holdDetails(hold),
    [`POST ${one}/confirm-isolation`]: () => {
      hold = { ...hold, isolation: ISOLATED.isolation, mayConfirmIsolation: false };
      return holdDetails(hold);
    },
    [`POST ${one}/decide`]: () => {
      hold = {
        ...hold, state: 'Rejected', mayDecide: false,
        decision: { outcome: 'Rejected', reason: 'Too warm for two hours.', decidedByName: 'Ece Arslan', decidedAt: '2027-01-04T12:00:00Z' },
      };
      return holdDetails(hold);
    },
  });
  await open(page, `/quality-holds/${HELD.id}`, api);
  await expectUsable(page);

  await page.getByRole('button', { name: 'Confirm the isolation' }).press('Enter');
  const isolation = page.getByRole('dialog', { name: 'Confirm the isolation' });
  await isolation.getByRole('textbox', { name: 'Where the batch stands' }).fill('Cold store, shelf 9');
  await expectUsable(page);
  await isolation.getByRole('button', { name: 'Confirm' }).press('Enter');
  await expect(isolation).toBeHidden();
  await expect(page.getByText('Cold store, shelf 9')).toBeVisible();

  await page.getByRole('button', { name: 'Decide about the batch' }).press('Enter');
  const decision = page.getByRole('dialog', { name: 'Decide about the batch' });
  await decision.getByRole('radio', { name: 'Reject the batch' }).press('Space');
  await decision.getByRole('textbox', { name: 'Reason' }).fill('Too warm for two hours.');
  await expectUsable(page);
  await decision.getByRole('button', { name: 'Save the decision' }).press('Enter');
  await expect(decision).toBeHidden();
  await expect(page.getByText('Too warm for two hours.')).toBeVisible();
  await expect(page.getByRole('heading', { level: 1 })).toBeFocused();
  await expectUsable(page);
  expect(api.sent(`POST ${one}/decide`)).toEqual([{ outcome: 'Rejected', reason: 'Too warm for two hours.' }]);
});
