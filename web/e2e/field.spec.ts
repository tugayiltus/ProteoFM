import { expect, test, type Page } from '@playwright/test';
import { NORTH } from '../test/people';
import { CLOSURE_CODES } from '../test/workCatalog';
import { JOB, workItem } from '../test/workOrders';
import { expectAccessible, expectNoSidewaysScroll, open, server } from './app';

const PHONE = { width: 360, height: 740 };
const WORK = `/orgs/${NORTH.id}/work-orders`;
const PAGE = `/field/my-jobs/${JOB.id}`;
const UNCONFIRMED = /^It is not certain that this was saved/;

const expectUsable = async (page: Page) => {
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
};

test.beforeEach(async ({ page }) => {
  await page.setViewportSize(PHONE);
});

test('on a phone the list leads to the work, with the keyboard only', async ({ page }) => {
  const api = server();
  api.on({ [`GET ${WORK}`]: () => {
    const isAsked = new URLSearchParams(api.asked(`GET ${WORK}`).at(-1)).get('status') === JOB.status;
    return { items: isAsked ? [workItem(JOB)] : [], total: isAsked ? 1 : 0 };
  } });
  await open(page, '/field/my-jobs', api);
  await expectUsable(page);
  await page.getByRole('list', { name: 'My jobs' }).getByRole('link').focus();
  await page.keyboard.press('Enter');
  await expect(page).toHaveURL(PAGE);
  await expect(page.getByRole('heading', { level: 1, name: JOB.title })).toBeFocused();
});

test('after a lost connection the work is started once', async ({ page }) => {
  const start = `POST ${WORK}/${JOB.id}/start`;
  let job = { ...JOB, status: 'Assigned' as typeof JOB.status };
  const api = server().on({
    [`GET ${WORK}/${JOB.id}`]: () => job,
    [start]: () => {
      job = { ...JOB, version: JOB.version + 1 };
      return job;
    },
  });
  await open(page, PAGE, api);
  const lostKeys: (string | undefined)[] = [];
  const address = `**/work-orders/${JOB.id}/start`;
  await page.route(address, async (route) => {
    lostKeys.push(route.request().headers()['idempotency-key']);
    await route.abort('internetdisconnected');
  });
  const button = page.getByRole('button', { name: 'Start the work' });
  await button.focus();
  await page.keyboard.press('Enter');
  await expect(page.getByText(UNCONFIRMED)).toBeVisible();
  await expect(page.getByText('Your changes are saved.')).toBeHidden();
  await expectUsable(page);

  await page.unroute(address);
  await button.focus();
  await page.keyboard.press('Enter');
  await expect(page.getByText('Your changes are saved.')).toBeVisible();
  await expect(page.getByText(UNCONFIRMED)).toBeHidden();
  const sent = api.calls.filter(({ route }) => route === start).map(({ headers }) => headers.get('Idempotency-Key'));
  expect(lostKeys[0]).toBeTruthy();
  expect(sent).toEqual([lostKeys[0]]);
});

test('on a phone the work is paused with a reason, with the keyboard only', async ({ page }) => {
  const hold = `POST ${WORK}/${JOB.id}/hold`;
  const api = server().on({ [hold]: () => ({ ...JOB, status: 'OnHold', version: JOB.version + 1 }) });
  await open(page, PAGE, api);
  await page.getByRole('button', { name: 'Pause the work' }).focus();
  await page.keyboard.press('Enter');
  const dialog = page.getByRole('dialog', { name: 'Pause the work' });
  await expect(dialog).toBeVisible();
  await expectUsable(page);
  await dialog.getByRole('button', { name: /^Reason/ }).focus();
  await page.keyboard.press('Enter');
  await expect(page.getByRole('option', { name: 'Waiting for parts' })).toBeVisible();
  await page.keyboard.press('Home');
  await page.keyboard.press('Enter');
  await dialog.getByRole('button', { name: 'Pause the work' }).focus();
  await page.keyboard.press('Enter');

  await expect(dialog).toBeHidden();
  expect(api.sent(hold)).toEqual([{ version: JOB.version, reason: 'Parts', note: null }]);
});

test('on a phone the finished work is submitted', async ({ page }) => {
  const submit = `POST ${WORK}/${JOB.id}/submit`;
  const [code] = CLOSURE_CODES;
  const api = server().on({ [submit]: () => ({ ...JOB, status: 'PendingReview', version: JOB.version + 1 }) });
  await open(page, PAGE, api);
  await page.getByRole('button', { name: 'Submit for review' }).click();
  const dialog = page.getByRole('dialog', { name: 'Submit for review' });
  await dialog.getByRole('button', { name: 'Submit for review' }).click();
  await expect(dialog.getByText('Fill in this field.')).toHaveCount(2);
  await expectUsable(page);
  await dialog.getByRole('textbox', { name: /^What was done\?/ }).fill('New filter');
  await dialog.getByRole('button', { name: /^Closure code/ }).click();
  await page.getByRole('option', { name: code?.name ?? '' }).click();
  await dialog.getByRole('button', { name: 'Submit for review' }).click();

  await expect(dialog).toBeHidden();
  expect(api.sent(submit)).toEqual([{ version: JOB.version, solution: 'New filter', closureCodeId: code?.id }]);
});

test('the dialog for time fits on a phone', async ({ page }) => {
  await open(page, PAGE, server());
  await page.getByRole('button', { name: 'Add time' }).click();
  await expect(page.getByRole('dialog', { name: 'Add time' })).toBeVisible();
  await expectUsable(page);
});
