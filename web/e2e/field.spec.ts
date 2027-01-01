import { expect, test, type Page } from '@playwright/test';
import { problem } from '../test/fakeApi';
import { NORTH } from '../test/people';
import { CLOSURE_CODES } from '../test/workCatalog';
import { BY_HAND, JOB, workItem } from '../test/workOrders';
import { NARROW_SCREEN, expectAccessible, expectNoSidewaysScroll, open, server } from './app';

const WORK = `/orgs/${NORTH.id}/work-orders`;
const PAGE = `/field/my-jobs/${JOB.id}`;
const UNCONFIRMED = /^It is not certain that this was saved/;

/** The list asks for each state on its own. Only the state of the work has a row. */
const listWork = (api: ReturnType<typeof server>, read: () => typeof JOB) => api.on({ [`GET ${WORK}`]: () => {
  const job = read();
  const isAsked = new URLSearchParams(api.asked(`GET ${WORK}`).at(-1)).get('status') === job.status;
  return { items: isAsked ? [workItem(job)] : [], total: isAsked ? 1 : 0 };
} });

const expectUsable = async (page: Page) => {
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
};

test.beforeEach(async ({ page }) => {
  await page.setViewportSize(NARROW_SCREEN);
});

test('on a phone the list leads to the work, with the keyboard only', async ({ page }) => {
  const api = listWork(server(), () => JOB);
  await open(page, '/field/my-jobs', api);
  await expectUsable(page);
  await page.getByRole('group', { name: 'My jobs' }).getByRole('link').focus();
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
  await expect(page.getByRole('heading', { level: 1, name: JOB.title })).toBeFocused();
  const sent = api.calls.filter(({ route }) => route === start).map(({ headers }) => headers.get('Idempotency-Key'));
  expect(lostKeys[0]).toMatch(/^[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}$/);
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
  await dialog.getByRole('combobox', { name: /^Reason/ }).focus();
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
  const api = server().on({
    [`GET /orgs/${NORTH.id}/closure-codes`]: () => ({ items: CLOSURE_CODES, total: CLOSURE_CODES.length }),
    [submit]: () => ({ ...JOB, status: 'PendingReview', version: JOB.version + 1 }),
  });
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

test('time without an answer stays on a phone until it is sent again', async ({ page }) => {
  const add = `POST ${WORK}/${JOB.id}/time-entries`;
  const api = server().on({ [add]: () => problem(503, 'storage.unavailable') });
  await open(page, PAGE, api);
  await page.getByRole('button', { name: 'Add time' }).click();
  const dialog = page.getByRole('dialog', { name: 'Add time' });
  await dialog.getByRole('button', { name: 'Save' }).click();
  await expect(dialog.getByText(/^It is not certain that this time was saved/)).toBeVisible();
  await expectUsable(page);
  await dialog.getByRole('button', { name: 'Cancel' }).click();
  await page.getByRole('alertdialog').getByRole('button', { name: 'Close without saving' }).click();
  await expect(dialog).toBeHidden();
  await expectUsable(page);

  api.on({ [add]: () => BY_HAND });
  await page.getByRole('button', { name: 'Send it again' }).click();
  await dialog.getByRole('button', { name: 'Send it again' }).click();
  await expect(dialog).toBeHidden();
  const [first, second] = api.sent(add);
  expect(second).toEqual(first);
});

test('a phone without a connection says so instead of loading for ever', async ({ page, context }) => {
  // Both pages are loaded before the connection breaks, but not the other work.
  await open(page, PAGE, server());
  await page.getByRole('link', { name: 'All my jobs' }).click();
  const other = page.getByRole('group', { name: 'My jobs' }).getByRole('link').first();
  await expect(other).toBeVisible();
  await page.route('**/api/v1/**', (route) => route.abort('internetdisconnected'));
  await context.setOffline(true);
  await other.click();
  await expect(page.getByRole('alert').filter({ hasText: 'There is no connection to the server.' }).first()).toBeVisible();
  await expect(page.getByRole('button', { name: 'Try again' }).first()).toBeVisible();
});

test.describe('with a mobile browser', () => {
  test.use({ viewport: NARROW_SCREEN, isMobile: true, hasTouch: true });

  test('the work is found, started and paused by touch only', async ({ page }) => {
    const path = `${WORK}/${JOB.id}`;
    let job: typeof JOB = { ...JOB, status: 'Assigned' };
    const move = (status: typeof JOB.status) => () => {
      job = { ...job, status, version: job.version + 1 };
      return job;
    };
    const api = listWork(server(), () => job).on({
      [`GET ${path}`]: () => job, [`POST ${path}/start`]: move('InProgress'), [`POST ${path}/hold`]: move('OnHold'),
    });
    await open(page, '/field/my-jobs', api);
    await page.getByRole('group', { name: 'My jobs' }).getByRole('link').tap();
    await expect(page).toHaveURL(PAGE);

    await page.getByRole('button', { name: 'Start the work' }).tap();
    await page.getByRole('button', { name: 'Pause the work' }).tap();
    const dialog = page.getByRole('dialog', { name: 'Pause the work' });
    await dialog.getByRole('combobox', { name: /^Reason/ }).tap();
    await page.getByRole('option', { name: 'Waiting for parts' }).tap();
    await expectNoSidewaysScroll(page);
    await dialog.getByRole('button', { name: 'Pause the work' }).tap();

    await expect(page.getByRole('button', { name: 'Continue the work' })).toBeVisible();
    expect(api.sent(`POST ${path}/start`)).toEqual([{ version: JOB.version }]);
    expect(api.sent(`POST ${path}/hold`)).toEqual([{ version: JOB.version + 1, reason: 'Parts', note: null }]);
  });
});
