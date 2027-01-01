import { expect, test, type Page } from '@playwright/test';
import { FakeApi, problem } from '../test/fakeApi';
import { account, NORTH } from '../test/people';
import { onWorkBoard } from '../test/workBoard';
import { ECE, JOB, PUMP_CHECK } from '../test/workOrders';
import { BOOKINGS, CAPACITY, DISPATCH, FILTER, LAMP, PUMP_BOOKING } from '../test/workforce';
import { expectAccessible, expectNoSidewaysScroll, open, server } from './app';

const WEEK = '/work-schedule?day=2027-01-20';
const MOVE = `POST ${BOOKINGS}/${PUMP_BOOKING.id}/move`;
/** The narrowest screen that every page must fit. */
const NARROW = { width: 320, height: 640 };
/** Wide enough for two people beside each other. */
const WIDE = { width: 1280, height: 1000 };

const expectUsable = async (page: Page) => {
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
};

const press = async (page: Page, target: ReturnType<Page['getByRole']>) => {
  await target.focus();
  await page.keyboard.press('Enter');
};

test('work is moved to another person with the keyboard only on a narrow screen', async ({ page }) => {
  await page.setViewportSize(NARROW);
  const api = server().on({ [MOVE]: () => PUMP_BOOKING });
  await open(page, WEEK, api);
  const board = page.getByRole('table', { name: 'Days of the week' });
  await press(page, board.getByRole('button', { name: `Actions for ${PUMP_CHECK.title}` }));
  await press(page, page.getByRole('menuitem', { name: 'Move' }));
  const dialog = page.getByRole('dialog', { name: 'Move' });
  await expect(dialog.getByText('After: 1 hr 45 min of 8 hr')).toBeVisible();
  await expectUsable(page);

  await dialog.getByRole('button', { name: /^Person/ }).focus();
  await page.keyboard.press('Enter');
  await page.keyboard.type('Ece');
  await expect(page.getByRole('option')).toHaveText([/Ece Arslan/]);
  await page.keyboard.press('ArrowDown');
  await page.keyboard.press('Enter');
  await expect(dialog.getByRole('button', { name: /^Person/ })).toHaveText(/Ece Arslan/);
  await press(page, dialog.getByRole('button', { name: 'Move' }));
  await expect(dialog).toBeHidden();
  expect(api.sent(MOVE)).toMatchObject([{ version: PUMP_BOOKING.version, membershipId: ECE.id, minutes: 45 }]);
  await expect(page.getByText('Check the pump was moved.')).toBeVisible();
  await expectUsable(page);
});

test('work that the mouse drops on a taken time goes back with its reason', async ({ page }) => {
  await page.setViewportSize(WIDE);
  const api = server().on({ [MOVE]: problem(409, 'schedule.overlap') });
  await open(page, WEEK, api);
  const board = page.getByRole('table', { name: 'Days of the week' });
  const day = board.getByRole('row').filter({ hasText: 'Jan 20' });
  const card = day.getByRole('link', { name: PUMP_CHECK.title });
  // Head, Can, Ece: the columns of the day.
  const [can, ece] = [day.getByRole('cell').nth(1), day.getByRole('cell').nth(2)];
  await expect(can.getByRole('link', { name: PUMP_CHECK.title })).toBeVisible();
  await card.dragTo(ece.getByText('1 hr of 8 hr booked'));
  const dialog = page.getByRole('dialog', { name: 'Move' });
  await expect(dialog.getByRole('button', { name: /^Person/ })).toHaveText(/Ece Arslan/);
  await dialog.getByRole('button', { name: 'Move' }).click();
  await expect(dialog.getByRole('alert').getByText('The person already has other work at this time.')).toBeVisible();
  expect(api.sent(MOVE)).toMatchObject([{ membershipId: ECE.id }]);
  await dialog.getByRole('button', { name: 'Cancel' }).click();
  await expect(dialog).toBeHidden();
  await expect(can.getByRole('link', { name: PUMP_CHECK.title })).toBeVisible();
  await expect(ece.getByRole('link', { name: PUMP_CHECK.title })).toHaveCount(0);
  // The board was read again, so it shows what is true now.
  expect(api.asked(`GET ${CAPACITY}`).length).toBeGreaterThan(1);
});

test('open work gets people from the proposals, and refused work says why', async ({ page }) => {
  await page.setViewportSize(NARROW);
  const send = `POST ${DISPATCH}`;
  const api = server().on({
    [send]: () => [{ id: LAMP.work.id, isDone: true, code: null }, { id: FILTER.work.id, isDone: false, code: 'schedule.overlap' }],
  });
  await open(page, WEEK, api);
  for (const { work } of [LAMP, FILTER]) {
    await page.getByRole('checkbox', { name: `Choose ${work.title}` }).focus();
    await page.keyboard.press('Space');
  }

  await press(page, page.getByRole('button', { name: 'Propose people (2)' }));
  const dialog = page.getByRole('dialog', { name: 'Proposals' });
  await expect(dialog.getByText('Has the skills: Electrical work')).toBeVisible();
  await expectUsable(page);
  await press(page, dialog.getByRole('button', { name: 'Assign (2)' }));
  await expect(dialog).toBeHidden();
  const refused = page.getByRole('list', { name: '1 record was not changed.' });
  await expect(refused.getByText('The person already has other work at this time.')).toBeVisible();
  await expectUsable(page);
});

const START = `POST /orgs/${NORTH.id}/work-orders/${JOB.id}/start`;
const given = () => ({ ...JOB, status: 'Assigned' as const });

test('the board moves work with the keyboard only on a narrow screen', async ({ page }) => {
  await page.setViewportSize(NARROW);
  let job: typeof JOB = given();
  const api = onWorkBoard(server(), () => [job]).on({
    [START]: () => {
      job = { ...JOB, version: 8 };
      return job;
    },
  });
  await open(page, '/workforce', api);
  await expectUsable(page);
  await press(page, page.getByRole('button', { name: `Move ${JOB.title}`, exact: true }));
  const dialog = page.getByRole('dialog', { name: 'Move the work', exact: true });
  await expect(dialog.getByRole('button', { name: 'Read: Mark as seen', exact: true })).toBeVisible();
  await expectUsable(page);
  await press(page, dialog.getByRole('button', { name: 'Started: Start the work', exact: true }));
  await expect(dialog).toBeHidden();
  await expect(page.getByRole('region', { name: 'Started', exact: true }).getByRole('link', { name: JOB.title, exact: true })).toBeVisible();
  await expect(page.getByRole('button', { name: `Move ${JOB.title}`, exact: true })).toBeFocused();
  expect(api.sent(START)).toEqual([{ version: JOB.version }]);
});

test('a card that the mouse drops after a change in another tab is refused and loaded again', async ({ page }) => {
  await page.setViewportSize(WIDE);
  let job: typeof JOB = given();
  const api = onWorkBoard(server(), () => [job]).on({ [START]: problem(409, 'version.conflict') });
  await open(page, '/workforce', api);
  const card = page.getByRole('region', { name: 'New', exact: true }).getByRole('listitem');
  await expect(card).toBeVisible();
  job = { ...JOB, status: 'OnHold', version: 12 };
  await card.dragTo(page.getByRole('region', { name: 'Started', exact: true }));
  const dialog = page.getByRole('dialog', { name: 'Move the work', exact: true });
  await dialog.getByRole('button', { name: 'Started: Start the work', exact: true }).click();
  await expect(dialog.getByRole('alert').getByText('Someone else has changed this in the meantime.')).toBeVisible();
  await expectUsable(page);
  await dialog.getByRole('button', { name: 'Load the current version', exact: true }).click();
  await expect(page.getByRole('region', { name: 'Paused', exact: true }).getByRole('link', { name: JOB.title, exact: true })).toBeVisible();
});

test('a page that the menu does not have stays closed, also on a narrow screen', async ({ page }) => {
  await page.setViewportSize(NARROW);
  const technician = account({ permissions: [{ permission: 'ViewWorkOrders', facilityIds: null }] });
  await open(page, '/work-schedule', new FakeApi({ 'GET /me': technician }));
  await expect(page.getByRole('heading', { level: 1, name: 'This page is not open to you', exact: true })).toBeVisible();
  await expect(page.getByRole('alert').getByText('You are not allowed to do this.')).toBeVisible();
  await expectUsable(page);
});
