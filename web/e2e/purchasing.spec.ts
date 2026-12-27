import { expect, test, type Page } from '@playwright/test';
import { SITE } from '../test/locations';
import { SHELF, SMALL_SEAL } from '../test/parts';
import { administrator } from '../test/people';
import {
  APPROVING, ASKING, BUYING, COMPARISONS, DRAFT, DRAFT_DETAILS, onPurchases, ORDER, PARTLY_DETAILS, PURCHASE_NEEDS, REQUESTS, SHORTAGE, WORK_REQUEST,
} from '../test/purchasing';
import { onPortal, PORTAL_ORDERS, PUMP_CARE, SENT_ORDER } from '../test/vendors';
import { PUMP_CHECK } from '../test/workOrders';
import { expectAccessible, expectNoSidewaysScroll, open, server } from './app';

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

test('a technician asks for a missing part on a phone with the keyboard only', async ({ page }) => {
  const route = `POST ${REQUESTS}`;
  let shortage = SHORTAGE;
  const api = onPurchases(server()).on({
    'GET /me': administrator({ permissions: ASKING }),
    [`GET ${PURCHASE_NEEDS}`]: () => [shortage],
    [route]: () => {
      shortage = { ...SHORTAGE, requested: 6, missing: 0 };
      return WORK_REQUEST;
    },
  });
  await open(page, `/work-orders/${PUMP_CHECK.id}`, api);
  await press(page, page.getByRole('button', { name: 'Ask for SEAL-25' }));
  const dialog = page.getByRole('dialog');
  await expect(dialog.getByRole('spinbutton', { name: /^Quantity/ })).toHaveValue('4');
  await expectUsable(page);
  await press(page, dialog.getByRole('button', { name: 'Ask for a part' }));
  await expect(dialog).toBeHidden();

  await expect(page.getByText('Nothing to ask for: 6 pcs are already being bought.')).toBeVisible();
  await expect(page.getByRole('button', { name: 'Ask for SEAL-25' })).toHaveCount(0);
  expect(api.sent(route)).toMatchObject([{ workOrderId: PUMP_CHECK.id, partId: SMALL_SEAL.id, quantity: 4 }]);
  await expectUsable(page);
});

test('a purchaser compares a pack with single parts on a phone', async ({ page }) => {
  const api = onPurchases(server()).on({ 'GET /me': administrator({ permissions: APPROVING }) });
  await open(page, `/purchasing/comparison?site=${SITE.id}&part=${SMALL_SEAL.id}&quantity=10`, api);
  const offers = page.getByRole('table', { name: 'Offers of the vendors' });
  await expect(offers.getByText('TRY 90.00', { exact: true })).toBeVisible();
  await expect(offers.getByText('Expired, cannot be ordered')).toBeVisible();
  await expectUsable(page);

  await page.getByRole('spinbutton', { name: /^Quantity/ }).fill('25');
  await press(page, page.getByRole('button', { name: 'Compare' }));
  await expect(page).toHaveURL(/quantity=25/);
  await expect.poll(() => api.asked(`GET ${COMPARISONS}`).at(-1)).toContain('quantity=25');
});

test('an order waits for somebody else on a phone with the keyboard only', async ({ page }) => {
  let details = DRAFT_DETAILS;
  const api = onPurchases(server()).on({
    'GET /me': administrator({ permissions: BUYING }),
    [`GET ${ORDER}`]: () => details,
    [`POST ${ORDER}/submit`]: () => {
      details = { ...DRAFT_DETAILS, order: { ...DRAFT, state: 'Submitted', version: DRAFT.version + 1 }, actions: ['Cancel'] };
      return details;
    },
  });
  await open(page, `/purchasing/orders/${DRAFT.id}`, api);
  await expectUsable(page);
  await press(page, page.getByRole('button', { name: 'Submit for approval' }));
  await expect(page.getByText(/Nobody approves an own order\./)).toBeVisible();
  await expect(page.getByRole('button', { name: 'Approve' })).toHaveCount(0);
  await expect(page.getByRole('heading', { level: 1 })).toBeFocused();
  await expectUsable(page);
});

test('a store keeper receives the rest of an order on a phone', async ({ page }) => {
  const route = `POST ${ORDER}/receive`;
  let details = PARTLY_DETAILS;
  const api = onPurchases(server()).on({
    'GET /me': administrator({ permissions: APPROVING }),
    [`GET ${ORDER}`]: () => details,
    [route]: () => {
      details = { ...PARTLY_DETAILS, order: { ...PARTLY_DETAILS.order, state: 'Received', version: PARTLY_DETAILS.order.version + 1 }, actions: [] };
      return details;
    },
  });
  await open(page, `/purchasing/orders/${DRAFT.id}`, api);
  await expectUsable(page);
  await press(page, page.getByRole('button', { name: 'Receive goods' }));
  const dialog = page.getByRole('dialog');
  await expectUsable(page);
  await dialog.getByRole('spinbutton', { name: /^Quantity/ }).fill('7');
  await dialog.getByRole('combobox', { name: /^Bin/ }).click();
  await page.getByRole('option', { name: SHELF.code }).click();
  await press(page, dialog.getByRole('button', { name: 'Book' }));
  await expect(dialog.getByRole('group').getByText('This is more than what the order still expects.')).toBeVisible();
  expect(api.sent(route)).toEqual([]);

  await dialog.getByRole('spinbutton', { name: /^Quantity/ }).fill('6');
  await press(page, dialog.getByRole('button', { name: 'Book' }));
  await expect(dialog).toBeHidden();
  await expect(page.getByRole('button', { name: 'Receive goods' })).toHaveCount(0);
  expect(api.sent(route)).toMatchObject([{ orderVersion: 2, lines: [{ binId: SHELF.id, quantity: 6 }] }]);
  await expectUsable(page);
});

test('a vendor accepts an order on a phone with the keyboard only', async ({ page }) => {
  const route = `POST ${PORTAL_ORDERS}/${SENT_ORDER.id}/updates`;
  let order = SENT_ORDER;
  const api = onPortal(server(), PUMP_CARE, []).on({
    [`GET ${PORTAL_ORDERS}/${SENT_ORDER.id}`]: () => order,
    [route]: () => {
      order = {
        ...SENT_ORDER, state: 'Accepted', version: SENT_ORDER.version + 1,
        updates: [{ kind: 'Accepted', text: 'By lorry.', expectedOn: null, recordedAt: '2026-12-27T08:00:00Z' }],
      };
      return order;
    },
  });
  await open(page, '/vendor/orders', api);
  await expectUsable(page);
  await press(page, page.getByRole('link', { name: SENT_ORDER.number }));
  await press(page, page.getByRole('button', { name: 'Answer this order' }));
  const dialog = page.getByRole('dialog');
  await expectUsable(page);
  await dialog.getByRole('textbox', { name: /^Message/ }).fill('By lorry.');
  await press(page, dialog.getByRole('button', { name: 'Save' }));
  await expect(dialog).toBeHidden();
  await expect(page.getByText('By lorry.')).toBeVisible();
  expect(api.sent(route)).toEqual([{ version: SENT_ORDER.version, kind: 'Accepted', text: 'By lorry.', expectedOn: null }]);
  await expectUsable(page);
});
