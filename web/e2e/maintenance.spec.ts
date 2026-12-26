import { expect, test, type Page } from '@playwright/test';
import { BOOSTER } from '../test/assets';
import {
  ACTIVE_PLAN, CONFLICT, DRAFT_PLAN, MOVED_PERIOD, PERIODS, PLANS, REVISION, TERMS,
} from '../test/maintenance';
import { expectAccessible, expectNoSidewaysScroll, open, server } from './app';

const CALENDAR = '/maintenance/calendar?day=2027-01-20';
/** The narrowest screen that every page must fit. */
const NARROW = { width: 320, height: 640 };

const expectUsable = async (page: Page) => {
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
};

const press = async (page: Page, target: ReturnType<Page['getByRole']>) => {
  await target.focus();
  await page.keyboard.press('Enter');
};

test.beforeEach(async ({ page }) => {
  await page.setViewportSize(NARROW);
});

test('a plan with a conflict gets another date, and calendar and list show the same day', async ({ page }) => {
  const one = `${PLANS}/${DRAFT_PLAN.id}`;
  const [change, publish] = [`PUT ${one}`, `POST ${one}/publish`];
  const draft = { ...REVISION, number: 2, terms: { ...TERMS, title: 'Clean the pump', startsOn: '2027-01-21' }, publishedAt: null };
  const period = {
    ...MOVED_PERIOD, planId: DRAFT_PLAN.id, title: 'Clean the pump', periodOn: '2027-01-21', firstDueAt: '2027-01-21T05:00:00Z',
    dueAt: '2027-01-21T05:00:00Z', endsAt: '2027-01-21T06:30:00Z',
  };
  let plan = DRAFT_PLAN;
  const api = server().on({
    [`GET ${one}`]: () => plan,
    [`GET ${one}/conflicts`]: () => [CONFLICT],
    [change]: () => {
      plan = { ...DRAFT_PLAN, version: 2, draft, revisions: [draft] };
      return plan;
    },
    [publish]: () => {
      if (plan.version === DRAFT_PLAN.version) {
        return Response.json({ status: 409, code: 'maintenance.conflict' }, { status: 409 });
      }

      plan = { ...plan, version: 3, state: 'Active', current: draft, draft: null };
      return plan;
    },
    [`GET ${PERIODS}`]: () => (plan.state === 'Active' ? { items: [period], total: 1 } : { items: [], total: 0 }),
  });
  await open(page, `/maintenance/plans/${DRAFT_PLAN.id}`, api);
  await press(page, page.getByRole('button', { name: 'Publish' }));
  await expect(page.getByRole('table', { name: 'Conflicts with other plans' }).getByText('Grease the motor')).toBeVisible();
  await expectUsable(page);

  await press(page, page.getByRole('button', { name: 'Choose another date' }));
  const dialog = page.getByRole('dialog', { name: 'Choose another date' });
  await dialog.getByLabel(/^First day/).first().fill('2027-01-21');
  await page.keyboard.press('Tab');
  await dialog.getByRole('textbox', { name: /^Reason/ }).fill('Can greases the motor on that day.');
  await expectUsable(page);
  await press(page, dialog.getByRole('button', { name: 'Save' }));
  await expect(dialog).toBeHidden();
  expect(api.sent(change)).toEqual([{ version: 1, reason: 'Can greases the motor on that day.', terms: draft.terms }]);
  await press(page, page.getByRole('button', { name: 'Publish' }));
  await expect(page.getByRole('button', { name: 'Suspend' })).toBeVisible();

  const address = `/maintenance/plans/${DRAFT_PLAN.id}/periods/2027-01-21`;
  for (const [view, table] of [['week', 'Maintenance of the week'], ['month', 'Maintenance of the month'], ['list', 'Periods']] as const) {
    await page.goto(`${CALENDAR}&view=${view}`);
    await expect(page.getByRole('table', { name: table }).locator(`a[href="${address}"]`)).toHaveCount(1);
    await expectUsable(page);
  }
});

test('a period is moved with the keyboard only and shows its first target', async ({ page }) => {
  const move = `POST ${PLANS}/${ACTIVE_PLAN.id}/occurrences/${MOVED_PERIOD.periodOn}/reschedule`;
  const api = server().on({ [move]: () => MOVED_PERIOD });
  await open(page, `${CALENDAR}&view=week`, api);
  await press(page, page.getByRole('link', { name: '08:00 Check the pump' }));
  const opener = page.getByRole('button', { name: 'Move' });
  await press(page, opener);
  const dialog = page.getByRole('dialog', { name: 'Move' });
  await expect(dialog.getByText('First due: Jan 18, 2027, 8:00 AM. This date stays in the record.')).toBeVisible();
  await dialog.getByLabel(/^New day/).first().fill('2027-01-22');
  await page.keyboard.press('Tab');
  await dialog.getByRole('textbox', { name: /^Reason/ }).fill('The part is late.');
  await expectUsable(page);
  await press(page, dialog.getByRole('button', { name: 'Save' }));
  await expect(dialog).toBeHidden();
  expect(api.sent(move)).toEqual([{ version: ACTIVE_PLAN.version, dueOn: '2027-01-22', localMinute: 480, reason: 'The part is late.' }]);
  await expect(opener).toBeFocused();
});

test('the plans, a new plan and the maintenance of an asset fit a narrow screen', async ({ page }) => {
  await open(page, '/maintenance/plans', server());
  await expect(page.getByRole('link', { name: 'Check the pump' })).toBeVisible();
  await expectUsable(page);
  await page.goto(`/maintenance/plans/new?asset=${BOOSTER.id}`);
  await expect(page.getByRole('button', { name: 'Show the preview' })).toBeVisible();
  await expectUsable(page);
  await page.goto(`/assets/${BOOSTER.id}?tab=maintenance`);
  await expect(page.getByRole('button', { name: 'Suspend Check the pump' })).toBeVisible();
  await expectUsable(page);
});
