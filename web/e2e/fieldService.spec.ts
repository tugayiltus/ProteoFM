import { expect, test, type Page } from '@playwright/test';
import { CALLER_PHONE, CALLS, MY_BEGUN_VISIT, MY_FINISHED_VISIT, MY_VISIT, PUMP_CALL, VISITS } from '../test/fieldService';
import { SITE } from '../test/locations';
import { CAN, PUMP_CHECK } from '../test/workOrders';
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

test('a call is taken on a narrow screen, and somebody is sent there with the keyboard only', async ({ page }) => {
  await page.setViewportSize(NARROW);
  const [take, plan] = [`POST ${CALLS}`, `POST ${VISITS}`];
  const api = server().on({ [take]: () => PUMP_CALL, [plan]: () => MY_VISIT });
  await open(page, `/field-service?site=${SITE.id}`, api);
  await expect(page.getByText(CALLER_PHONE)).toHaveCount(0);
  await press(page, page.getByRole('link', { name: 'Take a call' }));
  await page.getByRole('textbox', { name: /^Name of the caller/ }).fill('Gül Acar');
  await page.getByRole('textbox', { name: /^Telephone number of the caller/ }).fill(CALLER_PHONE);
  await page.getByRole('textbox', { name: /^Subject/ }).fill(PUMP_CHECK.title);
  await page.getByRole('textbox', { name: /^Description/ }).fill(PUMP_CHECK.description);
  await page.getByRole('combobox', { name: /^Work type/ }).click();
  await page.getByRole('option', { name: 'Inspection' }).click();
  await expect(page.getByRole('button', { name: /^Work type/ })).toHaveText(/Inspection/);
  await expectUsable(page);
  await press(page, page.getByRole('button', { name: 'Take a call' }));

  await expect(page.getByRole('link', { name: CALLER_PHONE })).toBeVisible();
  expect(api.sent(take)).toMatchObject([{ channel: 'Phone', callerName: 'Gül Acar', callerPhone: CALLER_PHONE, work: { facilityId: SITE.id } }]);
  await press(page, page.getByRole('button', { name: 'Plan a visit' }));
  const dialog = page.getByRole('dialog', { name: 'Plan a visit' });
  // A list cuts off what does not fit, and the page then does not scroll sideways.
  const choose = dialog.getByRole('button', { name: `Choose ${CAN.name}` });
  await choose.scrollIntoViewIfNeeded();
  await expect(choose).toBeInViewport({ ratio: 1 });
  await press(page, choose);
  await expect(dialog.getByRole('button', { name: /^Person/ })).toHaveText(new RegExp(CAN.name));
  await expectUsable(page);
  await press(page, dialog.getByRole('button', { name: 'Plan a visit' }));
  await expect(dialog).toBeHidden();
  expect(api.sent(plan)).toMatchObject([{ workOrderId: PUMP_CHECK.id, membershipId: CAN.id, minutes: 45 }]);
  await expect(page.getByText(`The visit for "${PUMP_CHECK.title}" is planned.`)).toBeVisible();
});

test('a visit goes from arrival to end although the browser refuses the place', async ({ page }) => {
  await page.setViewportSize(NARROW);
  await page.addInitScript(() => {
    const getCurrentPosition = (_: unknown, failed: (error: { code: number }) => void) => failed({ code: 1 });
    Object.defineProperty(navigator, 'geolocation', { configurable: true, value: { getCurrentPosition } });
  });
  const [arrive, finish] = [`POST ${VISITS}/${MY_VISIT.id}/arrive`, `POST ${VISITS}/${MY_VISIT.id}/finish`];
  let visit = MY_VISIT;
  const api = server().on({
    [`GET ${VISITS}/${MY_VISIT.id}`]: () => visit,
    [arrive]: () => {
      visit = MY_BEGUN_VISIT;
      return visit;
    },
    [finish]: () => {
      visit = MY_FINISHED_VISIT;
      return visit;
    },
  });
  await open(page, '/field-service?tab=mine', api);
  await press(page, page.getByRole('list', { name: 'My visits' }).getByRole('link', { name: new RegExp(PUMP_CHECK.title) }));
  await page.getByRole('checkbox', { name: 'Send my place once with this step' }).focus();
  await page.keyboard.press('Space');
  await expectUsable(page);
  await press(page, page.getByRole('button', { name: 'I have arrived' }));
  await expect(page.getByText('Saved without your place: the browser may not use it.', { exact: true })).toBeVisible();
  await expectUsable(page);

  await page.getByRole('textbox', { name: 'Note on the visit' }).fill('The seal is new.');
  await press(page, page.getByRole('button', { name: 'Finish the visit' }));
  await expect(page.getByText('50 min', { exact: true })).toBeVisible();
  expect(api.sent(arrive)).toEqual([{ version: MY_VISIT.version, position: null }]);
  expect(api.sent(finish)).toEqual([{ version: MY_BEGUN_VISIT.version, note: 'The seal is new.', position: null }]);
  await expectUsable(page);
});
