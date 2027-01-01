import { expect, test, type Page } from '@playwright/test';
import { BOOSTER } from '../test/assets';
import { problem } from '../test/fakeApi';
import {
  ACTIVE_PLAN, CONFLICT, DRAFT_PLAN, MOVED_PERIOD, PERIODS, PLANS, REVISION, STALE_PLAN, TERMS,
} from '../test/maintenance';
import { offerTwoProcedures, OLD_ROUND, PUMP_ROUND } from '../test/procedures';
import { expectAccessible, expectNoSidewaysScroll, open, searchFor, server } from './app';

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
  await press(page, page.getByRole('alertdialog').getByRole('button', { name: 'Publish' }));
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
  await press(page, page.getByRole('alertdialog').getByRole('button', { name: 'Publish' }));
  await expect(page.getByRole('button', { name: 'Suspend' })).toBeVisible();

  const address = `/maintenance/plans/${DRAFT_PLAN.id}/periods/2027-01-21`;
  for (const [view, table] of [['week', 'Maintenance of the week'], ['month', 'Maintenance of the month'], ['list', 'Periods']] as const) {
    await page.goto(`${CALENDAR}&view=${view}`);
    await expect(page.getByRole('table', { name: table }).locator(`a[href="${address}"]`)).toHaveCount(1);
    await expectUsable(page);
  }
});

test('an archived procedure is told at its field and replaced with the keyboard only', async ({ page }) => {
  const one = `${PLANS}/${STALE_PLAN.id}`;
  const change = `PUT ${one}`;
  const current = { id: PUMP_ROUND.id, code: PUMP_ROUND.code, title: PUMP_ROUND.title };
  let plan = STALE_PLAN;
  const api = server().on({
    [`GET ${one}`]: () => plan,
    [change]: (body) => {
      const { terms } = body as { terms: typeof TERMS };
      if (terms.procedureId !== PUMP_ROUND.id) {
        return problem(422, 'work_order.wrong_target', { errors: { procedureId: ['not_supported'] } });
      }

      const draft = { ...REVISION, number: 2, terms, procedure: current, publishedAt: null };
      plan = { ...STALE_PLAN, version: 2, draft, revisions: [draft] };
      return plan;
    },
  });
  offerTwoProcedures(api);
  await open(page, `/maintenance/plans/${STALE_PLAN.id}/edit`, api);
  await press(page, page.getByRole('button', { name: 'Save as draft' }));
  const old = page.getByRole('button', { name: /OLD-1 Old round/ });
  await expect(old).toHaveAccessibleDescription(/This procedure cannot be used any more/);
  await expectUsable(page);

  await old.focus();
  await page.keyboard.press('Delete');
  await expect(page.getByRole('combobox', { name: /^Procedure/ })).toBeFocused();
  await searchFor(page, 'PMP');
  // The field first offers every procedure. It takes no key for a choice until the answer to the typed text is there.
  await expect(page.getByRole('option')).toHaveText([/PMP-1 Pump round/]);
  await page.keyboard.press('ArrowDown');
  await page.keyboard.press('Enter');
  await expect(page.getByRole('button', { name: /PMP-1 Pump round/ })).toBeVisible();
  await press(page, page.getByRole('button', { name: 'Save as draft' }));
  await expect(page.getByRole('link', { name: 'PMP-1 Pump round' })).toHaveAttribute('href', `/procedures/${PUMP_ROUND.id}`);
  await expectUsable(page);
  expect(api.sent(change)).toMatchObject([{ terms: { procedureId: OLD_ROUND.id } }, { terms: { procedureId: PUMP_ROUND.id } }]);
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
