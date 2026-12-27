import { expect, test, type Page } from '@playwright/test';
import { account } from '../test/people';
import { CAN, ECE, PUMP_CHECK } from '../test/workOrders';
import { BOOKINGS, CAN_IMPACT, CAN_LEAVE, LEAVES, OWN_LEAVES, PUMP_BOOKING } from '../test/workforce';
import { expectAccessible, expectNoSidewaysScroll, open, server } from './app';

/** The narrowest screen that every page must fit. */
const NARROW = { width: 320, height: 640 };
const DECISION = `POST ${LEAVES}/${CAN_LEAVE.id}/decision`;
const MOVE = `POST ${BOOKINGS}/${PUMP_BOOKING.id}/move`;
const PREVIEW = `POST ${BOOKINGS}/preview`;

const expectUsable = async (page: Page) => {
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
};

const press = async (page: Page, target: ReturnType<Page['getByRole']>) => {
  await target.focus();
  await page.keyboard.press('Enter');
};

test('a planner approves a leave with the keyboard only and gives its critical work to somebody else', async ({ page }) => {
  await page.setViewportSize(NARROW);
  let leave = CAN_LEAVE;
  const api = server().on({
    [`GET ${LEAVES}/${CAN_LEAVE.id}/impact`]: () => ({ ...CAN_IMPACT, leave }),
    [DECISION]: () => {
      leave = { ...CAN_LEAVE, status: 'Approved', version: 2 };
      return { ...CAN_IMPACT, leave };
    },
    [MOVE]: () => PUMP_BOOKING,
  });
  await open(page, '/workforce?tab=leave', api);
  await press(page, page.getByRole('button', { name: `Look at the leave of ${CAN.name}` }));
  const dialog = page.getByRole('dialog', { name: `Leave of ${CAN.name}` });
  await expect(dialog.getByText('1 of them is critical.')).toBeVisible();
  await expectUsable(page);

  await press(page, dialog.getByRole('button', { name: 'Approve' }));
  await expect(dialog.getByText(`The leave of ${CAN.name} is approved.`)).toBeVisible();
  // The approval moved nothing. The planner does it.
  expect(api.sent(MOVE)).toEqual([]);
  await press(page, dialog.getByRole('button', { name: `Assign ${PUMP_CHECK.title} again` }));
  const move = page.getByRole('dialog', { name: 'Move' });
  await move.getByRole('button', { name: /^Person/ }).focus();
  await page.keyboard.press('Enter');
  await page.keyboard.type('Ece');
  await expect(page.getByRole('option')).toHaveText([/Ece Arslan/]);
  await page.keyboard.press('ArrowDown');
  await page.keyboard.press('Enter');
  await expect(move.getByRole('button', { name: /^Person/ })).toHaveText(/Ece Arslan/);
  // The answer for the person before still stands for a moment, with the same time. It goes once the question about her is
  // sent, and the answer to that one moves the buttons.
  await expect.poll(() => api.sent(PREVIEW)).toContainEqual(expect.objectContaining({ membershipId: ECE.id }));
  await expect(move.getByText(/^Jan 21, 2027/)).toBeVisible();
  await expectUsable(page);
  await press(page, move.getByRole('button', { name: 'Move' }));
  await expect(move).toBeHidden();
  expect(api.sent(MOVE)).toMatchObject([{ version: PUMP_BOOKING.version, membershipId: ECE.id }]);
  await expect(dialog.getByText(`${PUMP_CHECK.title} was moved.`)).toBeVisible();
});

test('a technician sees only the own part and asks for days on a narrow screen', async ({ page }) => {
  await page.setViewportSize(NARROW);
  const ask = `POST ${LEAVES}`;
  const api = server().on({
    'GET /me': account({ permissions: [{ permission: 'ViewWorkOrders', facilityIds: null }] }),
    [`GET ${OWN_LEAVES}`]: () => ({ items: [], total: 0 }),
    [ask]: () => CAN_LEAVE,
  });
  await open(page, '/workforce', api);
  await expect(page.getByRole('heading', { name: 'My leave', exact: true })).toBeVisible();
  await expect(page.getByRole('tablist')).toHaveCount(0);
  await expectUsable(page);
  await page.getByLabel(/^First day/).first().fill('2027-01-20');
  await page.keyboard.press('Enter');
  await page.getByLabel(/^Last day/).first().fill('2027-01-22');
  await page.keyboard.press('Enter');
  await press(page, page.getByRole('button', { name: 'Ask for leave' }));
  await expect(page.getByText(/^Your request waits for a decision/)).toBeVisible();
  expect(api.sent(ask)).toEqual([{ firstDay: '2027-01-20', lastDay: '2027-01-22' }]);
  await expectUsable(page);
});
