import { expect, test, type Page } from '@playwright/test';
import { NORTH } from '../test/people';
import { CAN, COMMENTS, ECE, FORTNIGHTLY, LATE, PUMP_CHECK } from '../test/workOrders';
import { NARROW_SCREEN, expectAccessible, expectNoSidewaysScroll, open, server } from './app';

const ONE = `/orgs/${NORTH.id}/work-orders/${PUMP_CHECK.id}`;
const PAGE = `/work-orders/${PUMP_CHECK.id}`;

const expectUsable = async (page: Page) => {
  await expectAccessible(page);
  await expectNoSidewaysScroll(page);
};

const press = async (page: Page, button: ReturnType<Page['getByRole']>) => {
  await button.focus();
  await page.keyboard.press('Enter');
};

test.beforeEach(async ({ page }) => {
  await page.setViewportSize(NARROW_SCREEN);
});

test('on a phone a comment is written with the keyboard only', async ({ page }) => {
  const send = `POST ${ONE}/comments`;
  const long = { ...COMMENTS[0], text: `https://north.test/${'a'.repeat(200)}` };
  const api = server().on({ [send]: () => COMMENTS[0], [`GET ${ONE}/comments`]: () => ({ items: [long], total: 60 }) });
  await open(page, PAGE, api);
  await expectUsable(page);
  const opener = page.getByRole('button', { name: 'Write a comment' });
  await press(page, opener);
  const dialog = page.getByRole('dialog', { name: 'Write a comment' });
  await dialog.getByRole('textbox', { name: /^Comment/ }).fill('The filter is here.');
  await press(page, dialog.getByRole('button', { name: `Add ${ECE.name}` }));
  await expectUsable(page);
  await press(page, dialog.getByRole('button', { name: 'Send the comment' }));
  await expect(dialog).toBeHidden();
  expect(api.sent(send)).toEqual([{ text: 'The filter is here.', mentions: [ECE.id] }]);
  await expect(opener).toBeFocused();
});

test('on a phone the work is escalated with a reason', async ({ page }) => {
  const escalate = `POST ${ONE}/escalate`;
  const late = { ...PUMP_CHECK, ...LATE };
  const api = server().on({ [`GET ${ONE}`]: () => late, [escalate]: () => ({ ...late, version: late.version + 1 }) });
  await open(page, PAGE, api);
  await expect(page.getByRole('list', { name: 'Escalations' }).getByRole('listitem')).toHaveCount(2);
  const opener = page.getByRole('button', { name: 'Escalate the work' });
  await press(page, opener);
  const dialog = page.getByRole('dialog', { name: 'Escalate the work' });
  await dialog.getByRole('textbox', { name: /^Reason/ }).fill('Nobody has a key.');
  await expectUsable(page);
  await press(page, dialog.getByRole('button', { name: 'Escalate the work' }));
  await expect(dialog).toBeHidden();
  expect(api.sent(escalate)).toEqual([{ version: late.version, reason: 'Nobody has a key.' }]);
  await expect(opener).toBeFocused();
});

test('on a phone the PDF is sent by mail', async ({ page }) => {
  const mail = `POST ${ONE}/pdf/email`;
  const api = server().on({ [mail]: () => new Response(null, { status: 202 }) });
  await open(page, PAGE, api);
  const opener = page.getByRole('button', { name: 'Send the PDF by mail' });
  await press(page, opener);
  const dialog = page.getByRole('dialog', { name: 'Send the PDF by mail' });
  await press(page, dialog.getByRole('button', { name: `Add ${CAN.name}` }));
  await expectUsable(page);
  await press(page, dialog.getByRole('button', { name: 'Send', exact: true }));
  await expect(dialog).toBeHidden();
  await expect(page.getByText('The PDF is on its way by mail to 1 person.')).toBeVisible();
  expect(api.sent(mail)).toEqual([{ recipientIds: [CAN.id] }]);
  await expect(opener).toBeFocused();
});

test('on a phone a repetition is changed and stopped', async ({ page }) => {
  const change = `PUT ${ONE}/recurrence`;
  const stop = `POST ${ONE}/recurrence/stop`;
  let state = { ...FORTNIGHTLY, sourceId: PUMP_CHECK.id };
  const api = server().on({
    [`GET ${ONE}/recurrence`]: () => state,
    [change]: () => {
      state = { ...state, version: 4 };
      return state;
    },
    [stop]: () => {
      state = { ...state, version: 5, nextAt: null, outcome: 'Stopped' };
      return state;
    },
  });
  await open(page, PAGE, api);
  await expectUsable(page);
  await press(page, page.getByRole('button', { name: 'Change the repetition' }));
  const dialog = page.getByRole('dialog', { name: 'Repetition' });
  await expect(dialog).toBeVisible();
  await expectUsable(page);
  await press(page, dialog.getByRole('button', { name: 'Save' }));
  await expect(dialog).toBeHidden();
  expect(api.sent(change)).toEqual([{ version: 3, ...FORTNIGHTLY.rule }]);

  await press(page, page.getByRole('button', { name: 'Stop the repetition' }));
  await press(page, page.getByRole('alertdialog').getByRole('button', { name: 'Stop the repetition' }));
  await expect(page.getByText('Stopped', { exact: true })).toBeVisible();
  expect(api.sent(stop)).toEqual([{ version: 4 }]);
  // The button that stopped it is gone, and the dialog gives the focus to the button beside it.
  await expect(page.getByRole('button', { name: 'Set a repetition' })).toBeFocused();
});
